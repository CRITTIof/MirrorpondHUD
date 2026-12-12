# Third-party notices

本项目以 **Apache License 2.0** 发布（见 `LICENSE` / `NOTICE`）。

本项目包含以下第三方字体资源。完整许可证文本随资源文件一起分发；这些资源保持各自许可证，
与 Apache 2.0 兼容，再分发时请保留对应许可证与版权声明。

## Lucide Icons

- 用途：DLL 卡片插件的通用图标字体（`LucideIcons` / `CardIcon`）
- 文件：`assets/icons/Lucide.ttf`
- 版本：`lucide-static` 1.66.0
- 来源：https://lucide.dev / https://www.npmjs.com/package/lucide-static
- 许可证：ISC License
- 许可证文本：`assets/icons/LICENSE.txt`
- 说明：`src/Contracts/Core/LucideIcons.cs` 的码位表由该版本的 `lucide.css` 生成。

## ReiconFont

- 用途：键帽字形与现有设置页图标
- 文件：`assets/keycaps/ReiconFont-Regular.ttf`
- 来源/映射：`assets/keycaps/README.md`、`assets/keycaps/MAPPING.md`
- 许可证：SIL Open Font License 1.1
- 许可证文本：`assets/keycaps/OFL.txt`

## Maple Mono NF CN

- 用途：默认界面字体（正文、设置页、卡片主文本）；混合排版的英文斜体由随包的 Italic 文件提供
- 文件：`assets/fonts/MapleMono-NF-CN-Regular.ttf`、`assets/fonts/MapleMono-NF-CN-Italic.ttf`
- 版本：7.900
- 来源：https://github.com/subframe7536/maple-font
- 许可证：SIL Open Font License 1.1
- 许可证文本：`assets/fonts/OFL.txt`

## Noto Sans SC

- 用途：默认字体加载失败时的回退字体（不再作为默认值）
- 文件：`assets/fonts/NotoSansSC-VF.ttf`
- 来源：https://github.com/notofonts/noto-cjk
- 许可证：SIL Open Font License 1.1
- 许可证文本：`assets/fonts/OFL.txt`

Lucide、ReiconFont、Maple Mono NF CN 与 Noto Sans SC 的字体文件只作为应用资源分发；修改 / 再分发时请保留对应许可证。
