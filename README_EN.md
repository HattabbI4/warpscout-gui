<div align="center">

<img src="Assets/app.png" width="84" alt="Warpscout GUI" />

<h1>Warpscout GUI</h1>

<p>A native Windows 10/11 desktop client (Fluent 2 / Mica) for the <a href="https://github.com/vernette/warpscout">warpscout</a> scanner.</p>

<p>
  <a href="https://github.com/HattabbI4/warpscout-gui/releases/latest"><img src="https://img.shields.io/github/v/release/HattabbI4/warpscout-gui?style=flat-square&label=Release" alt="Latest Release" /></a>
  <a href="https://github.com/HattabbI4/warpscout-gui/releases"><img src="https://img.shields.io/github/downloads/HattabbI4/warpscout-gui/total?style=flat-square&label=Downloads" alt="Total Downloads" /></a>
  <a href="https://github.com/HattabbI4/warpscout-gui/actions/workflows/ci.yaml"><img src="https://img.shields.io/github/actions/workflow/status/HattabbI4/warpscout-gui/ci.yaml?branch=master&style=flat-square&label=CI" alt="CI Status" /></a>
  <img src="https://img.shields.io/badge/Windows-10%2F11%20x64-0078D6?style=flat-square" alt="Windows 10/11 x64" />
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 8.0" />
  <a href="LICENSE"><img src="https://img.shields.io/github/license/HattabbI4/warpscout-gui?style=flat-square&label=License" alt="License" /></a>
</p>

<p>
  <a href="README.md">Русский</a> · <strong>English</strong>
</p>

</div>

---

**[macOS version](https://github.com/HattabbI4/warpscout-gui-macos)**

## Features

- **Native Windows 11 UI (Fluent 2 / Mica):** Windows 11 Mica backdrop, dark theme, collapsible sidebar, and instant `RU` / `EN` language switching powered by [WPF-UI](https://github.com/lepoco/wpfui).
- **`warpscout.exe` Core & WARP Account Management:**
  - Automatically downloads and updates `warpscout.exe` from [vernette/warpscout](https://github.com/vernette/warpscout) releases on first launch.
  - Supports overriding or picking a custom core binary path in **Settings**.
  - Automatic Cloudflare WARP account registration and one-click device key regeneration.
- **One-Click & Advanced Scanning:**
  - Supports **AmneziaWG**, **AmneziaWG 3.1** (`padding`, handshake timings, `random-trailers`, `disable-cookies`), **WireGuard**, **MASQUE (QUIC)**, and **MASQUE H2 (TCP)**.
  - Configurable Cloudflare node exclusion (e.g., `DME`), in-tunnel ping verification (`-P`), full subnet scanning (`-f`), and speed testing (`-speed`).
  - Dedicated **Advanced Scanner** tab for passing custom CLI flags directly to `warpscout scan`.
- **Servers and local proxy.** The live table highlights the best server. Click an address to copy it. The built-in SOCKS5 proxy listens on `127.0.0.1:1080`. You can minimize to the tray and enable a warning when exiting with the proxy running.
- **Config export.** Choose **Save config** for the best server or **Config** in a table row. Formats include the native profile, Xray (WireGuard, AmneziaWG via 3x-ui, MASQUE H2/H3 with Xray 26.10.21+), and sing-box (WireGuard). As in [warpscout 0.19.0](https://github.com/vernette/warpscout/releases/tag/v0.19.0), the JSON array goes in Xray’s `outbounds` or sing-box’s `endpoints`. Exported files contain private keys.
- **Multiple servers in one file.** On the Servers tab, check the rows you want and choose **Export**. Pick YAML for Throne / Mihomo or a compatible JSON format for Xray / sing-box. The same menu lets you copy addresses without keys. Profiles follow the table order. Use Mihomo for WARP-in-WARP YAML. Throne 1.4.6 imports separate profiles and drops the link to the outer tunnel.
  - With `-through`, `-gen-junk` or `-gen-i1`, you can copy addresses while waiting for the core profile. If the scan was interrupted, run it again without `-conf` or with `-conf-type native`.
  - `Shift` + click a checkbox to select a range, `Ctrl+A` to select all, or `Esc` to clear the selection.
  - Click a column header to cycle through ascending, descending and original order. Your selection stays until you start a new scan.
- **Built-in App Auto-Updater:** Checks GitHub Releases for updates, downloads in the background with SHA-256 verification, displays localized release notes, and supports rollback to previous versions (`v0.5.0`+).

## Screenshots

| Server Scanner | Advanced Scanner |
| :---: | :---: |
| ![Server Scanner](docs/screenshots/scanner-en.png) | ![Advanced Scanner](docs/screenshots/advanced-en.png) |

| Working Servers & SOCKS5 Proxy | Settings & Updates |
| :---: | :---: |
| ![Working Servers and Local SOCKS5 Proxy](docs/screenshots/servers-en.png) | ![Settings and Application Updates](docs/screenshots/settings-en.png) |

<details>
<summary>Server Scanner with collapsed sidebar</summary>

![Server Scanner with collapsed sidebar](docs/screenshots/scanner-collapsed-en.png)

</details>

## Installation

Download the build that fits your setup from [Releases](https://github.com/HattabbI4/warpscout-gui/releases):

| Build | Asset | Size | Requirements |
| --- | --- | --- | --- |
| **Standalone** | `warpscout-gui_<version>_windows_amd64_standalone.exe` | ~66 MB | Windows 10/11 (x64), zero prerequisites |
| **Lite** | `warpscout-gui_<version>_windows_amd64_lite.exe` | ~6 MB | Windows 10/11 (x64) + [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) |

> On first launch, the app automatically fetches the latest `warpscout.exe` core. Both the GUI and the core can be updated directly from **Settings**.

## Building from Source

Requires Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).

```powershell
git clone https://github.com/HattabbI4/warpscout-gui.git
cd warpscout-gui

# Run unit tests
dotnet test WarpscoutGui.Tests/WarpscoutGui.Tests.csproj -c Release

# Framework-dependent single-file build (requires .NET 8 Desktop Runtime installed)
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish

# Self-contained single-file build (runs on any Windows 10/11 PC without .NET installed)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

## License

Licensed under the MIT License — see [LICENSE](LICENSE) for details.

## Credits

- [vernette/warpscout](https://github.com/vernette/warpscout) — CLI scanner core for WARP endpoint discovery, config export, and local SOCKS5 proxying.
- [lepoco/wpfui](https://github.com/lepoco/wpfui) — WPF-UI library providing Windows 11 Fluent Design 2 controls and Mica backdrop support.
