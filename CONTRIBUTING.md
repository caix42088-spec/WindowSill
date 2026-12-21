# 维护窗沿

桌宠和测试入口在 `desktop/Program.cs`，交互状态在 `Pet.cs`，内置角色在 `Seed.cs`。`Stage.cs` 处理绘制和点击坐标，`Motion.cs` 驱动动作。聊天按连接方式拆分为 `ChatBridge.cs`、`ChatCli.cs` 和 `ChatApi.cs`。

在 Windows x64 上安装 .NET 8 SDK，打开交互式桌面，进入仓库根目录。

```powershell
.\scripts\Test.ps1 -Desktop
```

去掉 `-Desktop` 可跳过聊天窗口、绑定流程和实际窗口测试。聊天测试使用模拟请求和录音。不要提交本机的 `qa`、配置、日志、凭据、附件、模型或第三方二进制文件。复现问题优先用生成的测试数据。提交贡献需具有相应授权并同意项目[许可](LICENSE)。

## 生成本地发行包

同步项目、安装脚本、下载链接的版本号，检查变更，提交到本地 Git 后执行以下命令。

```powershell
.\scripts\Pack.ps1 -OutputDir ..\WindowSill-release
```

打包从当前 Git 提交导出源码，在独立目录构建，只复制列明的文件，并生成 SHA-256 清单。不会推送或创建 Release。新版本上传后，更新主分支 scripts/Install-Release.ps1 的版本、资产编号和固定摘要，核验实际下载。发布前复核文件列表、第三方权利和截图内容，检查安装脚本能在未绑定聊天的电脑启动。
