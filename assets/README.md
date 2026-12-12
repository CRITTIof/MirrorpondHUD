# assets/ 仓库资产

应用打包时按需嵌入的原始素材，与 `src/` 代码分离，便于设计侧直接替换。

- `fonts/`：嵌入字体。Maple Mono NF CN 正体 + 斜体（默认界面字体）、Noto Sans SC（回退），SIL OFL 1.1。说明见 `fonts/README.md`。
- `icons/`：Lucide 图标字体，DLL 卡片插件通用图标，ISC 许可。
- `keycaps/`：ReiconFont 键帽字形与码位映射，SIL OFL 1.1。
- `brand/`：品牌标志源文件与派生图标。
- 根目录的 `*.af`（Affinity 设计源文件）不入库，见 `.gitignore`；`.svg`/`.png` 是导出件，可入库。

第三方许可证全文见仓库根 `THIRD-PARTY-NOTICES.md`。
