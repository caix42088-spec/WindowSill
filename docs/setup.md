# 窗沿配置指南

[返回首页](../README.md) · [发行包](https://github.com/caix42088-spec/WindowSill/releases/latest) · [反馈问题](https://github.com/caix42088-spec/WindowSill/issues)

只想养一只小雀，装好 [Windows x64 的 .NET 8 Desktop Runtime](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0) 即可。以下项目都可跳过。

## 给小窗接上对话

左键桌宠 → 右上角齿轮 → 选一种连接 → 保存并使用。首次打开设置会读取本机 Codex 会话索引以列出对话名称。

| 想做什么 | 需要准备 | 设置方法 |
| --- | --- | --- |
| 延续桌面端对话 | [Codex Windows](https://developers.openai.com/codex/app/windows/) | 登录并打开目标对话，再在「Codex 桌面」搜索标题或粘贴完整对话 ID。桌面桥接为实验功能，依赖本机客户端版本和管道接口。 |
| 边生成边看 | [Codex CLI](https://developers.openai.com/codex/cli/) | 在 Windows 上安装并登录，确认 `codex.exe` 在 PATH 或受支持的 npm 目录。选「Codex CLI」→ 新建对话或选已有对话 → 勾选流式输出。 |
| 自选模型和提示词 | 提供 [Chat Completions](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create/) 接口的服务 | 在「自定义 API」填服务地址、模型 ID、密钥和可选的原始提示词。支持 HTTPS 和本机 HTTP，例如 `http://127.0.0.1:8080/v1`。服务不支持流式时取消勾选。 |

- 只绑定窗口位置不会绑定聊天。对话列表为空时，确认当前 Windows 账号与 Codex 一致，检查 `CODEX_HOME` 或默认的 `%USERPROFILE%\.codex`。桌面连接失败可改用 CLI 新建对话。
- CLI 使用本机账号和权限。对话被其他进程占用时，仅在明确的写入冲突下尝试接续桌面端同一对话。若出现「送达未知」，先在原对话核对，避免重复发送。需人工审批的操作请在原客户端处理。
- API 模式会将原始提示词作为 system 消息发送，并带上本次 API 聊天最近最多 10 轮、合计不超过 32,000 字符的文字。仅本次选中的附件会随请求上传。支持 PNG、JPEG、WebP、GIF、WAV 和 MP3，合计最多 16 MiB，具体取决于服务商和模型。可能产生费用。
- 桌面模式会将本机附件路径提供给对应对话。CLI 会将支持的图片和音频作为输入，其他文件以路径提供。模型可能读取和处理附件。只选择允许交给该服务的资料。

<a id="agent"></a>
## 让自己的 Agent 做适配

本项目邀请用户用自己的 Agent 完成适配，Claude Code（CC）除外。先确认目标是新开一段聊天，还是继续已有会话。只需文字对话且已有兼容接口时，可以不改代码。

| 已有接口 | 从哪里开始 | 验证重点 |
| --- | --- | --- |
| Chat Completions | 小窗齿轮 → 自定义 API。填服务地址、模型 ID 和需要的提示词。实现见 [ChatApi.cs](https://github.com/caix42088-spec/WindowSill/blob/main/desktop/ChatApi.cs)。 | 先关闭流式验证完整回复，再测试增量输出。确认服务支持所选附件格式。 |
| 本机命令行 | 参考 [ChatCli.cs](https://github.com/caix42088-spec/WindowSill/blob/main/desktop/ChatCli.cs) 的 `IChatCli`，从 [ChatExtras.cs](https://github.com/caix42088-spec/WindowSill/blob/main/desktop/ChatExtras.cs) 看流式显示、取消与错误处理。 | 使用该 Agent 自己支持的协议，确认会话 ID、增量与完整文本的区别。敏感内容不要放在命令行参数中。 |
| 桌面客户端 | 参考 [ChatBridge.cs](https://github.com/caix42088-spec/WindowSill/blob/main/desktop/ChatBridge.cs) 的 `IWindowChat`。使用客户端公开的本机接口。 | 核对目标会话，处理未完成回复。发送结果不明确时先查状态，避免重复提交。 |

新增连接方式时，保留现有三种入口，在 [ChatSettings.cs](https://github.com/caix42088-spec/WindowSill/blob/main/desktop/ChatSettings.cs) 添加独立选项。先在独立分支用模拟消息测试收发、取消、断线和切换。验证能切回原连接，再向用户说明哪些功能仍未接通。不要自动提交用户配置或密钥。

### 语音输入选原音频还是转写

1. 优先选能听录音的模型，例如 [GPT‑6.3 Astra](https://developers.openai.com/api/docs/guides/latest-model?model=gpt-6.3-astra) 或支持[音频输入的 Gemini](https://ai.google.dev/gemini-api/docs/audio)。模型能听音频，仍需客户端和服务接口支持所用的音频格式。能显示波形或播放 WAV 只说明本机可以试听。
2. 如果整条路径支持音频，把用户这次选中的录音交给目标模型。若只收到文件路径，确认目标 Agent 能在同一台机器上读取并处理它。远端服务通常无法访问本机路径。
3. 若只支持文字，建议适配时加入本地 ASR。显示可编辑的转写，用户确认后只发送文字。转写失败或为空时保留草稿，允许重试或改打字。使用云端 ASR 前，先说明服务商、上传内容和费用并征得同意。
4. 使用一段不含隐私的短录音验证内容理解，向用户说明实际走的是原音频、ASR 或尚未接通。ASR 用于听懂用户说的话，诗岸语音回复需要另外配置合成环境。

### 戳一戳

**在桌宠外按住鼠标左键，约 0.15 秒后划过她**，碰到立绘就会戳一下。继续来回滑动可以连戳，最短间隔 220 毫秒。停住或松手就停。直接在她身上按下左键仍可点击或拖动。开启鼠标穿透时不会触发。右键 → 自动互动 → 按住左键路过戳戳 可单独关闭。

也可以按鼠标中键或 **Shift + 左键** 戳桌宠。戳左边和右边会向不同方向躲，眯眼弹回来，旁边冒一颗小爱心。可以连续戳，间隔不足 130 毫秒的点击只响应一次。左键组合可在「按键映射与录音」里改。

右键 → **声音与口型 → 戳戳音效** 可试听、调节音量或单独静音，静音仍有动画。首次使用沿用手账的音量，之后各自保存。右键 → 动作与表情 → 戳一戳 · 鼓脸瞪你 也能预览。

### 左右歪头 · 啊？

右键桌宠 → 动作与表情 → 左右歪头 · 啊？ 可随时预览。小窗收到问句时，头顶会先后冒出黄色和紫色问号，左右歪头后恢复。流式回复等正文完整后再判断，普通回复仍使用完成动作。问句识别主要依据句末问号和「吗」等语气词，可能漏判或误判。

在「自动互动」中开启「读取 Codex 用量与任务」后，当前绑定的桌面对话发出可识别的提问工具事件时，即使小窗收起也能提醒。未绑定的会话不会触发这个动作。需要选择或确认的请求仍在原客户端处理，桌宠不会替你作答。

## 语音和媒体

按 `Ctrl + R` 开始录音，最长 60 秒。**要先听再发，请先右键桌宠 → 按键映射与录音，勾选「录完先预览，再点发送」**。关闭时完成录音会直接发送。`Ctrl + P` 试听或停止，`Esc` 取消，`Ctrl + O` 添加附件。没有声音时，检查「试听输出」和 Windows 音量混合器。

常见图片和小于 4,000,000 字节的兼容 PCM WAV 可直接预览。视频缩略图、压缩音频、较大的聊天 WAV 等需自备 [FFmpeg Windows 版本](https://ffmpeg.org/download.html)。把可信的独立版 ffmpeg.exe 复制到 `WindowSill.exe` 旁的 `tools` 子目录，副本命名为 `chat-ffmpeg.exe`。视频在聊天里显示缩略图。

「诗岸语音回复」会向 Codex 附加一段本机合成请求，需要自行准备兼容的 `sv2-speech-tuning` 工作流、SV2 及已授权的诗岸 CLAY 声库。公开包没有该工作流或声库下载。普通文字聊天、录音和本地 WAV 口型均可独立使用。

<a id="sv2"></a>
## 跟随 Synthesizer V Studio 2

1. 自备 [Synthesizer V Studio 2 Pro](https://sv2.docs.dreamtonics.com/en/install) 和声库。先启动桌宠，再右键 → 声音与口型 → 跟随 Synthesizer V Studio 2。
2. 播放工程。默认尝试捕捉独立编辑器进程的输出音量，混音中有伴奏也可能开口。此路径不保存音频。部分驱动、系统版本或插件宿主不支持进程回环。
3. 想按谱面跟随，把 [ShianLipSync.lua](../desktop/ShianLipSync.lua) 复制到编辑器的脚本文件夹，刷新脚本列表，选择要跟随的歌声轨，再运行「脚本 → Shian → 诗岸口型同步」。该模式优先处理短时口型帧，桌宠菜单里可停止脚本。脚本只在本地写播放状态、口型和轨道编号等数值。

<a id="models"></a>
## 可选的诗岸模型

| 选一包下载 | 大小 | Ctrl + 左键 |
| --- | ---: | --- |
| **[双款 · Q 版 + 半身版](https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.2/WindowSill-Duo-v4.zip)** | 27.32 MiB | 在两套造型间切换 |
| [只装 Q 版](https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.2/WindowSill-ShianQ-v4.zip) | 2.72 MiB | 切换 Q 版大小 |
| [只装半身版](https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.2/WindowSill-Shian-v4.zip) | 24.61 MiB | 切换半身版大小 |

[模型包 SHA-256 校验值](https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.2/SHA256SUMS-models.txt)

### 第一次启动

1. 下载并完整解压 [窗沿 v0.2.2 Windows x64](https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.2/WindowSill-0.2.2-win-x64.zip) 和上面任意一包。保留两边的目录结构，单款包里的 `single` 文件夹也要保留。运行窗沿需要 [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)。
2. 打开 [Live2D 中文官方下载页](https://www.live2d.com/zh-CHS/sdk/download/native/)（[英文页面](https://www.live2d.com/en/sdk/download/native/)），自行阅读并同意条款，按页面要求操作。基础程序和模型包都不含 Core。显示诗岸不需要 SV2 或声库。
   - **交给本机 Agent**　确认已完成官网要求后，授权 Agent [下载并提取 Core](../AGENTS.md#安装诗岸)。若已有官方 ZIP，右键「复制为路径」交给 Agent 即可。无需上传 SDK 或重新配置聊天。
   - **自己装**　在 **Cubism SDK for Native** 下点 **下载最新版**，解压到固定目录。进入 SDK 版本文件夹，依次打开 `Core → dll → windows → x86_64`，找到 `Live2DCubismCore.dll`。跳过 `x86` 文件夹和 `.lib` 文件。[官方文件清单](https://github.com/Live2D/CubismNativeSamples/blob/develop/Core/RedistributableFiles.txt)
3. 核对下载包的 SHA-256，退出托盘里正在运行的窗沿。双击模型包中的 **`Start-Shian.cmd`**。若未检测到默认安装，请选 `WindowSill.exe`，再选上一步的 DLL。可以为这个 CMD 创建桌面快捷方式。
4. **Ctrl + 左键** 切换造型或大小。直接双击 `WindowSill.exe` 或使用基础版默认自启动会显示小雀。想换包，从托盘退出后启动另一包里的 CMD。

已分别下载两款时，可把另一个包的 `models` 下整份角色文件夹复制到当前包的 `models` 下，让 `ShianQ` 和 `Shian` 并列。保留原有启动器，遇到同名文件先检查，避免覆盖修改。

<a id="upgrade"></a>
### 从 v0.2.1 及更早版本升级

1. 在托盘退出旧版后，把 v0.2.2 基础程序完整解压到新目录，保留旧程序和配置。
2. 已有模型的用户无需再次下载模型。进入原模型包目录，打开 PowerShell，执行 `.\Start-Shian.ps1 -Choose`，依次选择新版 `WindowSill.exe` 与可信的 `Live2DCubismCore.dll`。首次成功后，原来的模型启动器会记住新路径。
3. 使用新下载的 v4 模型包时，双击新包里的 `Start-Shian.cmd`，将自己的快捷方式指向这个文件。它会独立保存路径。打开小窗，确认头像和欢迎图与当前造型一致。双款包按 Ctrl + 左键换装后，头像也会更新。若仍显示旧头像，检查启动器选择的程序路径。

### Agent 如何获取 Core

[下载脚本](../scripts/Get-CubismCore.ps1)使用 [Live2D 官网下载清单](https://cubism.live2d.com/sdk-native/js/download.js) 中的 Native SDK 5-r.5。在线模式仅从 `cubism.live2d.com` 下载，完成后清理临时 ZIP。本地模式保留你提供的 ZIP。两种方式都只取 Windows x64 DLL，检查文件格式，按文件摘要保存在 `%LOCALAPPDATA%\WindowSill\CubismCore` 下。摘要用于区分本地文件，不能证明来源。请只使用官方文件。

若旧版压缩包里没有下载脚本，让 Agent 从[仓库主分支](https://github.com/caix42088-spec/WindowSill) 获取最新脚本即可，已有主程序和模型可以保留。

### 路径与检查

v4 启动器会在 `%LOCALAPPDATA%\WindowSill\shian-model-paths-v4.json` 记录程序和 Core 的路径及文件摘要。移动文件后，可在模型包目录运行 `.\Start-Shian.ps1 -Choose` 重新指定。加 `-NoRemember` 可跳过本次写入。

在模型包目录打开 64 位 PowerShell，以下两条启动器命令分别用于检查和启动。先确认检查输出 `Checks passed`，再运行最后一行。

```powershell
$exe = Read-Host 'Full path to WindowSill.exe'
$core = Read-Host 'Full path to Live2DCubismCore.dll'
.\Start-Shian.ps1 -Exe $exe -Core $core -CheckOnly
.\Start-Shian.ps1 -Exe $exe -Core $core
```

- 若浏览器下载的启动脚本被拦截，先核对校验值并审阅脚本。确认可信、符合本机策略后，可在该文件的属性中单独解除锁定。不要关闭系统保护。
- 旧版 `scripts\Run-WithModels.ps1` 要求 `models` 同时包含两款。单款请用包内启动器。普通 VTube Studio 模型通常缺少窗沿需要的参数、网格标识和 `desktop.json`。
- 这些是非官方同人模型。半身底图使用生成式工具辅助制作，Q 版参考已有形象重新分层、绘制并绑定。模型与纹理不适用代码许可，使用范围见各包的 `README-zh.txt`。

## 安装脚本无法加载

程序本身可以直接双击运行。若系统默认禁止运行脚本，先确认脚本来自本仓库并检查内容。在没有组织策略限制时，可对从 Git 检出并审阅过的本地脚本使用单次进程命令 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Install.ps1 -InstallDotNet -Shortcut -Launch`。浏览器下载的文件可能带网络标记，请优先使用已核验的便携程序。不要关闭系统保护或修改全局策略。

## 数据和卸载

- `%LOCALAPPDATA%\WindowSill` 保存偏好、按键、绑定 ID、待收回复编号、录音、粘贴图片和可选用量索引。聊天连接配置使用 Windows 当前用户的数据保护功能。录音和粘贴的图片以普通文件保存在 `Voice` 和 `Clipboard`，请按需自行清理。
- 右键 → 自动互动可选择读取本机 Codex 任务和用量，或读取已有的 QQ 事件日志。用量卡的金额为本地估算，实际费用以服务商为准。QQ 挥手功能只看本机新增事件，默认路径是 `%LOCALAPPDATA%\TulpaCodexPush\events.jsonl`，可通过 `WINDOWSILL_QQ_LOG` 指定。用户需自备事件来源。桌宠不登录 QQ 或代发消息。
- 卸载时先在菜单关掉开机自启动，从托盘退出，再移除本程序目录和快捷方式。保留上述数据目录即可保留配置。要清理录音等数据时先备份。无需卸载系统共享的 .NET。
- 报错请提供版本、连接方式和最小复现步骤。分享错误信息前遮住路径、账号、密钥、对话 ID 和聊天内容。
