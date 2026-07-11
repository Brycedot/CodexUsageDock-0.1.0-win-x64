# Codex Usage Dock

A local Windows 11 monitor for Codex usage. It lives on the desktop as a circular Liquid Glass widget, shows the five-hour and weekly remaining quota on hover, and expands into a detailed task and Token activity view.

> This is a community project, not an official OpenAI product. Account and quota data come from the official Codex CLI `app-server` running on the user's machine. The app never handles Codex credentials.

[中文](README.md) · [Architecture](docs/ARCHITECTURE.md) · [Privacy](docs/PRIVACY.md) · [Development](docs/DEVELOPMENT.md)

## Highlights

- Circular floating widget showing only the most constrained remaining percentage.
- `350 × 110` hover summary with quota label, remaining progress, and percentage on one line.
- Five-hour and weekly quota windows, reset countdowns, and recent Token activity.
- Running and recently completed Codex tasks with task name, elapsed time, and Token usage.
- Double-click only opens a task in Codex. Right-click is the only action that hides it locally, and never deletes or archives it.
- Instant Chinese/English switching with a locally persisted preference.
- A right-click “Open details” command as an alternative to double-clicking.
- Shared Liquid Glass tokens and continuous motion across widget, summary, and detail views.

## Requirements

- Windows 11
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
- Node.js and pnpm for source builds
- An authenticated official [Codex CLI](https://developers.openai.com/codex/cli)

## Build and run

```powershell
pnpm install
./scripts/build-desktop.ps1
./artifacts/desktop/CodexUsageDock.exe
```

Development and demo modes:

```powershell
dotnet run --project ./desktop/CodexUsageDock
dotnet run --project ./desktop/CodexUsageDock -- --demo
```

## Data sources

| Data | Source |
| --- | --- |
| Five-hour and weekly limits | `account/rateLimits/read` |
| Token summary and trend | `account/usage/read` |
| Task state | `thread/list`, `thread/read`, and notifications |
| Per-task Token usage | app-server notifications and local Codex rollout files |

Progress bars represent the **remaining** amount. Risk colors are still derived from consumption: green below 60% used, orange from 60% to 84.999%, and red at 85% or above.

## Privacy

The app does not read or store prompts, responses, cookies, session tokens, or Codex credentials. See [Privacy](docs/PRIVACY.md) for the complete boundary.

## Validation

```powershell
dotnet run --project ./desktop/CodexUsageDock.SmokeTests -c Release
./scripts/test-glass-scenes.ps1 -Configuration Debug
```
