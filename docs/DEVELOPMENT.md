# 开发指南

## 技术栈

- .NET 8 / WPF XAML
- Windows DWM Acrylic 与 Blur Behind
- Codex App Server JSONL 协议
- 无第三方桌面 UI 框架

## 桌面端构建

```powershell
pnpm install
dotnet build ./desktop/CodexUsageDock/CodexUsageDock.csproj -c Debug
dotnet run --project ./desktop/CodexUsageDock.SmokeTests -c Release
```

生成单文件发布包：

```powershell
./scripts/build-desktop.ps1
```

发布目录为 `artifacts/desktop/`。脚本会把官方 Windows Codex CLI 复制到 `artifacts/desktop/tools/codex.exe`，该二进制不会提交到 Git。

## 演示与视觉调试

```powershell
dotnet run --project ./desktop/CodexUsageDock -- --demo
./scripts/test-glass-scenes.ps1 -Configuration Debug
```

Debug 构建中可按 `Ctrl+Shift+G` 打开 Glass Diagnostics。Release 构建不会包含该入口。

## 代码边界

- `Services/CodexAppServerClient.cs`：协议、用量与任务同步。
- `Services/DwmBackdrop.cs`：Windows 合成和原生窗口区域。
- `Services/LocalizationService.cs`：中英文资源与本地语言偏好。
- `App.xaml`：Glass Design Tokens 和公共控件样式。
- `MainWindow.*`：悬浮球、详情页和连续形变动画。
- `UsageHoverWindow.*`：350 × 110 悬停摘要及胶囊动画。

## 发布前检查

1. `dotnet build` 无警告、无错误。
2. Smoke Tests 通过。
3. 三种背景视觉回归通过。
4. 用真实 app-server 验证中文任务名、运行时间和 Token。
5. 确认 `artifacts/`、`node_modules/`、本地日志和用户偏好未被 Git 跟踪。

