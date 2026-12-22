使用之前、必须先配置完成FlClash、CC Switch、向日葵、ChatGPT的绝对路径和正常运行环境！
# 定时唤醒 Automatic · 分享版

在 Windows x64 电脑上解压后双击 **Automatic.exe**。程序按分钟设置一次睡眠和唤醒计划，保留当前桌面。电脑需要安装 .NET Framework 4.8、支持睡眠并允许定时唤醒。断电、完全关机、注销、重启或结束程序会使任务失效。

**第一次建议先用“仅测唤醒”。** 保存工作并接通电源，输入 2 分钟，点击“仅测唤醒”并确认。该测试不需要配置其他应用，不启动它们，也不发送消息。

## 在自己的电脑上配置应用

使用完整流程前，请自行安装下表中的应用。从可信来源安装，在本机登录自己的账号。点击主窗口“应用路径”，逐项选择本地固定磁盘上的程序，点击“保存”。更改安装位置后重新选择即可，无需重新编译。

| 设置项 | 需要选择的文件 |
|---|---|
| FlClash | `FlClash.exe`，请先在客户端选好配置并开启系统代理。 |
| CC Switch | `cc-switch.exe`。本程序只负责启动，不会导入供应商配置或密钥。 |
| 向日葵启动程序 | 安装目录中的 `AweSun.exe`。 |
| 向日葵界面进程 | 程序会优先填入 `flutter\AweSun.exe`，如果启动程序和界面进程共用同一文件，可以选同一个 EXE。 |

不确定路径时，先打开相应软件，在任务管理器里右键对应进程，选择“打开文件所在的位置”。

## 路径举例:
| 应用 | 本机实际路径 | 在 `Desktop.cs` 中查找 |
|---|---|---|
| FlClash | `F:\QQ\flclash\FlClash.exe` | 第 128 行的 `const string Fl` |
| CC Switch | `E:\AI Visual Studio Code ccswitch main\cc-switch.exe` | 第 129 行的 `const string Switch` |

这两个路径同时用于启动应用和核对进程。用新电脑上实际的 EXE 完整路径替换引号内的内容，保留 `@`、双引号和行尾分号。例如，两个应用都装在 D 盘时可以写成下面这样。

```csharp
internal const string Fl=@"D:\Apps\FlClash\FlClash.exe";
internal const string Switch=@"D:\Apps\CC Switch\cc-switch.exe";

### ChatGPT 与 Codex

此版本需要支持本地 Codex 会话的 ChatGPT 桌面版。请先在本机正常登录并创建本地会话，再在主窗口点击“刷新”。网页快捷方式和仅云端会话无法替代该功能。

- Windows 应用入口为 `shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App`。这是应用包的公开标识，所有本机用户都使用相同的标识格式。若安装的是其他应用包，需核对 [Desktop.cs](Desktop.cs) 的 `LaunchChatApp()` 和 `IsRunning()`。
- `Cli()` 在当前 Windows 用户的 `%LOCALAPPDATA%\OpenAI\Codex\bin` 中递归查找 `codex.exe`，选取最后修改时间最新的文件。
- `ListLocal()` 使用当前用户的 `CODEX_HOME`，未设置时使用 `%USERPROFILE%\.codex`。会话列表来自 `sessions` 内的会话元数据和 `session_index.jsonl` 中的标题。程序通过 `codex://threads/<会话ID>` 定位选定的会话。

如需核对，可以在 Windows PowerShell 运行以下只读命令。输出中可能包含你自己的用户名和安装路径，请勿原样公开。

```powershell
Get-StartApps | Where-Object { $_.Name -match 'ChatGPT|Codex' } | Select-Object Name,AppID
Get-ChildItem -LiteralPath "$env:LOCALAPPDATA\OpenAI\Codex\bin" -Filter codex.exe -File -Recurse |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1 -ExpandProperty FullName
Test-Path 'Registry::HKEY_CLASSES_ROOT\codex'
```

## 测试和正式执行

1. **只检查环境**。输入 1 至 999999 的整数分钟数，选定本地会话后预检电源策略、应用路径、命令行和代理监听状态。预检不验证账号额度或网络连通性。
2. **联调应用**。跳过睡眠和两段等待，立即启动或复用四个应用，必要时尝试开启 FlClash 代理，打开所选会话。联调不会发送消息，可能改变系统代理和窗口状态，完成后不会自动还原。
3. **下一步 · 确认睡眠**。每次都要重新选择本地会话。请核对目标并让该会话保持空闲。点击“是”后立即睡眠，按最终确认时间起算。
4. **正式流程**。到点唤醒后等 5 分钟，依次启动或复用 FlClash、CC Switch、ChatGPT 和 AweSun。确认向日葵进程后再等 2 分钟，经 Codex 命令行以只读模式向所选会话提交一次“继续”。正常完成后才主动打开该会话。该操作使用当前用户的登录状态，可能消耗额度。只读模式可能限制任务执行。
5. **取消任务**。手动提前唤醒不会取消原计划。需要停止时点击“取消任务”。已提交的消息无法保证撤回。程序不会自动重发。

## 常见问题

- 定时唤醒时显示器可能保持黑屏。程序核对 Windows 系统日志中的 Power-Troubleshooter 事件 1。显示“来源未确认”时，请检查电源计划中的“睡眠 → 允许使用唤醒定时器”，以及主板和供电状态。实际可用时长受硬件限制。比计划晚超过 30 分钟时会停止任务。
- 锁屏策略保持不变。如代理尚未开启、按钮无法识别或应用需要登录，请自行解锁处理。仅使用 TUN 可能无法通过本机系统代理监听检查。程序最长等待代理 15 分钟，检查各应用进程最多等待 30 秒。
- 如果会话被其他任务占用，命令行可能提示 `already has an active writer`。请等会话空闲并切换到其他页面。缺少完成记录或命令行异常时，先核对原会话再决定是否重试。等待超过 30 分钟后，命令行仍可能继续运行。

## 数据与分享

- 本程序不要求填写 API Key、Windows 密码、订阅地址或远控验证码。它不导入其他人的账号，也不会替你修改登录或远控验证设置。程序启动后会显示当前用户的会话信息，请留意截图或录屏中的隐私。
- 程序自己的数据只保存在当前用户的 `%LOCALAPPDATA%\AutomaticWake` 中。应用路径保存在 `apps.txt`，上次分钟数保存在 `minutes.txt`，运行时间和错误信息保存在 `automatic.log`。这些内容可能包含个人信息，不应随项目分发。
- 再次分享时请优先转发原始分享 ZIP。请勿打包本人的应用数据目录、会话、密钥文件、配置、日志、IDE 缓存或版本库历史。若修改过源码，请重新检查源码和编译文件。

## 源码与构建

[AppPaths.cs](AppPaths.cs) 管理安装路径，[Desktop.cs](Desktop.cs) 负责启动与会话提交，[Program.cs](Program.cs) 负责窗口和顺序，[Power.cs](Power.cs) 和 [WakeHistory.cs](WakeHistory.cs) 管理睡眠与核验。

如需自行编译，先关闭分享版，在本目录的 PowerShell 中执行 `.\build.ps1`。脚本使用 Windows .NET Framework x64 编译器，生成 `Automatic.exe` 与 `Tests.exe`。自测使用模拟会话和电源事件，不读取聊天内容、不执行睡眠、不发送消息。自测通过后仍需在目标电脑上验证实际硬件和应用兼容性。
