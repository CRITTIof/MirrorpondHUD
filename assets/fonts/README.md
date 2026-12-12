# 嵌入字体

本目录的 TTF 都以 `<Resource>` 编进程序集（见根 `MirrorpondHUD.csproj`），运行时只能经 pack URI 加载（入口 `src/UiKit/HudFont.cs`），不会出现在系统字体表里。

## MapleMono-NF-CN-Regular.ttf / MapleMono-NF-CN-Italic.ttf

- 字体族：`Maple Mono NF CN`（等宽 + 中文 + Nerd Font 图标），Version 7.900。
- 文件体积：Regular 20,564,436 B；Italic 21,289,212 B。仓库里只保留这一份，`samples/` 不再留副本。
- 两个文件 name 表的 family 都是 `Maple Mono NF CN`（style 分别为 Regular / Italic），所以 pack URI `./assets/fonts/#Maple Mono NF CN` 能同时取到正体与真斜体——混合排版里英文斜体靠这份 Italic，不用合成倾斜。
- 用途：`StyleSettings.FontFamily` 默认值；设置页与卡片主文本默认字体。
- 授权：SIL Open Font License 1.1（`OFL.txt`），上游 https://github.com/subframe7536/maple-font 。

## NotoSansSC-VF.ttf

- 字体：Noto Sans SC（可变字重），思源黑体同源字形。
- 用途：回退字体。Maple 加载失败时 `HudFont` 退到这里，再失败才退系统微软雅黑；默认值已不再是它。
- 授权：SIL OFL 1.1，上游 https://github.com/notofonts/noto-cjk/blob/main/LICENSE 。

## 维护约定

- 字体是仓库资产：`.gitignore` 用 `!assets/fonts/*.ttf` 保留本目录，`samples/` 仍整体忽略，原始下载件不要留第二份。
- 换字体版本时同步改 `THIRD-PARTY-NOTICES.md` 的版本号与 `OFL.txt` 的版权行。字体名写进 pack URI，写错只会在运行期静默回退，因此改完必须跑 `--selftest --isolated` 并重出设置页与卡片截图。
