# Codex Model Monitor

[简体中文](README.md) · [Windows download](https://github.com/edwardcollins261217/codex-model-monitor/releases/latest) · [Changelog](CHANGELOG.md)

A Windows tray app for inspecting the model and reasoning effort recorded for each Codex Desktop turn. Pin a conversation, inspect its recent history, and catch a different model appearing in the middle of a turn.

The app runs locally. It makes no probe requests, uses no API key, and leaves Codex settings and login files alone. **The interface is in Simplified Chinese.**

<p align="center"><img src="docs/panel.png" width="516" alt="Monitor showing a matching local turn, a different usage model and a lower effort level in synthetic history"></p>

The screenshot uses synthetic data. A green indicator means the available local records agree. It cannot rule out a backend model switch, identify model weights, or measure compute budgets or answer quality.

## Quick start

1. On Windows 11 x64, download the ZIP from [Releases](https://github.com/edwardcollins261217/codex-model-monitor/releases/latest), extract it to a writable folder and open `CodexModelMonitor.exe`. The executable is unsigned. Compare the ZIP's SHA-256 with the release checksum or build from source.
2. Start a turn in Codex Desktop. The monitor refreshes every three seconds and follows the main conversation with the most recently started turn. Simply switching windows does not change the target.
3. Select a chat in the drop-down to pin it. Alternatively, copy a local conversation link in Codex with **Ctrl + Alt + L** and paste it into the monitor with **Ctrl + V**.
4. Click a history row to inspect that turn. Use **Ctrl + Alt + F8** to toggle the window and **F5** to refresh. Closing the window or pressing **Esc** leaves the app in the tray. Choose **退出监测** to quit.

## Reading the indicators

A turn that records A, B, then A still shows the intermediate B. An auxiliary call can also explain a different usage model, so check the task before drawing conclusions.

| Indicator | Meaning |
| --- | --- |
| 🟢 Green | Local runtime, baseline and available records agree. |
| 🟡 Amber | A model or setting changed, or usage records differ. Review the turn. |
| 🔴 Red | A recorded reroute, a conflicting server identifier, or a lower comparable effort level. A deliberate effort change can trigger this too. |
| ⚪ Gray | Incomplete, pending or stale records, including turns older than 12 hours. |

The initial comparison baseline is `gpt-6.3-astra / xhigh`. Use **以本轮为准** to adopt the current turn as the baseline for this chat. History is re-evaluated against that baseline. **恢复默认** restores the default. Neither action changes Codex settings.

## Scope and privacy

- Tested on Windows 11 x64 with local Codex Desktop JSONL sessions, .NET Framework, WPF and Windows SQLite. Cloud, WSL, archived sessions and other platforms are outside the tested scope.
- Reads `sessions`, `session_index.jsonl` and, when available, `logs_2.sqlite` under `CODEX_HOME` or the user's `.codex` directory. Clipboard text is read only on paste. Changing a baseline writes `baselines.json` beside the executable. Keep this file private because it contains conversation IDs.
- Lists up to 10 recent main conversations, plus an older unarchived chat if pinned by link. Displays up to 120 turns. Review tasks and subagents are kept out of the main conversation. Brief changes may only be visible in history. Windows notification settings can suppress alerts.
- [Codex persistence rules](https://github.com/openai/codex/blob/9e3eebc427355eade47c0e085b0c0362dde83010/codex-rs/rollout/src/policy.rs#L193-L260) can leave reroute notifications out of logs. [Usage records](https://github.com/openai/codex/blob/9e3eebc427355eade47c0e085b0c0362dde83010/codex-rs/core/src/state/session.rs#L268-L302) may fall back to the configured model. Changes in upstream formats can affect detection.

## Build and test

Run from the repository root in Windows PowerShell or PowerShell 7. Building uses the system .NET Framework C# compiler without NuGet downloads.

```powershell
.\build.ps1
.\out\CodexModelMonitor.exe
```

Tests use Python 3.9+ with the standard library and synthetic data under `out`. Pass `-Python` to select an interpreter. The optional UI check requires an interactive desktop and an available hotkey.

```powershell
.\tests\test.ps1
.\tests\test.ps1 -UI
```

Please use synthetic samples in bug reports. Never post real logs, databases, credentials, conversation IDs or screenshots with private titles.

## License and credits

[MIT](LICENSE). Field mappings and evidence separation are adapted from [Codex Runtime Watch](https://github.com/Zhehao-w/codex-runtime-watch). Its license and attribution are included in [Third-party notices](THIRD-PARTY-NOTICES.txt).

An independent community project, unaffiliated with OpenAI.
