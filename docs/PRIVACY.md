# 隐私说明 / Privacy

## Windows 桌面应用

Codex Usage Dock 在用户电脑上启动官方 `codex app-server --stdio`，通过本地标准输入输出读取账户套餐、额度窗口、Token 汇总和任务状态。

应用不会：

- 读取或保存提示词和回复正文；
- 读取浏览器 Cookie；
- 复制 Codex 登录凭据或访问令牌；
- 将用量、任务或账户数据上传到第三方服务器；
- 删除、归档或修改 Codex 任务。

任务列表右键菜单的“不再显示”仅写入：

```text
%LocalAppData%\CodexUsageDock\task-display.json
```

语言偏好写入：

```text
%LocalAppData%\CodexUsageDock\language.txt
```

这两个文件可安全删除；删除后应用会恢复默认显示和语言设置。

---

The Windows app communicates with the official Codex CLI locally over stdio. It does not read prompt/response bodies, browser cookies, credentials, or session tokens, and it does not upload usage data. Local task visibility and language preferences stay under `%LocalAppData%\CodexUsageDock`.
