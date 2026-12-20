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

这是为窗沿原版模型保留的专用接口。普通 VTube Studio 模型通常缺少对应参数、网格标识和 `desktop.json`。若没有配套模型，请继续使用小雀。项目不提供立绘、模型、声库或 DLL 的再分发下载。

自行按 [Live2D Cubism SDK for Native](https://www.live2d.com/en/sdk/download/native/) 的使用条件准备可信的 Windows x64 Core。模型根目录应同时包含 `ShianQ` 和 `Shian`。每个子目录放 `desktop.json`、同名 `.model3.json`、清单引用的 `.moc3` 和全部纹理。模型、原生 DLL 和客户端都是独立组件。

从托盘退出窗沿。在安装目录的 PowerShell 中选择两个实际路径，先执行检查。

```powershell
$models = Read-Host 'Models directory'
$core = Read-Host 'Full path to Live2DCubismCore.dll'
.\scripts\Run-WithModels.ps1 -Models $models -Core $core -CheckOnly
.\scripts\Run-WithModels.ps1 -Models $models -Core $core
```

参数只传给本次启动的进程，直接双击程序或使用默认自启动仍为小雀。不要运行来源不明的原生库或加载不可信模型。

## 安装脚本无法加载

程序本身可以直接双击运行。若系统默认禁止运行脚本，先确认脚本来自本仓库并检查内容。在没有组织策略限制时，可对从 Git 检出并审阅过的本地脚本使用单次进程命令 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Install.ps1 -InstallDotNet -Shortcut -Launch`。浏览器下载的文件可能带网络标记，请优先使用已核验的便携程序。不要关闭系统保护或修改全局策略。

## 数据和卸载

- `%LOCALAPPDATA%\WindowSill` 保存偏好、按键、绑定 ID、待收回复编号、录音、粘贴图片和可选用量索引。聊天连接配置使用 Windows 当前用户的数据保护功能。录音和粘贴的图片以普通文件保存在 `Voice` 和 `Clipboard`，请按需自行清理。
- 右键 → 自动互动可选择读取本机 Codex 任务和用量，或读取已有的 QQ 事件日志。用量卡的金额为本地估算，实际费用以服务商为准。QQ 挥手功能只看本机新增事件，默认路径是 `%LOCALAPPDATA%\TulpaCodexPush\events.jsonl`，可通过 `WINDOWSILL_QQ_LOG` 指定。用户需自备事件来源。桌宠不登录 QQ 或代发消息。
- 卸载时先在菜单关掉开机自启动，从托盘退出，再移除本程序目录和快捷方式。保留上述数据目录即可保留配置。要清理录音等数据时先备份。无需卸载系统共享的 .NET。
- 报错请提供版本、连接方式和最小复现步骤。分享错误信息前遮住路径、账号、密钥、对话 ID 和聊天内容。
