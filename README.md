# 窗沿 · WindowSill

一只会趴在屏幕边上偷看的 Windows 桌宠。拖到喜欢的位置，点一下就能聊天。做歌时，把 WAV 拖到它身上，它会跟着开口。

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

## 交给 Agent 安装

把下面这句话发给能操作你电脑的 Agent。可将「双款」换成「Q 版」或「半身版」。

> 请按 https://github.com/caix42088-spec/WindowSill 的 AGENTS.md 在我的 Windows 电脑上安装窗沿和诗岸双款模型，核对校验值，创建诗岸桌面快捷方式并验证启动。需要我提供 Cubism Core 时提醒我。聊天账号由我自己配置。

只想用小雀，可以直接说「请按 https://github.com/caix42088-spec/WindowSill 的 AGENTS.md 安装窗沿基础版，创建桌面快捷方式并验证小雀能启动」。

**For installation agents** — Follow [AGENTS.md](AGENTS.md). Install a model pack only when requested. Leave unrelated integrations disabled.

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

诗岸模型包为非官方同人作品。模型和纹理单独提供，不适用代码许可。素材说明见各包内的 `README-zh.txt`。

源码按 [MIT + NO CLAUDE 1.0](LICENSE) 公开，采用[上游 MITNC 文本](https://github.com/the-shop/mitnc)。非排除方可依许可修改、分发和商用，须保留版权与许可声明并延续第 2 条。第 2(c) 条保留独立用户为自身非 Anthropic 目的选择工具的自由。本项目使用 `LicenseRef-MITNC-1.0`，含特定主体排除条款，按 [OSI 定义](https://opensource.org/osd) 归为源码可用项目。外部素材与服务各自适用原许可。
