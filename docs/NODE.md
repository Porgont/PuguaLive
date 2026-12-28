# Windows 本地版运行环境

## 使用者

完整解压到有写入权限的目录，再双击 `蒲瓜牌直播工具.exe`。适用于 Windows 10/11 x64 和 .NET Framework 4.8。请保留旁边的 `app` 文件夹，程序直接使用 `app/runtime/node.exe`，无需安装 Node.js、npm 或修改系统 PATH。`data` 文件夹会保存在 EXE 旁边。网页定制包里可能已经带有这个文件夹。

默认打开 WebView2 独立控制台。右击托盘图标可选择外部浏览器。缺少 WebView2 运行时会改用系统默认浏览器。

项目自行编译的启动器尚无发布者签名，Windows 可能提示未知发布者。请核实来源，保留系统安全保护。也可以使用 `app/start.cmd` 和 `app/stop.cmd` 启停服务。开发或远程部署使用适配系统的 [Node.js 24 或更高版本](https://nodejs.org/en/download)，详见[运行手册](DEPLOY.md)。

## 文件来源与许可

- [Node.js 24.24.0 LTS](https://nodejs.org/en/blog/release/v24.24.0) 使用[官方 Windows x64 ZIP](https://nodejs.org/dist/v24.24.0/node-v24.24.0-win-x64.zip)，[官方 SHA-256 清单](https://nodejs.org/dist/v24.24.0/SHASUMS256.txt)中的摘要为 `97cde0e6f2bfc44422cdb37ea507ca06f257b8bd70852ee532d44684e46561fc`。保留原始签名的 `node.exe` 和许可文件 `Node-LICENSE.txt`。

## 构建本地版

使用 Windows x64、.NET Framework 4.8 和 .NET SDK。在仓库根目录运行下面的命令。

```powershell
./tools/build-desktop.ps1 -OutputDir "$env:TEMP/PuguaLiveBuild"
```

脚本按 SHA-256 核验 WebView2 SDK，生成独立启动器、WebView2 依赖和内置转发扩展。把 `Launcher.exe` 改名为 `蒲瓜牌直播工具.exe`，与 `使用说明.txt` 放在解压目录顶层。将输出的 `runtime` 合并到 `app/runtime`，保留原版 Node.js 和许可。将 `room-bridge` 放到 `app/room-bridge`。原有的 `app/browser-bridge` 供外部浏览器使用。不要打包个人 data、浏览记录或任何证书私钥。

有受信任的代码签名证书时，指定 `-SigningThumbprint` 和证书指纹。构建脚本只查找当前用户个人证书库，使用 SHA-256 签名，并验证时间戳及签名者。若指定的证书不可用或验证失败，应停止发布。未指定证书时会输出未签名提示。

发布前更新 `version.json`、`updates.json` 和 `desktop/pins.json`。将同一份干净的 ZIP 上传到 GitHub Releases 和站内下载目录，比较两端的字节数及 SHA-256。网页版保持 V4.3，只同步本地版下载信息。

从 V4.8.2 起，`sources` 按以下顺序记录启动器构建输入。依次为 `tools/build-desktop.ps1`、`public/art/pugua.png` 和 `desktop` 内的 `Launcher.cs`、`TrayHost.cs`、`ConsoleWindow.cs`、`RoomRelay.cs`、`LocalReset.cs`、`Resources.cs`、`app.manifest`。文本统一使用 LF，图标按原始字节计算。将各文件的 SHA-256 小写十六进制值用单个 LF 连接，末尾不加换行，再计算一次 SHA-256。另行核对包内 `room-bridge` 与构建输出一致。
