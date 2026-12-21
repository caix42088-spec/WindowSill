# Install WindowSill · 安装窗沿

This file applies when the user asks to install this repository. It does not authorize an installation, upload or account login by itself. Follow the user's permissions and the [license](LICENSE).

## 先看用户选择

只安装窗沿时按下方默认步骤启动小雀。**用户明确要诗岸时**，下方基础安装和源码回退命令都去掉 `-Shortcut -Launch`，随后按「安装诗岸」处理。已安装相同版本可复用，避免重复安装。

## 拿到链接后

1. 目标是 **Windows x64 交互桌面**。在用户电脑上用 64 位 Windows PowerShell 5.1 或 PowerShell 7。若只有云端环境，直接给用户 [Windows 压缩包](https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/WindowSill-0.1.0-win-x64.zip)，不要把云端构建说成用户已安装。
2. 若尚未检出代码，在临时目录执行 `git clone --depth 1 --branch main https://github.com/caix42088-spec/WindowSill.git`，进入 WindowSill。无 Git 可下载[当前源码](https://github.com/caix42088-spec/WindowSill/archive/refs/heads/main.zip)并解压。不要覆盖已有工作区。
3. 阅读 `scripts/Install-Release.ps1` 和 `Install.ps1`。在仓库根目录执行下面的命令。已解压 Windows 发行包时改用 `.\Install.ps1` 和相同参数。

```powershell
.\scripts\Install-Release.ps1 -InstallDotNet -Shortcut -Launch
```

脚本优先走发布页，网络失败改走 GitHub 官方资产接口，始终核对脚本内固定的 SHA-256，只在缺少 .NET 8 时用 WinGet 补装。若用户不需要桌面图标，去掉 `-Shortcut`。若不允许安装依赖，去掉 `-InstallDotNet`。遇到系统安装确认由用户处理。若 Windows PowerShell 默认禁止本地脚本，可在无组织限制且审阅本地 Git 检出后仅对本次启动使用 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\Install-Release.ps1 -InstallDotNet -Shortcut -Launch`。不要关闭执行策略、SmartScreen 或安全软件。

4. 默认程序路径为 `%LOCALAPPDATA%\Programs\WindowSill\0.1.0\WindowSill.exe`。脚本依次验证音量和谱面响应、点击区域及真实窗口渲染。带 `-Launch` 时还检查启动后的进程和帧数。仅报告程序路径、是否可见、是否通过和缺少的可选配置，不要回传用户会话或完整状态。
5. 校验和不符就停止。若发布站点无法下载且本机有完整源码，可运行 `.\Install.ps1 -InstallDotNet -Shortcut -Launch` 从源码构建。源码模式要求 .NET 8 SDK，发行包只需 .NET 8 Desktop Runtime。WinGet 不可用时给出[微软官方下载页](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)。
6. 目标目录内容不一致时用新的 `-Destination`。若程序已运行，不结束进程或丢弃草稿。请用户从托盘退出旧版后再启动新版。若无法验证启动，明确报告。

## 安装诗岸

1. 按[模型选装指南](docs/setup.md#models)下载用户指定的一包。Q 版选 `ShianQ`，半身版选 `Shian`，两款都要或只说「安装诗岸」选 `Duo`。下载地址为 `https://github.com/caix42088-spec/WindowSill/releases/download/v0.1.0/` 加下表文件名。仅云端环境时提供对应直链及指南。
2. 用 `Get-FileHash -Algorithm SHA256` 核对下载包。与下列值不符就停止。解压至固定的新目录，保留所有子目录，审阅启动脚本。

```text
5aebb12b76fe702349aeacfa9bcb44676dca5f3ac5cbe86e55024ceaff96e36d  WindowSill-ShianQ-v1.zip
10b7345c8ed8fe40e275aeec1f979dfcbe18d92eaf534305a9a1988ed2722880  WindowSill-Shian-v1.zip
f95c1d9c6074bdc98799955af041802d26175e8ce3074a25d3c351bf79ccbb1f  WindowSill-Duo-v1.zip
```

3. 使用用户提供的可信 Windows x64 `Live2DCubismCore.dll`。缺少时提供 [官方入口](https://www.live2d.com/en/sdk/download/native/) 并说明尚未验证诗岸，等用户指定文件。不要代为接受协议、从非官方站点下载 DLL 或扫描用户磁盘。
4. 在模型包目录按指南使用 `-Exe` 和 `-Core` 的绝对路径，先运行 `Start-Shian.ps1` 的 `-CheckOnly` 检查，通过后按用户要求启动并验证窗口显示诗岸。用户需要快捷方式时，指向该目录的 `Start-Shian.cmd`，工作目录为模型包目录。保留已有快捷方式。

## 装好就停

告知实际安装的造型和启动入口。告诉用户左键打开聊天，再点齿轮配置。保留已有设置，不代填密钥、不读取私聊或会话历史、不代发测试消息、不替用户开启监听、麦克风、计费 API 或自启动。可选模型、FFmpeg、SV2 等见[配置指南](docs/setup.md)。不要搜索磁盘收集模型、DLL 或账号。
