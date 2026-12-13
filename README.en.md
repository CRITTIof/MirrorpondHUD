<h1 align="center">MirrorpondHUD</h1>

<p align="center">
  <a href="README.md">简体中文</a> | <b>English</b>
</p>

<p align="center">
  <b>Windows desktop card overlay: live system stats, a clock, keystrokes, a terminal, media, lyrics and game-account profiles — each in its own small window, click-through by default.</b>
</p>

<p align="center">
  <img alt="platform" src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6?logo=windows&logoColor=white">
  <img alt="dotnet" src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white">
  <img alt="arch" src="https://img.shields.io/badge/arch-x64%20%7C%20ARM64-555">
  <img alt="ui" src="https://img.shields.io/badge/UI-WPF-2C8EBB">
  <img alt="license" src="https://img.shields.io/badge/license-Apache_2.0-3DA639">
</p>

<p align="center">
  <img src="docs/assets/overlay.png" width="580" alt="Card overlay">
</p>

## Features

- **Cards**: info/text, data gauges, terminal, media, lyrics, game accounts, AI chat, file drop station and audio visualizer — nine card types that can be added, removed, reordered, made resident or bound to a hotkey.
- **Live data**: CPU / GPU / memory / disk / network / volumes / time / uptime, sampled through PDH on independent threads.
- **Template content**: placeholders such as `{cpu:0.0}%`, `{net_down}` and `{cpu_icon}`, with .NET format strings.
- **Appearance**: theme tokens, appearance packs, fonts / outlines / corner radius / shadow / acrylic / card motion / particle text; optional edge bar with a wipe-in entrance.
- **Layout snapshots**: save card order / residency / hotkeys / spacing; restoring never copies content or account credentials.
- **Plugins**: the built-in cards are runtime DLL plugins too; each card carries its own version (starting at `1.0.0`), and the manifest `appVersion` records the matching host version.
- **Single file**: one exe plus `plugins/cards/`; release pages only ship builds that require the .NET 8 Desktop Runtime.

## The nine cards

| Card | Content |
| --- | --- |
| Info & text | System info / clock / keystrokes / arbitrary text, four presets sharing placeholders |
| Data gauges | CPU / memory / GPU / disk; progress bar / ring / compact ring × square / round / segmented, nine combinations, selectable data items |
| Terminal | Per-card shell, working directory and timeout; each inner panel scrolls on its own |
| Media | Images / GIF / video; falls back to ffmpeg when system decoding fails |
| Lyrics | SMTC now-playing; local LRC / LRCLIB; Bilibili BV or link, subtitles (SESSDATA required) or anonymous BGM; pause control in settings |
| Game accounts | Read-only profiles for Arknights / Endfield / Wuthering Waves / Genshin / Star Rail / Zenless Zone Zero; selectable games and data items, compact ring / ring / progress bar; import from clipboard after QR or web login |
| AI chat | OpenAI-compatible endpoints; per-card URL / model / key (DPAPI) |
| File drop station | Drag in / copy / move / batch remove, recursive folders |
| Audio visualizer | WASAPI system-audio loopback; bars / waveform / ring modes with simplified frequency, sensitivity, smoothing and peak settings |

## Quick start

Download the latest build from [Releases](https://github.com/CRITTIof/MirrorpondHUD/releases). The installer is recommended and will detect and install the .NET 8 Desktop Runtime when needed:

| File | Applies to |
| --- | --- |
| `MirrorpondHUD-Setup.exe` | Regular PCs (x64), installs the runtime automatically |
| `MirrorpondHUD-x64-selfcontained.zip` | Regular PCs (x64), no .NET required |
| `MirrorpondHUD-arm64-selfcontained.zip` | Windows on ARM, no .NET required |
| `MirrorpondHUD-x64-requires-dotnet.zip` | Regular PCs (x64), requires the .NET 8 Desktop Runtime |
| `MirrorpondHUD-arm64-requires-dotnet.zip` | Windows on ARM, requires the .NET 8 Desktop Runtime |

Run from source:

```bat
git clone https://github.com/CRITTIof/MirrorpondHUD.git
cd MirrorpondHUD
run.bat
```

Configuration and logs live in `bin\Release\settings.json` and `bin\Release\mirrorpond.log`.

## Shortcuts

| Action | Default |
| --- | --- |
| Open settings | `F10` |
| Lock / unlock click-through | `F8` |
| Terminal card | `F9` (per card) |
| Show / hide all | unset (tray menu) |
| AI chat single-shot / polling | `Ctrl+Alt+Shift+M` |

Leaving a hotkey empty disables it. If an unmodified hotkey is taken, registration falls back to `Ctrl+Alt+<key>`; combinations that already have modifiers are only reported as inactive.

## Configuration

`settings.json` is at `SchemaVersion=8`; saving keeps a `.bak` and a corrupt file is preserved as `.broken-<timestamp>`.
`Cards` order is the overlay stacking order; `Extras.command` / `Extras.media` / `Extras.lyrics` / `Extras.account` / `Extras.data` belong to their cards.
Appearance (`Style`) is global; cards only own content and position.

## Build & publish

Requires the .NET 8 SDK:

```bat
dotnet build MirrorpondHUD.csproj -c Release
run.bat        :: build and run
build.bat      :: build only
publish.bat    :: produce four single-file packages (x64 / ARM64 × self-contained / requires-runtime)
```

Full plugin development guide: [card plugin guide](docs/guides/dll-card-plugin-guide-DLL卡片插件指南.md); documentation index: [docs/README.md](docs/README.md).

## Known limitations

- Development favors the final design over backward compatibility; since 2.14.7 historical schemas are no longer migrated in a chain — only the one-time v6→v8 and v7→v8 migrations remain (0–5 are treated as corrupt).
- Video child windows cannot be drawn inside a layered window, so card drag/click does not work over the video area.
- Cards that need typing or clicking (AI / terminal / drop station / buttons) stay clickable and block desktop clicks beneath.
- AI context lives in memory only and is cleared on restart or hide; responses are non-streaming.
- Acrylic is off by default; see [acrylic trade-offs](docs/research/glass-implementations-毛玻璃实现取舍.md).
- Particle text and the SMTC fallback clock cannot detect seek in some players.

## License

Apache License 2.0, see [LICENSE](LICENSE) and [NOTICE](NOTICE); third-party font licenses in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
