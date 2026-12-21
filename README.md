<p align="center">
  <a href="https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-ShianQ-v1.zip"><img src="docs/shian-q.gif" width="31%" alt="诗岸 Q 版挥手、鼓腮、探头，点击下载 Q 版模型"></a>
  <a href="https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-Shian-v1.zip"><img src="docs/shian-bust.gif" width="40%" alt="诗岸半身版歪头、眨眼、微笑，点击下载半身版模型"></a>
</p>
<p align="center">
  <strong>诗岸 CLAY · 窗沿实机渲染</strong><br>
  <a href="https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-ShianQ-v1.zip">Q 版</a>　·　<a href="https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-Shian-v1.zip">半身版</a>　·　<a href="https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-Duo-v1.zip">两套都要</a>
</p>

# 窗沿 · WindowSill

让诗岸住在你的 Windows 桌面上。点一下就能聊天，把 WAV 拖到她身上，她会跟着对口型。也可以让她趴在窗口边上，只露出一双眼睛。

**Windows x64**　·　**.NET 8 桌面运行时**　·　**[下载 Windows 包](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-0.1.0-win-x64.zip)**　·　[校验值](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/SHA256SUMS.txt)　·　[配置指南](docs/setup.md)

## 诗岸 CLAY · 同人模型选装

先下载 [Windows 基础程序](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-0.1.0-win-x64.zip)，再选一个模型包。想两套都用，下载双款就够了。

| 选一包下载 | 大小 | Ctrl + 左键 |
| --- | ---: | --- |
| **[双款 · Q 版 + 半身版](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-Duo-v1.zip)** | 27.32 MiB | 在两套造型间切换 |
| [只装 Q 版](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-ShianQ-v1.zip) | 2.72 MiB | 切换 Q 版大小 |
| [只装半身版](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-Shian-v1.zip) | 24.61 MiB | 切换半身版大小 |

