# Codex Usage Dock

面向 Windows 11 的本地 Codex 用量监控工具。应用以圆形悬浮球常驻桌面，悬停显示 5 小时与每周剩余额度，双击展开包含任务状态、Token 活动和重置时间的完整详情页。

> 本项目是社区工具，并非 OpenAI 官方产品。额度与账户数据来自用户本机安装的官方 Codex CLI `app-server`，应用不会接触 Codex 登录凭据。

[English](README.en.md) · [架构说明](docs/ARCHITECTURE.md) · [隐私说明](docs/PRIVACY.md) · [开发指南](docs/DEVELOPMENT.md)

## 功能

- 圆形 Liquid Glass 悬浮球，只显示当前最紧张额度窗口的剩余百分比。
- `350 × 110` 悬停摘要，单行展示额度名称、剩余进度条和百分比。
- 5 小时与每周额度、重置倒计时、近期 Token 活动。
- 同步正在运行和刚完成的 Codex 任务，显示任务名称、运行时间与 Token 用量。
- 双击进入对应 Codex 任务；只有右键操作会从本应用隐藏，不删除或归档 Codex 任务。
- 中文/English 即时切换，语言选择保存在本机。
- 悬浮球、悬停摘要和详情页使用统一 Liquid Glass Tokens 与连续过渡动画。
- 右键悬浮球可切换语言或退出应用。
- 支持演示模式和三种桌面背景下的视觉回归测试。

## 环境要求

- Windows 11（DWM 合成与透明效果开启时视觉最佳）
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js](https://nodejs.org/) 与 pnpm（仅源码构建和取得官方 Codex CLI 时需要）
- 可正常登录的官方 [Codex CLI](https://developers.openai.com/codex/cli)

## 快速开始

```powershell
pnpm install
./scripts/build-desktop.ps1
./artifacts/desktop/CodexUsageDock.exe
```

开发模式：

```powershell
# 使用真实 Codex 数据
dotnet run --project ./desktop/CodexUsageDock

# 使用演示数据，不要求登录 Codex
dotnet run --project ./desktop/CodexUsageDock -- --demo
```

## 操作

| 操作 | 结果 |
| --- | --- |
| 悬停悬浮球 | 展开 5 小时与每周剩余额度 |
| 双击悬浮球 | 展开详情页 |
| 拖动悬浮球 | 移动桌面位置 |
| 右键悬浮球 | 打开详情页、切换语言或退出 |
| 双击任务行 | 只在 Codex 中打开任务，不改变详情页显示状态 |
| 右键任务行 | 不再在详情页显示，仅保存本地偏好 |
| `Esc` | 从详情页返回悬浮球 |

## 数据口径

| 数据 | 来源 | 展示方式 |
| --- | --- | --- |
| 5 小时/每周额度 | `account/rateLimits/read` | 剩余百分比与重置时间 |
| Token 汇总与趋势 | `account/usage/read` | 汇总数字和近期折线 |
| 任务状态 | `thread/list`、`thread/read` 与状态通知 | 运行中/已完成、运行时间 |
| 任务 Token | app-server 通知与本机 Codex rollout | 每个任务的累计 Token |

进度条长度表示**剩余量**。风险颜色仍按已用量计算：低于 60% 为绿色，60%–84.999% 为橙色，85% 及以上为红色。

## Liquid Glass 实现

- 每个窗口只使用一个 DWM Acrylic/Blur 背景，不在内部卡片重复叠加高强度模糊。
- 玻璃表面由低透明 tint、方向性边缘、高光、环境色和独立清晰内容层组成。
- 圆形悬浮球与胶囊摘要使用原生窗口区域配合 WPF 内缩抗锯齿层。
- 动画使用 120 FPS 时间线预算，在 500 ms 内提供约 60 个合成帧；实际显示帧数受显示器刷新率限制。
- 透明效果不可用时仍保留可读的低透明背景和文字对比度。

## 项目结构

```text
desktop/CodexUsageDock/            WPF 桌面应用
desktop/CodexUsageDock.SmokeTests/ 桌面端烟雾测试
docs/                              架构、隐私与开发文档
scripts/                           构建与视觉回归脚本
shared/                            共享设计 Tokens
```

## 验证

```powershell
dotnet run --project ./desktop/CodexUsageDock.SmokeTests -c Release
./scripts/test-glass-scenes.ps1 -Configuration Debug
```

视觉测试会分别在夜景、浅色窗口和高饱和背景下捕获悬浮球、悬停摘要、详情页及返回动画后的状态。

## 隐私

应用不会读取或保存提示词、回复正文、Cookie、会话令牌和 Codex 登录凭据。完整边界见 [隐私说明](docs/PRIVACY.md)。

## 官方参考

- [Codex App Server](https://developers.openai.com/codex/app-server)
- [Codex CLI](https://developers.openai.com/codex/cli)
- [Codex 用量页面](https://chatgpt.com/codex/settings/usage)
