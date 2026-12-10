# ASN, IPv6 Readiness, and External Reachability — Implementation Plan

## Scope

This phase extends the existing read-only network-path diagnostics. It does not silently reconfigure the host, router, firewall, DHCP, DNS, NAT, routes, or tunnel services.

## 1. ASN and network-operator attribution

For each responding public IPv4 hop, optionally resolve:
- IP address and PTR hostname (already available);
- origin ASN (for example, AS64500);
- registered network/organization name;
- country/region only when the data source provides it.

### Privacy and lookup behavior
- ASN enrichment is explicitly opt-in and off by default.
- The UI must disclose that responding public hop IP addresses are sent to the configured ASN lookup provider.
- Never submit private, loopback, link-local, multicast, or RFC 6598 shared-space addresses to a public lookup service.
- Cache results locally with a bounded TTL; do not retain raw path histories by default.
- A failed lookup is shown as “ASN unavailable”, never as a guessed ISP.
- Keep the provider behind a small adapter so the provider can be changed or self-hosted.

### Interpretation
An ASN identifies the network announcing an IP prefix, not necessarily the retail ISP or the physical router owner. PTR names and ASN organization strings are clues, not proof of where a packet is physically inspected or routed.

## 2. IPv6 readiness wizard (safe, staged)

The wizard is a sequence of read-only checks followed by a configuration preview:
1. Detect WAN IPv6 connectivity and the delegated prefix (when exposed by the router backend).
2. Detect LAN IPv6 address assignment and Router Advertisement / DHCPv6 mode.
3. Check default IPv6 route and DNS resolver readiness.
4. Identify whether the address is global-unicast and whether it is stable or temporary where the OS exposes that distinction.
5. Produce a proposed configuration diff and explain the impact before any write.

### Apply safeguards
- No automatic configuration on detection alone.
- Require explicit user confirmation after showing the exact diff and affected interfaces.
- Capture a restorable configuration snapshot before applying.
- Use a timed rollback guard; require a successful management-plane health check before committing.
- Do not enable WAN inbound access globally. Add only a narrowly scoped IPv6 firewall rule for a user-selected service and port.
- Preserve existing firewall zones, DHCP/RA modes, VLANs, bridges, Hyper-V switches, and default routes unless the user explicitly selects a change.
- If the router is also serving DHCP on the LAN, detect potential duplicate DHCP/RA services and stop rather than creating conflicts.

## 3. External reachability verification

A local test cannot prove Internet-side inbound reachability. Verification must originate from a separate external vantage point.

The workflow must distinguish:
- IPv4 WAN address equals observed public IPv4: direct public IPv4 is plausible; still test the selected TCP/UDP port externally.
- IPv4 WAN address is RFC1918 or 100.64.0.0/10 and differs from observed public IPv4: upstream NAT/CGNAT is likely.
- IPv6 global address exists: IPv6 is configured locally, but inbound reachability remains unproven until an external IPv6 probe succeeds.
- ICMP blocked or no response: inconclusive, not proof of outage.

External probes must target only a port and protocol the user explicitly selects. Do not perform broad port scans. The UI must show the probe source, timestamp, protocol, destination, and result. If no external probe service is configured, clearly state that verification is unavailable rather than simulating success.

## 4. API and UI response contract

The diagnostic response may add:
- `asn_lookup_requested` (boolean);
- per-hop `asn`, `network_name`, `country_code`, and `lookup_status`;
- `wan_ipv4`, `observed_public_ipv4`, and `cgnat_assessment` with values `likely`, `not_indicated`, or `inconclusive`;
- `ipv6_readiness` with separate address, route, delegated-prefix, firewall, DNS, and external-test states;
- `external_reachability` with `not_configured`, `pending`, `reachable`, `blocked`, or `inconclusive`.

Missing data must remain null/unknown. Never convert “not detected” into “not present”.

## 5. Release gates

- [ ] ASN lookup is opt-in, provider-configurable, timeout-bounded, and excludes non-public address ranges.
- [ ] Windows and OpenWrt return the same documented field semantics.
- [ ] CGNAT assessment compares actual router WAN IPv4 against an independently observed public IPv4.
- [ ] IPv6 readiness separates local address, delegated prefix, route, DNS, firewall, and external reachability.
- [ ] Configuration preview is read-only and shows exact affected interfaces and settings.
- [ ] Apply path snapshots configuration and has a tested automatic rollback.
- [ ] External checks are limited to a user-selected port/protocol and run from outside the LAN.
- [ ] Tests cover missing IPv6, CGNAT, double NAT, filtered ICMP, DNS failure, lookup timeout, and rollback failure.
- [ ] Validate on a real OpenWrt device and Windows 10/11 before marking the feature release-ready.

## 2A. Dual-stack public IPv4 / IPv6 diagnostics

The current read-only diagnostic endpoint is `/cgi-bin/susu-dualstack-diagnostic`.

OpenWrt behavior:
- Reads the logical `wan` interface status through ubus, including WAN IPv4, WAN IPv6 address, and delegated IPv6 prefix when available.
- Reads global-scope IPv6 addresses and the IPv6 default route.
- Queries independent IPv4 and IPv6 address-reflection endpoints separately (IPv4-only and IPv6-only requests with short timeouts).
- Compares WAN IPv4 with the independently observed public IPv4. A matching address means no upstream NAT was indicated by this comparison; a private/shared WAN address differing from the public address is a CGNAT/upstream-NAT clue; missing data remains inconclusive.
- IPv6 external outbound success is reported separately from local global-address and default-route readiness. It is not an inbound reachability test.

Windows behavior:
- Reports active host local IPv4 addresses, global IPv6 addresses, IPv6 default-route presence, and separate IPv4/IPv6 outbound tests.
- Does not claim to know the upstream router WAN IPv4; CGNAT assessment remains inconclusive on the Windows desktop until the router-side WAN interface can be queried.

The UI exposes a separate “检测公网 IPv4 / IPv6” action and labels inbound IPv6 reachability as not tested. No network settings are changed.

## Current implementation status

### Implemented in this phase
- Opt-in ASN/network-origin lookup for responding public IPv4 route hops, using BGPView.
- ASN lookup is disabled by default and is triggered only when the user checks the explicit UI consent box.
- The UI discloses that public responding hop IP addresses are sent to BGPView.
- The lookup endpoint rejects private, loopback, link-local, RFC 6598 shared-space, documentation, benchmark, multicast, and reserved IPv4 ranges before making an external request.
- Windows desktop exposes the lookup through its local loopback HTTP service.
- OpenWrt exposes a local CGI endpoint; it requires `curl` or `wget` and `jsonfilter` for a successful lookup.
- Missing provider data, network failure, or unavailable utilities are reported as unavailable/no data rather than guessed.

### Not yet implemented or verified
- WAN/public IPv4 comparison and evidence-based CGNAT assessment.
- IPv6 readiness wizard automation and safe configuration preview/apply/rollback.
- External inbound reachability probes.
- Real-device OpenWrt validation and Windows 10/11 compile/runtime validation.
- Provider rate-limit behavior and cache implementation; current lookups are per responding public hop and are not cached.

ASN organization data identifies the network origin for an announced prefix. It does not necessarily identify the retail ISP, physical path owner, or the exact device handling traffic.
