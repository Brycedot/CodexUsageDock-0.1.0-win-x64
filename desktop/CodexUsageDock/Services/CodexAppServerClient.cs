using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using CodexUsageDock.Models;

namespace CodexUsageDock.Services;

public sealed class CodexAppServerClient : IAsyncDisposable
{
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly ConcurrentDictionary<string, CodexTaskItem> _tasks = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private Process? _process;
    private StreamWriter? _writer;
    private long _nextId;
    private Task? _stdoutLoop;
    private Task? _stderrLoop;
    private string? _lastDiagnostic;

    public event EventHandler? RateLimitsChanged;
    public event EventHandler? TasksChanged;
    public event EventHandler<string>? DiagnosticReceived;

    public async Task<UsageSnapshot> RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureStartedAsync(cancellationToken);

            var accountTask = RequestAsync("account/read", new { refreshToken = false }, cancellationToken);
            var rateTask = RequestAsync("account/rateLimits/read", null, cancellationToken);
            var usageTask = RequestAsync("account/usage/read", null, cancellationToken);

            await Task.WhenAll(accountTask, rateTask, usageTask);
            return ParseSnapshot(accountTask.Result, rateTask.Result, usageTask.Result);
        }
        catch (Exception exception)
        {
            return new UsageSnapshot(
                "未知",
                null,
                null,
                null,
                Array.Empty<DailyUsageBucket>(),
                DateTimeOffset.Now,
                "codex app-server",
                BuildFriendlyError(exception));
        }
    }

    public IReadOnlyList<CodexTaskItem> GetObservedTasks() => _tasks.Values
        .OrderByDescending(item => item.IsRunning)
        .ThenByDescending(item => item.UpdatedAt)
        .ToArray();

    public async Task<IReadOnlyList<CodexTaskItem>> RefreshTasksAsync(CancellationToken cancellationToken = default)
    {
        await EnsureStartedAsync(cancellationToken);
        var response = await RequestAsync("thread/list", new
        {
            limit = 40,
            sortKey = "updated_at",
            sortDirection = "desc",
            archived = false
        }, cancellationToken);

        if (!TryResult(response, out var result)
            || !result.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Array)
            return GetObservedTasks();

        foreach (var thread in data.EnumerateArray())
        {
            var threadId = GetString(thread, "id");
            if (string.IsNullOrWhiteSpace(threadId))
                continue;
            if (thread.TryGetProperty("parentThreadId", out var parent)
                && parent.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(parent.GetString()))
                continue;

            _tasks.TryGetValue(threadId, out var existing);
            var protocolActive = thread.TryGetProperty("status", out var status)
                                 && GetString(status, "type") == "active";
            var updatedAt = FromUnixSeconds(GetInt64(thread, "updatedAt")) ?? DateTimeOffset.MinValue;
            if (!protocolActive && existing is null && DateTimeOffset.Now - updatedAt > TimeSpan.FromMinutes(5))
                continue;

            var path = GetString(thread, "path");
            var tail = InspectRollout(path);
            var recentlyWriting = tail.LastWriteAt.HasValue
                                  && DateTimeOffset.Now - tail.LastWriteAt.Value < TimeSpan.FromMinutes(2)
                                  && !tail.EndsWithTaskComplete;
            var isRunning = protocolActive || recentlyWriting;
            if (!isRunning && existing is null)
                continue;

            var createdAt = FromUnixSeconds(GetInt64(thread, "createdAt")) ?? DateTimeOffset.Now;
            updatedAt = updatedAt == DateTimeOffset.MinValue ? tail.LastWriteAt ?? DateTimeOffset.Now : updatedAt;
            var startedAt = existing?.StartedAt ?? tail.StartedAt ?? createdAt;
            DateTimeOffset? completedAt = isRunning ? null : tail.CompletedAt ?? updatedAt;

            if (isRunning)
            {
                try
                {
                    var read = await RequestAsync("thread/read", new { threadId, includeTurns = true }, cancellationToken);
                    if (TryResult(read, out var readResult)
                        && readResult.TryGetProperty("thread", out var fullThread)
                        && fullThread.TryGetProperty("turns", out var turns)
                        && turns.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var turn in turns.EnumerateArray().Reverse())
                        {
                            if (GetString(turn, "status") != "inProgress")
                                continue;
                            startedAt = FromUnixSeconds(GetInt64(turn, "startedAt")) ?? startedAt;
                            break;
                        }
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    PublishDiagnostic($"读取任务 {threadId} 详情失败：{exception.GetBaseException().Message}");
                }
            }

            var title = GetString(thread, "name");
            if (string.IsNullOrWhiteSpace(title))
                title = GetString(thread, "preview");
            if (string.IsNullOrWhiteSpace(title))
                title = "未命名 Codex 任务";
            title = CompactTitle(title);

            _tasks[threadId] = new CodexTaskItem(
                threadId,
                title,
                isRunning,
                startedAt,
                completedAt,
                updatedAt,
                tail.TotalTokens ?? existing?.TotalTokens);
        }

        return GetObservedTasks();
    }

    private async Task EnsureStartedAsync(CancellationToken cancellationToken)
    {
        if (_process is { HasExited: false } && _writer is not null)
            return;

        var codexPath = CodexLocator.Find();
        if (codexPath is null)
            throw new FileNotFoundException("未找到 Codex CLI。请先运行根目录的 pnpm install，或设置 CODEX_CLI_PATH。");

        var startInfo = BuildStartInfo(codexPath);
        _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        if (!_process.Start())
            throw new InvalidOperationException("无法启动 Codex app-server。");

        _writer = _process.StandardInput;
        _writer.AutoFlush = true;
        _stdoutLoop = Task.Run(() => ReadStdoutAsync(_process.StandardOutput, _lifetime.Token));
        _stderrLoop = Task.Run(() => ReadStderrAsync(_process.StandardError, _lifetime.Token));

        var initialize = await RequestAsync(
            "initialize",
            new
            {
                clientInfo = new
                {
                    name = "codex_usage_dock",
                    title = "Codex Usage Dock",
                    version = "0.1.0"
                }
            },
            cancellationToken);

        if (initialize.TryGetProperty("error", out var initializeError))
            throw new InvalidOperationException(initializeError.ToString());

        await SendNotificationAsync("initialized", new { }, cancellationToken);
    }

    private static ProcessStartInfo BuildStartInfo(string codexPath)
    {
        var isCommandScript = Path.GetExtension(codexPath).Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                              || Path.GetExtension(codexPath).Equals(".bat", StringComparison.OrdinalIgnoreCase);
        ProcessStartInfo info;
        if (isCommandScript)
        {
            info = new ProcessStartInfo
            {
                FileName = Environment.GetEnvironmentVariable("COMSPEC") ?? "cmd.exe",
                Arguments = $"/d /s /c \"\"{codexPath}\" app-server --stdio\""
            };
        }
        else
        {
            info = new ProcessStartInfo
            {
                FileName = codexPath,
                Arguments = "app-server --stdio"
            };
        }

        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        info.StandardOutputEncoding = Encoding.UTF8;
        info.StandardErrorEncoding = Encoding.UTF8;
        info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return info;
    }

    private async Task<JsonElement> RequestAsync(string method, object? parameters, CancellationToken cancellationToken)
    {
        if (_writer is null)
            throw new InvalidOperationException("Codex app-server 尚未启动。");

        var id = Interlocked.Increment(ref _nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, completion))
            throw new InvalidOperationException("无法登记 app-server 请求。");

        var payload = parameters is null
            ? JsonSerializer.Serialize(new { method, id })
            : JsonSerializer.Serialize(new { method, id, @params = parameters });

        await WriteLineAsync(payload, cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await using var registration = timeout.Token.Register(() =>
            completion.TrySetException(new TimeoutException($"等待 {method} 响应超时。{FormatDiagnostic()}"))).AsAsyncDisposable();

        try
        {
            return await completion.Task;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task SendNotificationAsync(string method, object parameters, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(new { method, @params = parameters });
        await WriteLineAsync(payload, cancellationToken);
    }

    private async Task WriteLineAsync(string line, CancellationToken cancellationToken)
    {
        if (_writer is null)
            throw new InvalidOperationException("Codex app-server 输入流不可用。");
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            await _writer.WriteLineAsync(line.AsMemory(), cancellationToken);
            await _writer.FlushAsync(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadStdoutAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
                break;
            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (root.TryGetProperty("id", out var idElement) && idElement.TryGetInt64(out var id))
                {
                    if (_pending.TryGetValue(id, out var completion))
                        completion.TrySetResult(root.Clone());
                    continue;
                }

                if (!root.TryGetProperty("method", out var methodElement))
                    continue;

                var method = methodElement.GetString();
                if (method == "account/rateLimits/updated")
                    RateLimitsChanged?.Invoke(this, EventArgs.Empty);
                else if (root.TryGetProperty("params", out var parameters))
                    HandleTaskNotification(method, parameters);
            }
            catch (JsonException exception)
            {
                PublishDiagnostic($"无法解析 app-server 输出：{exception.Message}");
            }
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            var exitError = new InvalidOperationException($"Codex app-server 已退出。{FormatDiagnostic()}");
            foreach (var completion in _pending.Values)
                completion.TrySetException(exitError);
        }
    }

    private async Task ReadStderrAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
                break;
            if (!string.IsNullOrWhiteSpace(line))
                PublishDiagnostic(line.Trim());
        }
    }

    private void PublishDiagnostic(string message)
    {
        _lastDiagnostic = message.Length <= 260 ? message : message[..260];
        DiagnosticReceived?.Invoke(this, _lastDiagnostic);
    }

    private void HandleTaskNotification(string? method, JsonElement parameters)
    {
        var threadId = GetString(parameters, "threadId");
        if (string.IsNullOrWhiteSpace(threadId))
            return;

        _tasks.TryGetValue(threadId, out var existing);
        switch (method)
        {
            case "thread/tokenUsage/updated":
                if (existing is null
                    || !parameters.TryGetProperty("tokenUsage", out var usage)
                    || !usage.TryGetProperty("total", out var total))
                    return;
                _tasks[threadId] = existing with
                {
                    TotalTokens = GetInt64(total, "totalTokens") ?? existing.TotalTokens,
                    UpdatedAt = DateTimeOffset.Now
                };
                break;

            case "turn/started":
                var turn = parameters.TryGetProperty("turn", out var startedTurn) ? startedTurn : default;
                var startedAt = turn.ValueKind == JsonValueKind.Object
                    ? FromUnixSeconds(GetInt64(turn, "startedAt"))
                    : null;
                _tasks[threadId] = existing is null
                    ? new CodexTaskItem(threadId, "Codex 任务", true, startedAt ?? DateTimeOffset.Now, null, DateTimeOffset.Now, null)
                    : existing with { IsRunning = true, StartedAt = startedAt ?? DateTimeOffset.Now, CompletedAt = null, UpdatedAt = DateTimeOffset.Now };
                break;

            case "turn/completed":
                if (existing is null)
                    return;
                var completedTurn = parameters.TryGetProperty("turn", out var finishedTurn) ? finishedTurn : default;
                var completedAt = completedTurn.ValueKind == JsonValueKind.Object
                    ? FromUnixSeconds(GetInt64(completedTurn, "completedAt"))
                    : null;
                _tasks[threadId] = existing with
                {
                    IsRunning = false,
                    CompletedAt = completedAt ?? DateTimeOffset.Now,
                    UpdatedAt = completedAt ?? DateTimeOffset.Now
                };
                break;

            case "thread/status/changed":
                if (!parameters.TryGetProperty("status", out var status))
                    return;
                var active = GetString(status, "type") == "active";
                if (existing is null && !active)
                    return;
                _tasks[threadId] = existing is null
                    ? new CodexTaskItem(threadId, "Codex 任务", true, DateTimeOffset.Now, null, DateTimeOffset.Now, null)
                    : existing with
                    {
                        IsRunning = active,
                        CompletedAt = active ? null : DateTimeOffset.Now,
                        UpdatedAt = DateTimeOffset.Now
                    };
                break;

            default:
                return;
        }

        TasksChanged?.Invoke(this, EventArgs.Empty);
    }

    private string FormatDiagnostic() => string.IsNullOrWhiteSpace(_lastDiagnostic) ? string.Empty : $" 最近诊断：{_lastDiagnostic}";

    private static string BuildFriendlyError(Exception exception)
    {
        var message = exception.GetBaseException().Message;
        return message.Contains("not found", StringComparison.OrdinalIgnoreCase)
               || message.Contains("未找到", StringComparison.OrdinalIgnoreCase)
            ? "未找到可用的 Codex CLI。请运行项目根目录的 pnpm install，然后重试。"
            : $"无法读取 Codex 用量：{message}";
    }

    public static UsageSnapshot ParseSnapshot(JsonElement accountResponse, JsonElement rateResponse, JsonElement usageResponse)
    {
        var planType = "ChatGPT";
        if (TryResult(accountResponse, out var accountResult)
            && accountResult.TryGetProperty("account", out var account)
            && account.ValueKind == JsonValueKind.Object)
        {
            planType = GetString(account, "planType") ?? GetString(account, "plan_type") ?? planType;
        }

        RateLimitWindow? primary = null;
        RateLimitWindow? secondary = null;
        if (TryResult(rateResponse, out var rateResult))
        {
            JsonElement bucket = default;
            var hasBucket = rateResult.TryGetProperty("rateLimits", out bucket) && bucket.ValueKind == JsonValueKind.Object;
            if (!hasBucket
                && rateResult.TryGetProperty("rateLimitsByLimitId", out var buckets)
                && buckets.ValueKind == JsonValueKind.Object
                && buckets.TryGetProperty("codex", out var codexBucket))
            {
                bucket = codexBucket;
                hasBucket = true;
            }

            if (hasBucket)
            {
                planType = GetString(bucket, "planType") ?? planType;
                primary = ParseWindow(bucket, "primary", "5 小时额度");
                secondary = ParseWindow(bucket, "secondary", "每周额度");
            }
        }

        UsageSummary? summary = null;
        var dailyUsage = new List<DailyUsageBucket>();
        if (TryResult(usageResponse, out var usageResult))
        {
            if (usageResult.TryGetProperty("summary", out var summaryElement) && summaryElement.ValueKind == JsonValueKind.Object)
            {
                summary = new UsageSummary(
                    GetInt64(summaryElement, "lifetimeTokens"),
                    GetInt64(summaryElement, "peakDailyTokens"),
                    GetInt64(summaryElement, "longestRunningTurnSec"),
                    GetInt32(summaryElement, "currentStreakDays"),
                    GetInt32(summaryElement, "longestStreakDays"));
            }

            if (usageResult.TryGetProperty("dailyUsageBuckets", out var buckets) && buckets.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in buckets.EnumerateArray())
                {
                    var dateText = GetString(item, "startDate");
                    var tokens = GetInt64(item, "tokens");
                    if (DateOnly.TryParse(dateText, out var date) && tokens.HasValue)
                        dailyUsage.Add(new DailyUsageBucket(date, tokens.Value));
                }
            }
        }

        return new UsageSnapshot(
            NormalizePlanName(planType),
            primary,
            secondary,
            summary,
            dailyUsage,
            DateTimeOffset.Now,
            "codex app-server");
    }

    private static RateLimitWindow? ParseWindow(JsonElement bucket, string property, string label)
    {
        if (!bucket.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Object)
            return null;
        var used = GetDouble(element, "usedPercent") ?? 0d;
        var minutes = GetInt32(element, "windowDurationMins");
        var resetSeconds = GetInt64(element, "resetsAt");
        DateTimeOffset? reset = resetSeconds.HasValue ? DateTimeOffset.FromUnixTimeSeconds(resetSeconds.Value) : null;
        return new RateLimitWindow(label, Math.Clamp(used, 0d, 100d), minutes, reset);
    }

    private static bool TryResult(JsonElement response, out JsonElement result)
    {
        if (response.TryGetProperty("error", out var error))
            throw new InvalidOperationException(error.ToString());
        return response.TryGetProperty("result", out result) && result.ValueKind == JsonValueKind.Object;
    }

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? GetInt64(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt64(out var parsed) ? parsed : null;

    private static int? GetInt32(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt32(out var parsed) ? parsed : null;

    private static double? GetDouble(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetDouble(out var parsed) ? parsed : null;

    private static DateTimeOffset? FromUnixSeconds(long? seconds)
    {
        if (!seconds.HasValue || seconds.Value <= 0)
            return null;
        try { return DateTimeOffset.FromUnixTimeSeconds(seconds.Value); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static string CompactTitle(string title)
    {
        var compact = string.Join(" ", title.Split(
            new[] { '\r', '\n', '\t' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return compact.Length <= 54 ? compact : $"{compact[..51]}…";
    }

    private static RolloutTail InspectRollout(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return default;

        try
        {
            var info = new FileInfo(path);
            const int tailBytes = 1_572_864;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > tailBytes)
                stream.Seek(-tailBytes, SeekOrigin.End);
            using var reader = new StreamReader(stream);
            if (stream.Position > 0)
                _ = reader.ReadLine();

            DateTimeOffset? startedAt = null;
            DateTimeOffset? completedAt = null;
            long? totalTokens = null;
            bool? lastTaskWasComplete = null;
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (!line.Contains("task_started", StringComparison.Ordinal)
                    && !line.Contains("task_complete", StringComparison.Ordinal)
                    && !line.Contains("token_count", StringComparison.Ordinal))
                    continue;

                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;
                    if (!root.TryGetProperty("payload", out var payload))
                        continue;
                    var type = GetString(payload, "type");
                    if (type == "task_started")
                    {
                        startedAt = FromUnixSeconds(GetInt64(payload, "started_at")) ?? ParseTimestamp(root);
                        completedAt = null;
                        lastTaskWasComplete = false;
                    }
                    else if (type == "task_complete")
                    {
                        completedAt = FromUnixSeconds(GetInt64(payload, "completed_at")) ?? ParseTimestamp(root);
                        lastTaskWasComplete = true;
                    }
                    else if (type == "token_count"
                             && payload.TryGetProperty("info", out var usageInfo)
                             && usageInfo.ValueKind == JsonValueKind.Object
                             && usageInfo.TryGetProperty("total_token_usage", out var total))
                    {
                        totalTokens = GetInt64(total, "total_tokens") ?? totalTokens;
                    }
                }
                catch (JsonException)
                {
                    // A concurrently appended final line may be incomplete; the next refresh will read it.
                }
            }

            return new RolloutTail(
                new DateTimeOffset(info.LastWriteTimeUtc),
                startedAt,
                completedAt,
                totalTokens,
                lastTaskWasComplete == true);
        }
        catch (IOException)
        {
            return default;
        }
        catch (UnauthorizedAccessException)
        {
            return default;
        }
    }

    private static DateTimeOffset? ParseTimestamp(JsonElement root) =>
        root.TryGetProperty("timestamp", out var timestamp)
        && timestamp.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(timestamp.GetString(), out var parsed)
            ? parsed
            : null;

    private readonly record struct RolloutTail(
        DateTimeOffset? LastWriteAt,
        DateTimeOffset? StartedAt,
        DateTimeOffset? CompletedAt,
        long? TotalTokens,
        bool EndsWithTaskComplete);

    private static string NormalizePlanName(string plan) => plan.Trim().ToLowerInvariant() switch
    {
        "pro" => "Pro",
        "prolite" or "pro_lite" or "pro-lite" => "Pro Lite",
        "plus" => "Plus",
        "business" => "Business",
        "enterprise" => "Enterprise",
        "team" => "Team",
        "edu" or "education" => "Education",
        _ => plan
    };

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        try
        {
            if (_writer is not null)
                await _writer.DisposeAsync();
        }
        catch
        {
            // Ignore shutdown races.
        }

        if (_process is { HasExited: false })
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }

        if (_stdoutLoop is not null)
            await IgnoreCancellationAsync(_stdoutLoop);
        if (_stderrLoop is not null)
            await IgnoreCancellationAsync(_stderrLoop);
        _process?.Dispose();
        _writeLock.Dispose();
        _lifetime.Dispose();
    }

    private static async Task IgnoreCancellationAsync(Task task)
    {
        try { await task; } catch (OperationCanceledException) { }
    }
}

internal static class CancellationTokenRegistrationExtensions
{
    public static IAsyncDisposable AsAsyncDisposable(this CancellationTokenRegistration registration) =>
        new AsyncRegistration(registration);

    private sealed class AsyncRegistration(CancellationTokenRegistration registration) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            registration.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
