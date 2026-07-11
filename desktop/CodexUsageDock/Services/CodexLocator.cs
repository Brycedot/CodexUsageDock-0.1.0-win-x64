using System.IO;

namespace CodexUsageDock.Services;

public static class CodexLocator
{
    public static string? Find()
    {
        var explicitPath = Environment.GetEnvironmentVariable("CODEX_CLI_PATH");
        if (IsUsable(explicitPath))
            return Path.GetFullPath(explicitPath!);

        // Release packages keep the official native Codex CLI beside the app.
        var bundledPath = Path.Combine(AppContext.BaseDirectory, "tools", "codex.exe");
        if (IsUsable(bundledPath))
            return bundledPath;

        foreach (var root in EnumerateAncestors(AppContext.BaseDirectory))
        {
            var nodeModulesRoot = Path.Combine(root, "node_modules");
            if (Directory.Exists(nodeModulesRoot))
            {
                try
                {
                    var nativeExe = Directory.EnumerateFiles(nodeModulesRoot, "codex.exe", SearchOption.AllDirectories)
                        .FirstOrDefault(path => !path.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase));
                    if (IsUsable(nativeExe))
                        return nativeExe;
                }
                catch (UnauthorizedAccessException)
                {
                    // Continue with command shims and user-level locations.
                }
            }

            var candidates = new[]
            {
                Path.Combine(root, "node_modules", ".bin", "codex.exe"),
                Path.Combine(root, "node_modules", ".bin", "codex.cmd"),
                Path.Combine(root, "tools", "codex", "node_modules", ".bin", "codex.cmd")
            };
            foreach (var candidate in candidates)
                if (IsUsable(candidate))
                    return candidate;

            var openAiModules = Path.Combine(root, "node_modules", "@openai");
            if (Directory.Exists(openAiModules))
            {
                try
                {
                    var nativeExe = Directory.EnumerateFiles(openAiModules, "codex.exe", SearchOption.AllDirectories)
                        .FirstOrDefault(path => !path.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase));
                    if (IsUsable(nativeExe))
                        return nativeExe;
                }
                catch (UnauthorizedAccessException)
                {
                    // Continue with user-level locations.
                }
            }
        }

        var userCandidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "codex.cmd"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "codex", "codex.exe")
        };
        foreach (var candidate in userCandidates)
            if (IsUsable(candidate))
                return candidate;

        var pathValue = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var name in new[] { "codex.cmd", "codex.exe" })
            {
                var candidate = Path.Combine(directory, name);
                if (IsUsable(candidate) && !candidate.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
        }

        return null;
    }

    private static bool IsUsable(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    private static IEnumerable<string> EnumerateAncestors(string start)
    {
        var current = new DirectoryInfo(start);
        for (var depth = 0; current is not null && depth < 10; depth++, current = current.Parent)
            yield return current.FullName;
    }
}
