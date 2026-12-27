# Codex Model Monitor

[English](README.en.md) · [下载 Windows 版](https://github.com/edwardcollins261217/codex-model-monitor/releases/latest) · [更新记录](CHANGELOG.md)

在 Windows 托盘里查看 Codex Desktop 每轮对话的执行型号、推理档位和计量记录。可以锁定正在工作的对话，回看某一轮是否曾出现其他型号。

**全程在本机运行。** 无需 API Key，不发探测请求，不读取登录文件，不修改 Codex 配置。界面语言为简体中文。

<p align="center"><img src="docs/panel.png" width="516" alt="使用模拟数据的 Windows 监测窗口，显示计量型号有差异以及推理档位低于基准的历史轮次"></p>

上图使用模拟数据。绿色表示可比较的本地记录相符。日志可能缺少服务端回报，因此无法凭绿色状态排除后台换模，也无法据此衡量实际推理预算或回答质量。

## 快速使用

1. 从 [Releases](https://github.com/edwardcollins261217/codex-model-monitor/releases/latest) 下载 Windows x64 压缩包，解压到可写文件夹，打开 `CodexModelMonitor.exe`。程序未签名，建议核对随版本发布的 SHA-256，或自行从源码构建。
2. 在 Codex 中发起一轮对话。工具每 3 秒检查一次，默认跟随最近发起的主对话。切换到旧窗口不会改变监测目标。
3. 多个对话并行时，从下拉列表选择目标以锁定。也可在 Codex 按 **Ctrl + Alt + L** 复制本地对话链接，回到监测窗口按 **Ctrl + V**。
4. 单击历史中的一行，核对当时的设置、执行型号、计量明细和已保存的换模记录。

| 操作 | 快捷方式 |
| --- | --- |
| 显示或隐藏窗口 | Ctrl + Alt + F8，或单击托盘图标 |
| 立即检查 | F5 |
| 隐藏到托盘 | Esc 或关闭窗口 |
| 完全退出 | 点击“退出监测” |

## 怎样读结果

假设一轮任务先读文件、再运行测试、最后撰写结论，计量记录依次出现 A、B、A。工具会保留中间的 B。辅助调用也可能使用其他型号，因此黄色提示需要结合任务复核。

| 状态 | 含义 |
| --- | --- |
| 🟢 本地记录相符 | 执行型号与基准及已有计量记录相符，未发现可比较的设置差异。 |
| 🟡 需要复核 | 本轮计量出现不同型号、执行配置有变化，或设置与执行档位不同。 |
| 🔴 有明确差异 | 发现已记录的换模事件、服务端标识不同，或可比较的推理档位降低。主动调低档位也会触发。 |
| ⚪ 暂时无法判断 | 等待本轮记录、日志不完整或最近一轮已超过 12 小时等。 |

默认比较基准是 `gpt-6.3-astra / xhigh`。这是工具的初始值。日常使用其他配置时，点击“以本轮为准”可为当前对话单独设定基准，历史也会按该基准重算。使用“恢复默认”可撤回。

## 读取范围与限制

- 已在 Windows 11 x64、使用本地 JSONL 日志的 Codex Desktop 上验证。依赖 Windows 自带的 .NET Framework、WPF 和 Windows SQLite。未验证云端、WSL、归档对话或其他平台。
- 从 `CODEX_HOME` 或用户目录中的 `.codex` 读取 `sessions`、`session_index.jsonl` 和可用的 `logs_2.sqlite`。仅在手动粘贴时读取剪贴板。常规使用只在更改基准时写入程序旁的 `baselines.json`，其中包含对话标识，请勿分享。
- 下拉列表最多列出 10 个近期主对话，另可用链接定位较早的未归档对话。显示最近 120 轮。监测目标为选定的主对话，不合并审批任务和子代理。短时间内的多次变化可能只在历史中显示，通知还受 Windows 设置影响。
- [Codex 的日志规则](https://github.com/openai/codex/blob/9e3eebc427355eade47c0e085b0c0362dde83010/codex-rs/rollout/src/policy.rs#L193-L260)可能让换模通知只在运行时出现。[计量型号](https://github.com/openai/codex/blob/9e3eebc427355eade47c0e085b0c0362dde83010/codex-rs/core/src/state/session.rs#L268-L302)也可能沿用当前配置。上游格式发生变化时，部分记录可能无法识别。

## 构建和测试

在仓库根目录打开 Windows PowerShell 或 PowerShell 7。构建使用系统的 .NET Framework C# 编译器，无需下载 NuGet 包。

```powershell
.\build.ps1
.\out\CodexModelMonitor.exe
```

测试需要 Python 3.9 或更高版本，仅使用标准库。窗口测试需要交互桌面和可用的全局快捷键。可用 `-Python` 指定解释器路径。测试仅使用 `out` 下的模拟数据。

```powershell
.\tests\test.ps1
.\tests\test.ps1 -UI
```

欢迎提交能复现问题的模拟样本。请勿上传真实会话、日志库、令牌或带有私人标题和对话标识的截图。

## 许可与致谢

本项目采用 [MIT 许可](LICENSE)。字段映射和证据分层参考并适配自 [Codex Runtime Watch](https://github.com/Zhehao-w/codex-runtime-watch)，其 MIT 许可和署名保留在 [第三方声明](THIRD-PARTY-NOTICES.txt) 中。

这是独立开发的社区工具，与 OpenAI 无隶属关系。
