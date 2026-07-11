Codex Usage Dock 0.1.0
======================

系统要求
--------
- Windows 11 x64
- 可正常访问并登录 Codex 的 OpenAI 账号
- 建议开启 Windows“透明效果”

使用方法
--------
1. 解压整个压缩包，不要只复制主程序。
2. 双击 CodexUsageDock.exe。
3. 首次使用时，根据官方 Codex CLI 提示完成登录。
4. 悬停圆球查看 5 小时和每周剩余额度。
5. 双击圆球打开详情页；按 Esc 返回圆球。
6. 右键圆球可以打开详情页、切换中文/English 或退出。

任务操作
--------
- 双击任务：只在 Codex 中打开该任务。
- 右键任务：仅从本应用详情页隐藏，不会删除或归档 Codex 任务。

隐私
----
- 压缩包不包含制作者的账号、Token、任务、日志或本地偏好。
- 应用不会读取或保存提示词、回复正文、Cookie 和 Codex 登录凭据。
- 语言与任务隐藏偏好仅保存在接收者自己的：
  %LocalAppData%\CodexUsageDock\

文件说明
--------
- CodexUsageDock.exe：Windows 桌面应用（已包含 .NET 运行时）
- tools\codex.exe：官方 Codex CLI

说明
----
本项目是社区工具，并非 OpenAI 官方产品。额度和任务数据来自接收者
电脑上运行的官方 Codex CLI app-server。
