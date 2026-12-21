# Install WindowSill · 安装窗沿

This file applies when the user asks to install this repository. It does not authorize an installation, upload or account login by itself. Follow the user's permissions and the [license](LICENSE).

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

## 装好就停

默认交付内置小雀。告诉用户左键打开聊天，再点齿轮配置。保留已有设置，不代填密钥、不读取私聊或会话历史、不代发测试消息、不替用户开启监听、麦克风、计费 API 或自启动。自备的模型、FFmpeg、SV2 等见[配置指南](docs/setup.md)。不要搜索磁盘收集模型、DLL 或账号。
