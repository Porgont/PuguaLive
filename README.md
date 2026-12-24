# 蒲瓜牌直播工具 · Pugua Live

蒲瓜牌直播工具（Pugua Live）的独立发布仓库，用于分发本地版安装包与更新公告。

## 下载

- 最新版：[Releases](https://github.com/Porgont/PuguaLive/releases/latest)
- 当前版本 V4.3：[PuguaLive-4.3.zip](https://github.com/Porgont/PuguaLive/releases/download/v4.3/PuguaLive-4.3.zip)

网页版入口：[https://cal.pugua.net/live/](https://cal.pugua.net/live/)（已冻结在 V4.3，仅保留在线排版、试弹幕与预览）。

## 版本线与更新

- 自 V4.3 起，本地版使用独立版本线，不再跟随 Conium Acid 工具箱版本号；后续功能更新仅在本仓库 Releases 发布。
- 网页版冻结在 V4.3，适合在线排版、试弹幕与预览；需要接收实时弹幕、同步播放状态或接入 OBS / 哔哩哔哩直播姬时，请使用本地版。
- 网页版右上角「下载本地版」提供指向本仓库 Releases 的直链；也可在接入指南中勾选素材，由浏览器基于冻结的 V4.3 包生成带当前场景的定制 ZIP。

## 使用说明

1. 从 Releases 下载 `PuguaLive-4.3.zip` 并完整解压。
2. 打开解压后的 `PuguaLive` 文件夹，运行 `PuguaLive.exe`。
3. 首次启动会在程序目录创建 `data` 文件夹；配置、素材、场景与备份都保存在这里。
4. 升级前请先退出旧版并备份整个 `data` 文件夹；解压新版到新目录后，再把备份复制到新版 EXE 同级目录。新目录已有 `data` 时不要直接覆盖。
5. 开机启动默认关闭，可在本地版中按需开启；不使用时请先退出托盘程序再移动或删除目录。

完整说明与迁移步骤见 [Conium Acid 工具箱 · 直播工具](https://cal.pugua.net/live/) 的接入指南，以及发布包内的 `README.md`。
