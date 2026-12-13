# SuSu-Router-OS — Windows Desktop Router Branch

Branch: `windows-soft-router`  
Base: `main`

## Product definition

A normal Windows desktop application that provides router/forwarding functions while Windows remains fully usable as the host OS. It is not a bootable replacement OS and must not take over the desktop or require the user to enter a VM console.

The user can browse the web, work, play games, and use other Windows applications while the router feature is active. The app window supports normal minimize, maximize, and close controls.

**Close behavior:** clicking the window's X initiates a quiet, orderly shutdown of this app's forwarding engine/guest and its app-owned network resources, then exits the app. No confirmation dialog by default, no tray-only resident mode, and no unrelated Windows network settings are changed. The UI may show a brief "Stopping and restoring network…" state while cleanup completes; it must not terminate before cleanup has completed or hand off to an undisclosed background router.

## UI parity — mandatory

The Windows branch must use the **same graphical interface as the main branch**. This is a hard compatibility requirement, not an optional visual reference.

- Treat `main`'s locked **UI Version 1** and `docs/UI-DESIGN-CONTRACT.md` as the source of truth.
- Reuse the same dashboard frontend, styles, icons, chart layout, colors, typography, spacing, traffic graphs, animations, and interaction patterns from `ui/quickstart/`. Do not independently redesign or recreate a visually similar Windows dashboard.
- The Windows desktop program should host that shared UI (for example, in a WebView2 shell) and connect it to the Windows/backend adapter layer. The native Windows title bar may provide minimize, maximize, and X; the dashboard content itself must remain the same.
- Do not remove, rearrange, shrink, or replace the existing upload/download panels or live traffic visualization.
- Windows-specific functions (adapter selection, mode selection, start/stop, permissions, diagnostics) must be integrated using the existing visual language and without changing the approved dashboard composition. Use existing settings/panels or a consistent secondary view where necessary.
- Keep shared UI code in one canonical source wherever practical. Avoid a divergent Windows-only copy. When `main` changes the approved shared UI, bring those changes into this branch and run visual parity checks.
- Any proposed change to the locked UI requires the user's explicit approval first.

**Acceptance:** compare the Windows app dashboard with the current `main` dashboard at the same viewport and state. The structure, visual appearance, chart placement, and interaction behavior must match; only host window chrome and genuinely platform-specific integration may differ.

## Windows logon startup

The desktop shell exposes a per-user startup toggle. When enabled, it registers the installed executable under the current user's Windows Run key and launches the dashboard after that user signs in. It does not install a boot-time service, does not run before interactive sign-in, and does not automatically enable forwarding. Persistent router operation across sign-out or dashboard exit requires the separate privileged forwarding service described in the architecture below.

## Operating modes

### 1. Full soft-router mode

- Explicitly selected WAN and LAN interfaces.
- Routes traffic from downstream LAN clients to the upstream WAN.
- NAT, firewall, DHCP and DNS services are available when enabled.
- Supports IPv4 and IPv6 according to the selected backend and tested configuration.
- Windows host connectivity remains available; host traffic must not be accidentally black-holed or forced through the guest.
- Two physical network interfaces are the recommended first-release topology.

### 2. Bypass-router mode

- Designed to sit alongside an existing main router, using the LAN topology selected by the user.
- Provide a **DHCP takeover** option: after the user has manually disabled DHCP on the main router (or explicitly confirms that it is disabled), the SuSu Router DHCP **server** is enabled to assign LAN addresses, gateway, and DNS settings to clients.
- This takeover mode is distinct from DHCP Relay. Do not label a local DHCP server as "DHCP Relay".
- Detect another active DHCP server before enabling the SuSu DHCP server. Warn and block activation when competing DHCP servers are detected, unless the user resolves the conflict.
- The user chooses a fixed LAN address outside the client allocation pool and configures the upstream gateway.
- The bypass router provides the configured gateway forwarding/NAT, DNS forwarding, firewall, and any explicitly supported proxy functions.
- Clearly distinguish gateway forwarding, DNS forwarding, application proxying, and DHCP service; do not claim transparent forwarding unless packet capture, forwarding, return routing, and failure recovery have been tested.
- Do not attempt to change the main router's settings remotely or silently. Give the user clear instructions and require confirmation.

The user can switch modes from the app. The app validates address conflicts, subnet overlap, DHCP conflicts, and presents the exact network changes before applying them.

## Normal desktop workflow

1. Install `SuSu-Router-Setup.exe`.
2. Open `SuSu-Router.exe` like any other Windows program.
3. See the same UI Version 1 dashboard as the main branch; choose Full Soft Router or Bypass Router in the existing visual language.
4. Inspect adapter and network status, then click **Start** to enable forwarding.
5. Continue using the Windows desktop and browsing the web normally.
6. Click **Stop**, or click the window's **X** to stop forwarding and close the app.
7. Reopen the app whenever router functions are needed again.

