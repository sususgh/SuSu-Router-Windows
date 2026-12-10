# Windows Host Continuity — Release Test Plan

This is a release gate for SuSu Router OS for Windows. The desktop host must remain a normal usable Windows PC while the router backend is active.

## Non-negotiable behavior

- The Windows desktop, Explorer, taskbar, and ordinary applications remain usable.
- Browser, QQ, WeChat, Steam, and online games must not be required to close.
- The router backend runs independently of the dashboard process.
- Minimize hides the window without stopping routing.
- Stop disables only app-owned forwarding resources.
- Clicking X requests an orderly stop, waits for cleanup, restores only journaled app-owned changes, and then exits.
- If cleanup fails, the app must remain open and show a recovery action; it must not silently exit leaving unknown network state.
- Host default route, DNS, IPv4/IPv6 connectivity, and existing adapter configuration must be preserved unless a specific, user-approved topology requires a documented change.

## Test matrix

| ID | Scenario | Expected result |
|---|---|---|
| HOST-01 | Open dashboard while browser and chat apps are running | All apps remain responsive |
| HOST-02 | Start router backend with supported WAN/LAN topology | Windows host retains management connectivity |
| HOST-03 | Browse HTTPS websites during downstream client traffic | Host browsing works without forced proxying |
| HOST-04 | QQ and WeChat remain connected during forwarding | No app-specific disconnect caused by router startup |
| HOST-05 | Steam downloads while forwarding is active | Downloads continue; resource use is bounded |
| HOST-06 | Online game runs while forwarding is active | No route black-hole; latency/loss are measured and reported, not promised |
| HOST-07 | Minimize dashboard | Router continues running |
| HOST-08 | Click Stop | Forwarding stops; original host connectivity is restored |
| HOST-09 | Click window X while routing is active | Graceful stop, cleanup, restore, then process exit |
| HOST-10 | Force-close dashboard or simulate backend crash | Recovery service/journal restores app-owned changes; unrelated settings remain untouched |
| HOST-11 | Reboot during an active session | Startup recovery checks and safely reconciles app-owned resources |
| HOST-12 | IPv4-only, IPv6-only, and dual-stack uplinks | Correctly report actual connectivity; no fabricated IPv6 support |
| HOST-13 | WAN/LAN same adapter or overlapping subnet | Preflight blocks unsafe activation |
| HOST-14 | Competing DHCP server detected in bypass takeover mode | DHCP server activation is blocked with clear instructions |

## Measurements to record

For each supported topology, capture before/during/after:
- Default IPv4 and IPv6 routes and DNS configuration.
- Adapter addresses, DHCP state, and link state.
- Host HTTPS connectivity and packet loss.
- Downstream client DHCP lease, gateway, DNS, and reachability.
- CPU, memory, throughput, latency, and packet loss.
- Cleanup journal entries and confirmation that unrelated network settings were not changed.

## Test execution policy

- Separate automated unit/integration tests from physical Windows hardware tests.
- Run the full matrix on a clean Windows 10 and Windows 11 x64 test machine.
- Use at least two network adapters for the first full-router topology test.
- Use a separate downstream client for forwarding tests.
- Test bypass DHCP takeover only on an isolated test LAN where the existing router DHCP server has been manually disabled.
- Never run disruptive DHCP, bridge, route, or adapter mutation tests on a user's everyday PC or production LAN.
- A successful installer build is not a successful router test. Do not mark this release gate complete until evidence is attached to the release.

## Current status

This document defines acceptance criteria only. The current Windows desktop is a preview shell with read-only adapter inventory; packet forwarding, NAT, DHCP server, DNS forwarding, privileged network manager, rollback journal, and crash recovery are not yet implemented.
