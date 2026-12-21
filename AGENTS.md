# Install WindowSill · 安装窗沿

This file covers user-requested installation and chat integration. The project author excludes Claude Code (CC) from this invitation. It does not authorize an installation, upload or account login by itself. Follow the user's permissions and the [license](LICENSE).

## 先看用户选择

只安装窗沿时按下方默认步骤启动小雀。**用户明确要诗岸时**，下方基础安装和源码回退命令都去掉 `-Shortcut -Launch`，随后按「安装诗岸」处理。已安装相同版本可复用，避免重复安装。

若用户只要求适配自己的 Agent，直接看[适配指南](docs/setup.md#agent)，不要自动安装、替换或启动其现有桌宠。仅要求安装时，不主动修改代码。

## 拿到链接后

1. 目标是 **Windows x64 交互桌面**。在用户电脑上用 64 位 Windows PowerShell 5.1 或 PowerShell 7。若只有云端环境，直接给用户 [Windows 压缩包](https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.1/WindowSill-0.2.1-win-x64.zip)，不要把云端构建说成用户已安装。
2. 若尚未检出代码，在临时目录执行 `git clone --depth 1 --branch main https://github.com/caix42088-spec/WindowSill.git`，进入 WindowSill。无 Git 可下载[当前源码](https://github.com/caix42088-spec/WindowSill/archive/refs/heads/main.zip)并解压。不要覆盖已有工作区。
3. 阅读 `scripts/Install-Release.ps1` 和 `Install.ps1`。在仓库根目录执行下面的命令。已解压 Windows 发行包时改用 `.\Install.ps1` 和相同参数。

```powershell
.\scripts\Install-Release.ps1 -InstallDotNet -Shortcut -Launch
```

脚本优先走发布页，网络失败改走 GitHub 官方资产接口，始终核对脚本内固定的 SHA-256，只在缺少 .NET 8 时用 WinGet 补装。若用户不需要桌面图标，去掉 `-Shortcut`。若不允许安装依赖，去掉 `-InstallDotNet`。遇到系统安装确认由用户处理。若 Windows PowerShell 默认禁止本地脚本，可在无组织限制且审阅本地 Git 检出后仅对本次启动使用 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\Install-Release.ps1 -InstallDotNet -Shortcut -Launch`。不要关闭执行策略、SmartScreen 或安全软件。

4. 默认程序路径为 `%LOCALAPPDATA%\Programs\WindowSill\0.2.1\WindowSill.exe`。脚本依次验证音量和谱面响应、点击区域及真实窗口渲染。带 `-Launch` 时还检查启动后的进程和帧数。仅报告程序路径、是否可见、是否通过和缺少的可选配置，不要回传用户会话或完整状态。
5. 校验和不符就停止。若发布站点无法下载且本机有完整源码，可运行 `.\Install.ps1 -InstallDotNet -Shortcut -Launch` 从源码构建。源码模式要求 .NET 8 SDK，发行包只需 .NET 8 Desktop Runtime。WinGet 不可用时给出[微软官方下载页](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)。
6. 目标目录内容不一致时用新的 `-Destination`。若程序已运行，不结束进程或丢弃草稿。请用户从托盘退出旧版后再启动新版。若无法验证启动，明确报告。

## 安装诗岸

从旧版升级时，保留用户已有的模型、配置和旧程序。已有完整模型包时可以复用，显式传入新版 `-Exe` 和可信的 `-Core` 路径。先用 `-CheckOnly` 验证，再按用户要求启动，确认旧快捷方式没有指回旧程序。

1. 按[模型选装指南](docs/setup.md#models)下载用户指定的一包。Q 版选 `ShianQ`，半身版选 `Shian`，两款都要或只说「安装诗岸」选 `Duo`。下载地址为 `https://github.com/caix42088-spec/WindowSill/releases/download/v0.2.1/` 加下表文件名。仅云端环境时提供对应直链及指南。
2. 用 `Get-FileHash -Algorithm SHA256` 核对下载包。与下列值不符就停止。解压至固定的新目录，保留所有子目录，审阅启动脚本。

```text
b60a2a6d2f78aa31006a5ff5ddf268e3fed776c69aba930127b55e40d544205a  WindowSill-ShianQ-v3.zip
1d37bbada4b9022ba880f44be867a3016baef62823661d64feb37f994310092e  WindowSill-Shian-v3.zip
c712ec98ba0aa628e854b0f31bb17684c6f6ec0fccdb1c5b30fb28d0999442fb  WindowSill-Duo-v3.zip
```

3. 已有用户提供的可信 Windows x64 `Live2DCubismCore.dll` 时直接复用。缺少时主动提供以下选择，别要求用户自己定位 DLL。若已得到明确确认或已提供官方 ZIP，直接继续。

   > 请在 [Live2D 中文官网](https://www.live2d.com/zh-CHS/sdk/download/native/) 阅读并同意协议和隐私政策，完成页面要求。你已完成这些步骤并授权我从官网下载 Native SDK 吗？如果已经下载，直接给我 ZIP 的本机路径即可。

   阅读 [Get-CubismCore.ps1](scripts/Get-CubismCore.ps1)，在仓库根目录按情况选一条命令，保留返回的绝对路径。下载或提取失败就停在此步，显示原因和[官网入口](https://www.live2d.com/zh-CHS/sdk/download/native/)，可以改用官网 ZIP。不要代用户接受协议、代填邮箱、扫描硬盘或使用第三方下载站。

   - 已有官方 ZIP 时优先使用 `$core = .\scripts\Get-CubismCore.ps1 -SdkZip $zipPath`，其中 `$zipPath` 为用户提供的 ZIP 路径。
   - 用户确认已完成官网要求并授权下载后，执行 `$core = .\scripts\Get-CubismCore.ps1 -OfficialDownloadConfirmed`。

4. 在模型包目录运行 `.\Start-Shian.ps1 -Exe $exe -Core $core -CheckOnly`，其中 `$exe` 是基础程序的绝对路径。确认输出 `Checks passed`，检查截图中的所选造型。按用户要求启动时去掉 `-CheckOnly` 再运行，并验证窗口显示诗岸。用户需要快捷方式时，指向该目录的 `Start-Shian.cmd`，工作目录为模型包目录。保留已有快捷方式和聊天适配。

<a id="handoff"></a>
## 交付前，请主动告诉用户

- **从哪里启动**　说明实际安装的造型、启动入口和验证结果。诗岸用 `Start-Shian.cmd`，直接打开 `WindowSill.exe` 默认是小雀。列出还需用户提供的组件，区分模型显示、对话、听录音和合成语音的验证结果。
- **连到了哪里**　左键打开聊天，再点齿轮。说明是否绑定了对话、是否支持流式回复、如何切回原连接。自定义 API 可能收费，CLI 或桌面 Agent 会使用本机已有的账号和权限。
- **录音怎么处理**　推荐支持原生音频输入的模型，例如 GPT‑6.3 Astra 或支持音频的 Gemini。核实客户端、接口、模型整条路径。如果其中一环不支持音频，建议在适配中加入 ASR（自动语音识别），优先本地转写、预览再发送。说明录音、转写及附件会交给谁，是否离开本机、是否收费。未验证时明确告知。
- **如何安全使用**　首次录音前提醒用户可在「按键映射与录音」开启「录完先预览，再点发送」。默认保留原有设置，不代填密钥、不读取私聊、不擅自发消息、上传录音、启用监听或自启动。需要联网测试、付费调用或真实数据时，先核对用户授权。

在当前对话向用户交付即可。无需向仓库作者或第三方回传用户信息。
