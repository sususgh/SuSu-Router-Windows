# OpenWrt Runtime Host Architecture (Windows)

## Status

Architecture decision record for the Windows host integration. This is the implementation baseline for the next development phase; it is not a claim that VM provisioning, routing, or adapter configuration is already implemented.

## Decision

SuSu Router for Windows is a **Windows desktop host/controller for an OpenWrt x86_64 guest**. OpenWrt remains the routing operating system and owns the network dataplane. The Windows application must not reimplement DHCP, DNS forwarding, NAT, firewall policy, UCI, netifd, or ubus as parallel Windows services.

The guest uses the existing SuSu Router OS image and the exact shared Quickstart/iStoreOS-style UI assets. The Windows application provides lifecycle management, setup guidance, health monitoring, diagnostics, and a secure local control channel.

## Layered architecture

```
Windows 10 / Windows 11
  SuSu Router Desktop (WPF)
    - setup and runtime capability checks
    - VM lifecycle controller
    - WAN/LAN topology wizard and safety gates
    - health, logs, recovery and update UI
    - embedded WebView2 dashboard
          |
    authenticated local IPC (least privilege)
          |
    OpenWrt VM runtime provider
      - Hyper-V where available
      - QEMU provider as a separately validated alternative
          |
    OpenWrt x86_64 guest
      - original SuSu Router OS Quickstart UI
      - ubus / rpcd / UCI / netifd / procd
      - dnsmasq / DHCP / DNS
      - nftables / firewall / NAT / IPv4 / IPv6
      - WebGuard / NetGuard / plugins
          |
    explicit virtual NIC mapping
      - management network
      - WAN uplink
      - isolated LAN/downstream network
```

## Non-negotiable boundaries

1. **OpenWrt owns routing.** Windows host networking APIs are used only to discover and safely attach host adapters to the VM runtime. They are not a second router implementation.
2. **Reuse the original UI.** Package the exact approved `ui/quickstart/` assets from the OpenWrt project. Do not redesign the dashboard or replace it with a Windows-only dark console. Keep the existing download/upload live graphs and navigation.
3. **Use native OpenWrt administration.** Dashboard requests must reach the guest's authenticated rpcd/ubus API through a narrow adapter. Do not emulate ubus with hard-coded success responses.
4. **No silent network takeover.** No adapter is bridged, rebound, renamed, disabled, or assigned to WAN/LAN without explicit user selection and confirmation.
5. **Fail closed.** If the VM runtime, image, virtual NIC mapping, guest API, or health checks are unavailable, show a clear unavailable/error state. Never report routing, DHCP, DNS, NAT, or IPv6 as enabled merely because the desktop process is running.
6. **Host connectivity is protected.** Management access must remain available independently of WAN/LAN forwarding. The host must not lose its management path during initial setup or rollback.
7. **No bundled universal router password.** First-boot credentials are initialized by the user or obtained through the guest's supported secure setup flow. Never hard-code a shared password in the installer or source.

## Runtime provider strategy

The application must detect available virtualization capabilities before offering setup:

- Hyper-V provider: use only when the Windows edition, optional feature, services, permissions, and required virtual-switch capabilities are verified.
- QEMU provider: a separate provider with its own image boot, virtual NIC, process supervision, and cleanup tests. Do not claim it is a drop-in equivalent until those tests pass.
- If no supported provider is available, show the exact missing prerequisite and keep the dashboard in diagnostic-only mode.

Do not silently enable Windows features, install drivers, create external switches, or change adapter bindings. Any prerequisite installation or host network mutation must be a separately confirmed, logged operation with a recovery path.

## Network topology and safety model

The initial design separates three logical paths:

- **Management:** desktop-to-guest control and dashboard access. This path must not depend on WAN availability.
- **WAN:** one explicitly selected upstream adapter or virtual switch, attached only after topology validation.
- **LAN:** an isolated virtual switch/network connected to a dedicated downstream adapter or explicitly supported virtual client network.

