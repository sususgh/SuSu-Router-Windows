# SuSu Router for Windows

A Windows 10/11 desktop host and controller for the SuSu Router OS OpenWrt x86_64 guest.

## Project architecture

OpenWrt is the actual router operating system and owns DHCP, DNS forwarding, NAT, firewall, IPv4/IPv6 routing, and router services. Windows provides the desktop application, runtime lifecycle control, setup wizard, diagnostics, recovery, and embedded dashboard.

The Windows edition must reuse the approved original SuSu Router OS Quickstart/iStoreOS-style UI. It must not replace that interface with a Windows-only console or reimplement OpenWrt networking services as parallel Windows services.

See [OpenWrt Runtime Host Architecture](docs/OPENWRT-RUNTIME-HOST-ARCHITECTURE.md) for the architecture decision, staged delivery plan, safety model, and release gates.

## Project goals

- Run as a normal Windows desktop application; do not replace Windows with a router-only operating system.
- Run a verified OpenWrt x86_64 guest through a supported virtualization provider.
- Keep the Windows host's management path and ordinary connectivity recoverable.
- Reuse the original SuSu Router OS Quickstart UI and connect it to the guest's authenticated rpcd/ubus API.
- Provide explicit WAN/LAN adapter selection, topology validation, IPv4/IPv6 diagnostics, health monitoring, and structured local logs.
- Package the desktop controller and verified guest provisioning workflow with a Windows installer.

## Repository layout

- `windows/SuSuRouter.Desktop/` — WPF desktop application, dashboard host, and diagnostics.
- `windows/installer/` — Inno Setup installer definition.
- `ui/quickstart/` — packaged Quickstart dashboard assets; must remain aligned with the approved OpenWrt UI v1.
- `docs/` — Windows design, OpenWrt runtime architecture, diagnostics, IPv6 validation, and host-continuity test plans.
- `.github/workflows/` — Windows build and runner-allocation diagnostic workflows.

## Current implementation status

The current application is still a desktop preview and diagnostics shell. It does **not** yet provision or run an OpenWrt guest, implement the authenticated guest ubus bridge, or route downstream traffic.

The current network-status endpoint truthfully reports routing, DHCP server, and DNS forwarding as unavailable, and the `/ubus` endpoint returns HTTP 501. Do not treat any preview installer as a functional router until the OpenWrt guest, real guest authentication, WAN/LAN isolation, rollback, crash recovery, and downstream-client tests pass.

## Build

Open `windows/SuSuRouter.Desktop/SuSuRouter.Desktop.csproj` with a compatible Visual Studio installation or build it with the .NET SDK on Windows. The installer script requires Inno Setup.

See [Windows README](windows/README.md) and the documents under [docs](docs/).

## Repository relationship

This is a separate Windows host/controller repository. The source of truth for the OpenWrt guest, router packages, and approved Quickstart UI is [sususgh/SuSu-Router-OS](https://github.com/sususgh/SuSu-Router-OS). Windows-specific host integration belongs here; OpenWrt router services remain in the OpenWrt repository.
