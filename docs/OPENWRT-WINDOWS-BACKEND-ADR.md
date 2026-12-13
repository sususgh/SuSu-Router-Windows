# OpenWrt Windows Backend — Architecture Decision

Status: Accepted for implementation planning  
Target: Windows 10/11 x64  
Decision scope: the forwarding plane used by the Windows desktop product

## Decision

SuSu Router for Windows will use a real OpenWrt x86_64 guest as its primary routing engine. The Windows WPF application remains the management shell and dashboard host; it is not itself the packet-forwarding engine.

This is an OpenWrt-based soft router hosted by Windows, not a native Windows UI that merely imitates LuCI. The guest must boot an actual OpenWrt image and run OpenWrt networking services.

The existing `sususgh/SuSu-Router-OS` `windows-soft-router` branch already contains an OpenWrt x86_64 build pipeline, a pinned baseline, local packages, and a QEMU boot smoke test. Reuse that maintained source/build contract rather than inventing a second router implementation or copying an unverified firmware binary into this repository.

## Responsibilities

### Windows host manager

- Detect Windows edition, CPU virtualization support, available memory/storage, and network adapters.
- Install/check the selected virtualization runtime and virtual network prerequisites.
- Create and own only the virtual switches/adapters/resources required by SuSu Router.
- Start, stop, monitor, and recover the OpenWrt guest.
- Expose a narrow authenticated local IPC/API to the desktop shell.
- Persist configuration and a rollback journal before changing host networking.
- Keep host connectivity intact unless the user explicitly selects a host-routing mode and confirms the exact route changes.
- Never silently change unrelated routes, DNS, firewall rules, ICS, bridges, or user-created virtual switches.

### OpenWrt guest

- Own the routing dataplane: Linux kernel forwarding, nftables/firewall, NAT, DHCP/DNS, IPv4/IPv6, and interface configuration.
- Expose LuCI and the SuSu Router dashboard only on the management/LAN side by default.
- Report interface counters, leases, active connections, service health, and logs to the host manager.
- Persist router configuration inside a dedicated virtual disk or managed guest storage.
- Support clean shutdown and recovery after an unexpected host or guest restart.

### Windows dashboard

- Remain the control plane, not a fake substitute for routing services.
- Show actual guest/service state and distinguish unavailable, stopped, degraded, and running states.
- Disable or mark controls unavailable when the guest does not expose the corresponding capability.
- Do not display simulated traffic or claim DHCP/NAT/DNS is active without guest-side health checks.

## Network topologies

### Full router (recommended first release)

- One explicit WAN uplink and one explicit LAN/downstream interface or virtual switch.
- Downstream clients use the OpenWrt guest as their gateway.
- The guest performs forwarding, NAT, firewalling, DHCP and DNS.
- Prefer two distinct physical adapters for a transparent and predictable first deployment.
- If the user has only one physical adapter, offer only a topology that has been implemented and tested for that Windows edition and adapter. Do not silently substitute QEMU user-mode NAT and call it a full LAN router.

### Bypass / existing-router integration

- Connect the guest LAN to a selected existing LAN segment.
- DHCP takeover is a separately confirmed action and is blocked when another DHCP server is detected, unless the user has explicitly resolved the conflict.
- Do not alter the upstream router remotely.
- Gateway forwarding, DNS forwarding, DHCP service, and application proxying must be described as separate functions.

### Host traffic through the router

- Optional and off by default.
- Apply only explicit, journaled route changes after showing the exact before/after route plan.
- Use a health-check rollback timer so host connectivity is restored if the guest or upstream path fails.
- Never redirect all host traffic merely because a virtual adapter exists.

## Virtualization backend policy

1. Prefer Hyper-V when the Windows edition and host configuration support the required external and internal virtual-switch topology.
2. Provide a separately validated QEMU backend for supported Windows editions where Hyper-V is unavailable. QEMU user-mode networking alone is not an acceptable replacement for a real WAN/LAN router topology.
3. Keep the guest image and host runtime behind a versioned backend contract so the dashboard does not depend on Hyper-V or QEMU implementation details.
4. Detect unsupported configurations before installation/start and explain the missing capability. Do not claim universal support across all Windows 10/11 editions.

## Security and recovery

- The privileged host manager must expose a small allow-listed command surface; no arbitrary shell command endpoint.
- Authenticate local IPC and restrict it to the interactive user plus the service identity.
- Validate all adapter IDs, interface mappings, addresses, prefixes, and routes before applying them.
- Record original state and app-owned resource IDs before every host network mutation.
- Apply network changes transactionally and verify the resulting topology.
- On failed health checks, service crash, stop, uninstall, or failed guest boot, roll back only app-owned changes.
- Keep management access off WAN by default; do not expose LuCI or the host IPC listener to public interfaces.
- Never bundle or redistribute third-party drivers or firmware without checking their licenses, signatures, and redistribution terms.

## Implementation milestones

- [ ] Define a versioned guest image manifest (OpenWrt release, target, image filename, SHA-256, package set, management API version).
- [ ] Connect the Windows build/release process to the existing OpenWrt x86_64 build pipeline and verify artifact provenance.
- [x] Implement read-only host capability detection for Windows version, CPU virtualization, Hyper-V feature state, and common QEMU locations; expose it in the dashboard without changing host networking.
- [ ] Add adapter topology eligibility checks and explicit Hyper-V/QEMU prerequisite validation before any virtual switch creation.
- [ ] Implement a backend interface and a read-only guest lifecycle/health adapter.
- [ ] Implement managed guest storage and safe start/stop/restart.
- [ ] Implement WAN/LAN mapping and virtual switch creation with preview, privilege boundary, journal, and rollback.
- [ ] Verify actual WAN-to-LAN forwarding, DHCP lease assignment, DNS resolution, NAT/firewall behavior, IPv4/IPv6, and host connectivity concurrently.
- [ ] Integrate actual guest telemetry (not host-wide interface totals presented as router-only traffic).
- [ ] Add crash recovery, reboot recovery, upgrade/rollback, uninstall cleanup, and Windows 10/11 matrix tests.
- [ ] Publish only after physical adapter and downstream-client acceptance tests pass.

## Acceptance rule

A booted VM is not yet a working soft router. The product is not considered functional until a separate downstream device obtains a lease, resolves DNS, reaches the internet through the OpenWrt guest, is subject to the guest firewall/NAT rules, and the Windows host retains normal connectivity. All of these tests must be repeated after stop/start and host reboot.