Before activation, validate that WAN and LAN are distinct, link state and addressing are understood, there is no unintended subnet overlap, and the proposed attachment will not strand the Windows host. Detect existing DHCP servers before enabling guest DHCP on a physical downstream segment. Never bridge the user's ordinary home LAN as a default.

The first implementation milestone is management-only boot with virtual NICs disconnected or attached to an isolated test network. WAN/LAN attachment is a later opt-in milestone after rollback and host-continuity tests pass.

## Guest API bridge

The desktop should expose a narrow, typed local API adapter that forwards supported operations to the OpenWrt guest:

- guest readiness and version;
- interface and service status;
- authenticated login/session handling;
- supported UCI configuration operations;
- staged apply and timed rollback confirmation;
- guest logs and diagnostics.

The adapter must validate request method, path, payload size, field ranges, authentication state, and guest identity. Secrets must not be written to logs. The desktop must distinguish transport failure, authentication failure, unsupported operation, and guest-side error. A local HTTP endpoint returning HTTP 501 is not an implemented ubus bridge.

## Delivery phases

### Phase 0 — Architecture and compatibility gate

- Freeze this architecture and UI reuse requirement.
- Identify the supported OpenWrt x86_64 image format, boot mode, guest API endpoint, and minimum guest version.
- Define runtime-provider capability contracts and Windows edition prerequisites.
- Keep all host networking read-only.

### Phase 1 — Isolated OpenWrt guest boot

- Add runtime-provider interfaces and capability detection.
- Start/stop/restart an OpenWrt guest on an isolated management-only network.
- Capture VM process/service state and guest serial/console logs.
- Verify guest readiness before opening the dashboard.
- Load the original Quickstart UI from the guest or a version-matched asset bundle; never silently fall back to a different UI.

### Phase 2 — Authenticated management bridge

- Implement guest identity verification and authenticated rpcd/ubus session forwarding.
- Connect login, DHCP/DNS panels, network modules, WebGuard and telemetry to real guest responses.
- Show explicit unsupported/error states for operations not supported by the guest version.

### Phase 3 — Safe WAN/LAN activation

- Add explicit adapter selection, topology preview, DHCP conflict detection and confirmation.
- Implement journaled network changes and deterministic rollback.
- Test Windows host connectivity before, during, and after activation, stop, crash, and reboot.

### Phase 4 — Packaging and release qualification

- Bundle or provision only legally redistributable, checksum-verified OpenWrt images.
- Verify image signature/checksum and version compatibility.
- Test clean install, upgrade, uninstall, interrupted setup, recovery and Windows 10/11.
- Publish a functional-router label only after independent downstream-client routing tests pass.

## Release-blocking acceptance tests

- [ ] Windows 10 and Windows 11 runtime capability detection reports supported/unsupported states correctly.
- [ ] OpenWrt guest boots from a pinned, checksum-verified image.
- [ ] Guest identity and readiness are verified before dashboard use.
- [ ] The original Quickstart UI v1 is loaded with its full script/style/module set.
- [ ] Login uses the guest's real authentication flow; no hard-coded local success.
- [ ] DHCP, DNS, NAT, firewall, IPv4 and IPv6 status comes from OpenWrt services.
- [ ] Management remains reachable when WAN is disconnected.
- [ ] No host adapter changes occur without explicit confirmation.
- [ ] WAN and LAN cannot be assigned to the same adapter accidentally.
- [ ] DHCP conflict detection prevents accidental competing DHCP servers.
- [ ] Stop, crash, forced termination and reboot leave Windows host networking recoverable.
- [ ] A separate downstream client obtains a lease and reaches the WAN through OpenWrt.
- [ ] IPv6 is tested separately; IPv4 success is not treated as IPv6 success.
- [ ] Logs redact credentials, tokens, private keys and session cookies.

## Current known gaps

The current Windows desktop shell still reports `forwarding_backend = not_implemented`, `routing_enabled = false`, `dhcp_server_enabled = false`, and `dns_forwarding_enabled = false`; its `/ubus` endpoint returns HTTP 501. This is diagnostic scaffolding, not an OpenWrt runtime. These responses must remain honest until the guest runtime and API bridge are implemented.
