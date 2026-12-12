# 嵌入字体

本目录的 TTF 都以 `<Resource>` 编进程序集（见根 `MirrorpondHUD.csproj`），运行时只能经 pack URI 加载（入口 `src/UiKit/HudFont.cs`），不会出现在系统字体表里。

## NotoSansSC-VF.ttf

- 字体：Noto Sans SC（可变字重），思源黑体同源字形。
- 用途：`StyleSettings.FontFamily` 默认值；设置页与卡片主文本默认字体。
- 加载方式：pack URI `./assets/fonts/#Noto Sans SC`；加载失败时 `HudFont` 退系统微软雅黑，再失败才退 Segoe UI。
- 文件体积：约 17 MB。仓库里只保留这一份，`samples/` 不再留副本。
- 授权：SIL OFL 1.1（`OFL.txt`），上游 https://github.com/notofonts/noto-cjk/blob/main/LICENSE 。

## 维护约定

- 字体是仓库资产：`.gitignore` 用 `!assets/fonts/*.ttf` 保留本目录，`samples/` 仍整体忽略，原始下载件不要留第二份。
- 字体文件很大，换字体前先评估仓库体积；不要为了字形差异同时保留两套 CJK 字体。
- 换字体版本时同步改 `THIRD-PARTY-NOTICES.md` 的版本号与 `OFL.txt` 的版权行。字体名写进 pack URI，写错只会在运行期静默回退，因此改完必须跑 `--selftest --isolated` 并重出设置页与卡片截图。
