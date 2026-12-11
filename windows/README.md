# Windows Desktop Preview

This branch contains the first Windows desktop packaging scaffold.

## What this preview build includes

- A normal Windows desktop window with minimize, maximize, and close controls.
- The exact shared dashboard files from `ui/quickstart/` are packaged into the app; the dashboard is not independently redesigned.
- A loopback-only HTTP host on `127.0.0.1:17890` supplies live Windows network-interface byte counters to the existing traffic dashboard.
- The read-only network-status endpoint now inventories Windows adapters, link state, MAC address, interface index, MTU, DHCP status, IPv4/IPv6 addresses, gateways, and observed DHCP servers.
- A self-contained .NET 8 x64 publish and Inno Setup installer workflow.
- Microsoft Edge WebView2 Evergreen Runtime bootstrapper installation.

## Installation guide

Follow the [Windows 10/11 installation guide](../docs/INSTALL-WINDOWS.md). It explains how to distinguish the downloaded artifact ZIP from the `.exe` installer, verify filenames, start setup with administrator privileges, wait for WebView2 installation, and collect setup logs.

## Important: preview only, not a working soft router yet

This installer does **not** enable packet forwarding, NAT, DHCP server, DNS forwarding, firewall rules, transparent proxying, or DHCP takeover. It does not modify Windows routes, adapters, DNS, ICS, bridge settings, or firewall rules. The OpenWrt ubus management bridge and the privileged network manager are not implemented in this first shell.

The existing dashboard's OpenWrt administration calls will therefore report that the management bridge is unavailable. Do not use this preview as a router or connect downstream clients expecting it to route traffic.

## Build and artifact

GitHub Actions workflow: `.github/workflows/build-windows-desktop.yml`

On a successful run, download the `SuSu-Router-Windows-x64-preview` artifact from the workflow run. The installer filename is `SuSu-Router-Setup.exe`.

## Next implementation gates

1. Add a least-privilege Windows network manager and authenticated local IPC.
2. Define a typed adapter-selection and topology-validation contract using the live read-only inventory; no adapter changes are permitted in this stage.
3. Implement and test a forwarding backend (OpenWrt VM or native backend) without disrupting Windows host connectivity.
4. Implement bypass DHCP-server takeover with detection of competing DHCP servers and explicit user confirmation.
5. Implement deterministic Stop/X cleanup, rollback journal, and crash recovery.
6. Run the host-continuity test gate in [WINDOWS-HOST-CONTINUITY-TESTS.md](../docs/WINDOWS-HOST-CONTINUITY-TESTS.md), plus Windows 10/11 tests with physical adapters and separate downstream clients before labeling any build a functional router release.

## Windows diagnostics and topology validation (implemented; read-only)

- Application, UI-thread, AppDomain, and unobserved background-task exceptions are written as rotating JSON Lines logs under `%LOCALAPPDATA%\\SuSuRouter\\logs\\`.
- Logs rotate at 5 MiB and retain up to five archived files. Logging failures are intentionally swallowed so diagnostics cannot crash the application.
- Common credential assignments and URL query strings are redacted before writing. Review exported logs before sharing them; local paths and other environment details may still appear in stack traces.
- The loopback endpoint `/cgi-bin/susu-diagnostics` reports the application version, uptime, and current log-file path.
- The loopback endpoint `/cgi-bin/susu-topology-validate?wan_id=...&lan_id=...` performs read-only WAN/LAN validation: adapter existence, distinct selection, link state, WAN gateway visibility, and IPv4 subnet overlap.
- Topology validation does not configure adapters, routes, DHCP, DNS, NAT, firewall rules, or forwarding. DHCP server discovery is not yet an active conflict probe.

## Current implementation boundary

The diagnostics logger and read-only topology validator are code changes, not a claim that the Windows router backend is complete. OpenWrt VM provisioning, authenticated privileged IPC, forwarding, NAT, DHCP/DNS services, rollback, crash recovery, and Windows host-continuity tests remain release blockers.
