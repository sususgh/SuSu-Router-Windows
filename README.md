# SuSu Router for Windows

An independent Windows 10/11 desktop soft-router application.

## Project goals

- Run as a normal Windows desktop application; do not replace Windows with a router-only operating system.
- Keep the desktop, browser, messaging apps, Steam, and games usable while routing services run.
- Provide network-adapter inventory, topology validation, IPv4/IPv6 diagnostics, and structured local logs.
- Package the desktop application with a Windows installer.

## Repository layout

- `windows/SuSuRouter.Desktop/` — WPF desktop application and network diagnostics.
- `windows/installer/` — Inno Setup installer definition.
- `docs/` — Windows design, diagnostics, IPv6 validation, host-continuity test plans, and installation guidance.
- `.github/workflows/` — Windows build and runner-allocation diagnostic workflows.

## Installation

See the [Windows 10/11 installation guide](docs/INSTALL-WINDOWS.md) for download, ZIP-versus-EXE handling, administrator startup, WebView2 installation, and log collection.

## Current implementation status

This migration contains the Windows desktop foundation and diagnostics from the `windows-soft-router` branch. It does **not** mean the full soft-router dataplane is complete.

Packet forwarding, NAT, DHCP server, DNS forwarding, privileged network configuration, rollback journaling, and crash recovery still require implementation and Windows-host testing. Do not treat the application as a production router until those components and recovery behavior are verified.

## Build

Open `windows/SuSuRouter.Desktop/SuSuRouter.Desktop.csproj` with a compatible Visual Studio installation or build it with the .NET SDK on Windows. The installer script requires Inno Setup.

See [Windows README](windows/README.md) and the documents under [docs](docs/).

## Migration note

Migrated from `sususgh/SuSu-Router-OS` branch `windows-soft-router` as an independent Windows project. The original repository and branch remain unchanged. OpenWrt/Linux-only package and web-UI changes were intentionally not copied into this Windows repository.