The forwarding engine is a managed OpenWrt x86_64 guest. Windows provides the desktop shell, lifecycle manager, virtual networking and recovery controls; OpenWrt provides the actual Linux routing dataplane. The user interacts with one ordinary desktop app and never needs to operate the VM manually. See [the OpenWrt Windows backend decision](OPENWRT-WINDOWS-BACKEND-ADR.md).

## Initial platform

- First target: Windows 10/11 x64.
- Detect CPU virtualization, Hyper-V availability, Windows edition, and adapter capabilities at install/first run.
- Prefer Hyper-V when the Windows edition and host configuration support the required external/internal virtual-switch topology.
- Provide a separately validated QEMU backend for supported editions without Hyper-V. QEMU user-mode networking alone is not a full LAN router.
- Do not silently claim universal compatibility; detect unsupported Windows editions, virtualization features, and adapter topologies before enabling routing.
- Reuse the project's OpenWrt x86_64 image and LuCI management UI when using the VM backend.
- Reuse the main branch's Quickstart dashboard frontend rather than building a separate Windows UI.

## Architecture

1. **Shared dashboard UI** — the exact UI Version 1 frontend from `ui/quickstart/`, hosted in the Windows desktop shell without a visual redesign.
2. **Windows desktop shell** — ordinary Windows window with title bar, minimize/maximize/X; embeds the shared dashboard and exposes platform integration.
3. **Privileged manager** — narrowly scoped operations requiring elevation, exposed through authenticated local IPC.
4. **OpenWrt guest backend** — a versioned OpenWrt x86_64 image managed through Hyper-V or a validated QEMU backend; OpenWrt owns forwarding, NAT, firewall, DHCP/DNS, and IP routing.
5. **Mode/topology manager** — configures WAN/LAN or bypass topology, routes, addresses, DHCP/DNS and firewall according to the selected mode.
6. **State journal and rollback** — records original settings and IDs of resources created by this app before changing anything.
7. **Diagnostics** — exportable logs, adapter state, backend health, and a one-click network recovery tool.

## Safety and networking requirements

- Never silently enable Internet Connection Sharing, bridge adapters, change the default route, or modify DNS.
- Require explicit adapter/mode selection and show a concise preflight summary before network changes.
- Detect same-adapter WAN/LAN selection, subnet overlap, address conflicts, existing DHCP servers, unsupported adapters, and backend conflicts.
- Keep management and LuCI access off the WAN side by default.
- Never delete user-created Hyper-V switches, alter unrelated VMs, or overwrite unrelated firewall rules.
- Stopping and closing must be idempotent and restore only the settings/resources recorded as created or modified by this app.
- If cleanup fails, keep the UI open with a clear error and recovery action rather than exiting and leaving an unknown network state.
- Crash/reboot recovery must be tested; do not claim that a process kill alone can restore network state.
- Windows host web browsing must be tested concurrently with downstream forwarding in both operating modes.
- UI parity with `main` must be checked for every Windows release; no Windows-only redesign or diverging dashboard copy.

## Initial milestones

- [x] Select a managed OpenWrt x86_64 guest as the forwarding engine and define the initial architecture contract in `docs/OPENWRT-WINDOWS-BACKEND-ADR.md`.
- [ ] Connect the existing OpenWrt OS build pipeline to a versioned Windows guest-image manifest and artifact verification.
- [ ] Integrate the exact shared UI Version 1 frontend from `main` into a normal Windows desktop shell.
- [ ] Add automated/manual visual parity checks against the main-branch dashboard.
- [ ] Build Windows installer and desktop shell.
- [x] Read-only Windows adapter inventory: name/description, adapter type, link state, MAC, interface index, MTU, DHCP enabled state, IPv4/IPv6 addresses, gateways, and observed DHCP servers. The local status API exposes this data to the shared dashboard and performs no network mutations.
- [ ] Adapter selection UI and topology validation (full-router WAN/LAN mapping; bypass DHCP takeover confirmation and conflict checks).
- [ ] Define and test backend interface and privileged manager IPC.
- [ ] Implement Full Soft Router mode with explicit WAN/LAN mapping.
- [ ] Implement Bypass Router DHCP takeover mode with conflict detection and safe confirmation.
- [ ] Implement Stop and window-X shutdown with verified cleanup/restore.
- [ ] Add host-browsing concurrency tests, downstream client tests, and diagnostics.
- [ ] CI package build, Windows 10/11 tests, installer/uninstaller and upgrade path.
- [ ] Validate with physical adapters and separate downstream clients before release.

## Release criteria

A release must demonstrate: UI parity with the current main-branch dashboard; normal Windows browsing while forwarding is active; WAN-to-LAN forwarding; DHCP lease assignment in full-router mode and bypass DHCP-takeover mode; no competing DHCP servers; DNS and firewall behavior; LAN-only management access; successful Stop and X-close cleanup; crash recovery; and no loss of normal host connectivity after shutdown.
