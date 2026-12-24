# 蒲瓜牌直播工具 · Pugua Live

蒲瓜牌直播工具（Pugua Live）的独立仓库，包含完整源码、更新公告、使用文档与本地版发布包。

## 下载

- 最新版：[Releases](https://github.com/Porgont/PuguaLive/releases/latest)
- 当前版本 V4.3：[PuguaLive-4.3.zip](https://github.com/Porgont/PuguaLive/releases/download/v4.3/PuguaLive-4.3.zip)

网页版入口：[https://cal.pugua.net/live/](https://cal.pugua.net/live/)（已冻结在 V4.3，仅保留在线排版、试弹幕与预览）。

## 版本线与更新

- 自 V4.3 起，本地版使用独立版本线，不再跟随 Conium Acid 工具箱版本号；后续功能更新仅在本仓库发布。
- 当前版本、更新公告分别维护在 [`version.json`](version.json)、[`updates.json`](updates.json) 与 [`updates-archive.json`](updates-archive.json)。
- 网页版冻结在 V4.3，适合在线排版、试弹幕与预览；需要接收实时弹幕、同步播放状态或接入 OBS / 哔哩哔哩直播姬时，请使用本地版。
- 网页版右上角「下载本地版」提供指向本仓库 Releases 的直链；也可在接入指南中勾选素材，由浏览器基于冻结的 V4.3 包生成带当前场景的定制 ZIP。

## 使用说明

1. 从 Releases 下载 `PuguaLive-4.3.zip` 并完整解压。
2. 打开解压后的 `PuguaLive` 文件夹，运行 `蒲瓜牌直播工具.exe`（或 `app/start.cmd`）。
3. 首次启动会在程序目录创建 `data` 文件夹；配置、素材、场景与备份都保存在这里。
4. 升级前请先退出旧版并备份整个 `data` 文件夹；解压新版到新目录后，再把备份复制到新版 EXE 同级目录。新目录已有 `data` 时不要直接覆盖。
5. 开机启动默认关闭，可在本地版中按需开启；不使用时请先退出托盘程序再移动或删除目录。

完整使用文档见 [`docs/GUIDE.md`](docs/GUIDE.md)，运行环境与启动器说明见 [`docs/NODE.md`](docs/NODE.md)，部署说明见 [`docs/DEPLOY.md`](docs/DEPLOY.md)。

## 源码结构

| 路径 | 内容 |
| --- | --- |
| `server.mjs` / `lib/` | 本地控制台服务、弹幕连接、音乐歌词、设备与房间页面 |
| `public/` | 控制台与只读画面页面源码（`studio.mjs`、`stage.mjs`、`layers.mjs` 等）及样式、素材 |
| `browser-bridge/` | 浏览器转发扩展（Edge / Chrome） |
| `desktop/` | Windows 启动器与托盘程序源码（C#，.NET Framework 4.8） |
| `deploy/`、`docs/` | 自建服务部署示例与开发/运行文档 |
| `test/` | Node 测试与浏览器冒烟脚本 |
| `tools/` | 音乐播放辅助脚本 |
| `updates.json`、`updates-archive.json`、`version.json` | 直播工具独立更新公告与版本号 |

## 源码运行与测试

开发环境需要 [Node.js 24 或更高版本](https://nodejs.org/en/download)：

```powershell
npm start          # 或 node server.mjs，打开本地控制台
npm test           # 运行 Node 测试
```

Windows 本地版的 Node.js 运行环境与启动器二进制不直接存入 Git，而是从已发布的干净压缩包按 `desktop/pins.json` 校验复用；重新编译与打包流程见 [`docs/NODE.md`](docs/NODE.md)。

## 许可

项目代码与随附素材的许可说明见 [`LICENSE`](LICENSE)；随包 Node.js 及第三方组件的许可随发布包附带。