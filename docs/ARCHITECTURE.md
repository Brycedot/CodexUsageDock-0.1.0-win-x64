# 架构与设计说明

## 设计目标

默认视图先回答“现在还剩多少、什么时候重置、有哪些任务正在运行”，再提供趋势和明细。界面采用透明、克制的 Liquid Glass 材质系统。

## Windows Codex 侧边栏

```text
CodexUsageDock.exe
  └─ tools/codex.exe app-server --stdio
       ├─ account/read
       ├─ account/rateLimits/read
       ├─ account/usage/read
       ├─ thread/list + thread/read
       ├─ thread/status/changed
       └─ thread/tokenUsage/updated
```

- 默认以圆形液态玻璃悬浮球启动，悬浮球表面只显示最紧张额度窗口的剩余百分比。
- 悬停后从右向左展开 `350 × 110` 胶囊摘要，两行分别显示额度名称、剩余进度和百分比；双击展开普通圆角详情页。
- 使用 Windows Acrylic 合成接口采样并模糊窗口背后的画面，同时保留半透明渐变作为不支持 Acrylic 时的视觉回退。
- Liquid Glass 视觉只使用一个窗口级 DWM 模糊层；内部内容不重复使用 backdrop blur。主窗口收敛为核心额度、双窗口统计、Token 图表三个主要玻璃区域。
- 小组件、悬浮摘要与主窗口共享 `GlassBaseTint`、表面透明度、方向性边缘、环境色、阴影、圆角和动效时长 Tokens，并跟随 Windows 应用浅色/深色主题。
- Debug 构建可用 `Ctrl+Shift+G` 打开 Glass Diagnostics：支持 DWM-only、四档小组件分层预览、实时 Alpha 调整、复制参数与保存 Debug JSON；Release 构建不包含该入口。
- 固定视觉测试脚本 `scripts/test-glass-scenes.ps1` 会在夜景、白色窗口和高饱和彩色背景下分别捕获小组件、悬浮摘要与主窗口的真实 DWM 合成结果。
- 额度每 60 秒刷新并监听官方更新事件；任务运行时间每秒重绘，任务状态每 10 秒同步并监听状态通知。
- 英雄数字采用最紧张额度窗口的剩余百分比。
- 两个额度窗口共享一个统计玻璃区域，进度条长度表示剩余量，风险颜色按已用量计算。
- 详情页显示正在运行和刚完成的顶层 Codex 任务；本地隐藏偏好不会调用删除或归档接口。
- 双击任务只使用 `codex://threads/{threadId}` 进入 Codex，不改变详情页状态；仅右键可以从本应用隐藏。
- 右键悬浮球可在中文与 English 之间即时切换。
- 活动折线是紧凑型近期趋势，标题旁显示实际日期范围，避免把稀疏数据误称为连续每日数据。
- 支持悬浮球拖动、置顶、右侧贴靠、详情收起和手动刷新。

## 任务同步

```text
thread/list
  ├─ name / preview       → 任务标题
  ├─ status               → 运行中或已完成
  ├─ path                 → 本地 rollout 路径
  └─ thread/read(turns)   → 当前 turn 开始时间

rollout tail + token notifications
  └─ total_tokens         → 每个任务累计 Token
```

应用只将当前观察到的运行任务保留为“刚完成”，不会把所有历史 idle 任务一次性塞入详情页。子代理线程通过 `parentThreadId` 排除，避免重复显示。

## 风险颜色

| 已用百分比 | 状态 | 色值 |
| ---: | --- | --- |
| `< 60%` | 正常 | `#36D399` |
| `60%–84.999%` | 需关注 | `#F59E0B` |
| `>= 85%` | 高活动/紧张 | `#FB5A68` |

## 真实性边界

所有额度卡片展示官方 Codex App Server 数据。没有可靠来源时，应用不会推测或伪造“官方剩余次数”。