[模型包 SHA-256 校验值](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/SHA256SUMS-models.txt) · [详细安装与切换说明](docs/setup.md#models)

1. 解压基础程序和模型包，分别放在两个固定文件夹。准备自己获准使用的 [Live2D Cubism Core](https://www.live2d.com/en/sdk/download/native/)（Windows x64），无需声库。
2. 如果窗沿正在运行，先从托盘退出。在模型包里双击 **`Start-Shian.cmd`**。按提示选择 `WindowSill.exe` 和 `Live2DCubismCore.dll`，程序会记住路径。
3. 以后用 **`Start-Shian.cmd`** 打开诗岸。直接打开 `WindowSill.exe` 默认显示内置小雀。

## 交给自己的 Agent 安装

把下面这段发给能操作你电脑的 Agent。把「双款」换成「Q 版」或「半身版」就能只装一套。**本项目的安装和适配邀请不包括 Claude Code（CC）。**

> 请按 https://github.com/caix42088-spec/WindowSill 的 AGENTS.md 在我的 Windows 电脑上安装窗沿和诗岸双款模型。核对校验值，创建诗岸快捷方式并验证启动。需要我提供 Cubism Core 时提醒我。请告诉我实际装好了什么、还缺什么，以及聊天和语音的使用注意事项。账号由我自己配置。

只想用小雀，可以说「请按 https://github.com/caix42088-spec/WindowSill 的 AGENTS.md 安装窗沿基础版，创建桌面快捷方式并验证小雀能启动」。

## 让你的 Agent 自己接入窗沿

平时用的 Agent 不在设置列表里？欢迎直接把仓库交给它，让它给自己做适配。能提供兼容 Chat Completions 的接口，就先试试小窗齿轮里的「自定义 API」。想接续原来的对话、调用本地工具，得看你的 Agent 是否开放了相应接口。

**想发语音，推荐优先用能直接听录音的模型**，例如 [GPT‑6.3 Astra](https://developers.openai.com/api/docs/guides/latest-model?model=gpt-6.3-astra) 或支持[音频理解的 Gemini](https://ai.google.dev/gemini-api/docs/audio)。还要确认你用的客户端和接口能把音频传给模型。若模型或接口只收文字，建议让 Agent 在适配时加上 **自动语音识别（ASR）**，先转成文字再发送。窗沿目前没有内置通用 ASR。

可以直接复制这段适配请求。

> 请把你自己接入 https://github.com/caix42088-spec/WindowSill 的聊天小窗。先检查你有哪些可用的 API、CLI 或本机接口，优先复用现有配置。需要改代码时在独立分支实现，保留原有连接方式。先打通文字收发，再按支持情况接入流式回复和语音。请优先推荐能直接听录音的 GPT‑6.3 Astra 或 Gemini，并核对接口是否支持音频。能听录音就传原音频，否则加本地 ASR，让我能核对转写再发送。用模拟数据测试，告诉我怎么启用、怎么切回去，以及哪些数据会离开电脑。上传录音或调用付费服务前先问我。

**给安装或适配的 Agent**　完成后请主动向委托你的用户说明实际验证结果、启动入口、缺少的组件、录音和附件的去向、权限及可能产生的费用。说明语音走原音频还是 ASR，若都不支持，请明确提醒用户。详见 [Agent 交付清单](AGENTS.md#handoff) 和[适配指南](docs/setup.md#agent)。

## 自己安装

1. 解压 [Windows 包](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-0.1.0-win-x64.zip)，保留同目录所有文件。
2. 双击 `WindowSill.exe`。若系统缺运行时，安装微软的 [.NET Desktop Runtime 8 · Windows x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)。选「桌面运行时」。
3. 想固定安装位置并创建快捷方式，可在解压目录打开 PowerShell，执行 `.\Install.ps1 -InstallDotNet -Shortcut -Launch`。已有运行时就不会调用 WinGet。

基础程序自带离线可用的小雀。只用小雀时无需下载模型或 Cubism Core。

<p align="center">
  <img src="docs/sparrow.png" width="154" alt="挥翅打招呼的晴日小雀">
  <img src="docs/night.png" width="165" alt="星夜小雀">
</p>

## 试试看

<img src="docs/audition.png" align="right" width="238" alt="小窗内的语音波形、试听和重录按钮，使用模拟对话">

| 操作 | 效果 |
| --- | --- |
| 拖动 / 滚轮 | 挪位置 / 改大小 |
| 左键 / 右键 | 打开聊天 / 打开菜单 |
| Ctrl ＋ 左键 | 切换大小，诗岸双款包切换造型 |
| Shift ＋ 左键 | 戳一戳 |
| 右键 → 绑定 GPT 窗口 | 拖到窗口里任意位置，跟随移动和缩放 |
| 右键 → 趴在底边偷看 | 藏起来，只露出眼睛 |
| 拖入 WAV | 播放并带动口型 |

<br clear="right">

聊天窗口右上角的齿轮可以选 **Codex 桌面**、**Codex CLI** 或 **自定义 API**。新装默认未绑定。CLI 和 API 支持流式输出。图片、音频和视频可显示预览，部分格式需要自行配置 FFmpeg。语音可先试听再发送。

想做歌可以[接入 SV2](docs/setup.md#sv2)。想知道还缺什么，按需查看[配置表和排错方法](docs/setup.md)。首次安装不会主动读取 QQ 事件、统计 Codex 用量、捕捉 SV2 音频或写入开机启动项。

## 从源码构建

安装 [.NET 8 SDK x64](https://dotnet.microsoft.com/download/dotnet/8.0)，在仓库根目录运行以下命令。项目使用 Windows Forms 和系统绘图库，无第三方 NuGet 包。

```powershell
dotnet build desktop/WindowSill.csproj -c Release -o bin
.\bin\WindowSill.exe
```

也可以在源码目录执行 `.\Install.ps1 -InstallDotNet -Launch`。离线测试和打包见[维护说明](https://github.com/caix42088-spec/WindowSill/blob/main/CONTRIBUTING.md)。

## 许可

诗岸模型包及顶部两张演示动图为非官方同人作品。模型、纹理和演示动图不适用代码许可。素材说明见各包内的 `README-zh.txt`。

源码按 [MIT + NO CLAUDE 1.0](LICENSE) 公开，采用[上游 MITNC 文本](https://github.com/the-shop/mitnc)。非排除方可依许可修改、分发和商用，须保留版权与许可声明并延续第 2 条。第 2(c) 条保留独立用户为自身非 Anthropic 目的选择工具的自由。本项目使用 `LicenseRef-MITNC-1.0`，含特定主体排除条款，按 [OSI 定义](https://opensource.org/osd) 归为源码可用项目。外部素材与服务各自适用原许可。
