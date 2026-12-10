# Network Path and CGNAT Diagnostics

The shared Quickstart dashboard includes an on-demand path diagnostic panel. The Windows desktop adapter exposes it at:

`GET /cgi-bin/susu-path-diagnostic?target=1.1.1.1&max_hops=12`

## What it reports

- Sequential IPv4 ICMP TTL probes, one hop at a time.
- Responding hop address, reverse-DNS name when available, ICMP status, and round-trip time.
- Classification of RFC1918 private addresses, link-local addresses, the RFC 6598 shared range `100.64.0.0/10`, and public/other addresses.
- Default IPv4 gateways discovered on active Windows interfaces.
- Global-unicast IPv6 addresses currently assigned to active interfaces.
- Whether the destination replied to the final probe.

## Interpreting the result correctly

Hop count is a path-complexity hint only. The dashboard labels 1–4 responding hops as short, the 5th hop as an observation threshold, 6–7 as high complexity, and 8 or more as very high complexity. These thresholds are warnings about path complexity and do **not** prove that port forwarding will fail. A 5th, 6th, or 7th hop alone is not a reason to disable port forwarding. Routers may suppress TTL-expired ICMP responses, so a timeout is an unknown hop, not proof of packet loss or a broken route.

A hop in `100.64.0.0/10` is a useful CGNAT clue. RFC1918 addresses can represent the user's own home router, an upstream private network, or an ISP internal segment; they are not enough on their own to identify carrier NAT.

A reliable IPv4 CGNAT diagnosis must compare the router's actual WAN IPv4 address with the public IPv4 observed from the Internet, and then perform an inbound reachability test. If the WAN address is private or in `100.64.0.0/10` and differs from the public egress address, upstream NAT is likely. The current Windows host-only preview cannot reliably read the upstream router's WAN address, so it deliberately does not claim a definitive CGNAT verdict. The OpenWrt CGI backend runs the firmware's local traceroute command and returns responding hop addresses; if traceroute is absent from the image, the endpoint reports that capability as unavailable.

## IPv6 fallback

When IPv4 is behind CGNAT, SuSu Router OS should check for a global-unicast IPv6 prefix/address and offer IPv6 as an alternative path. IPv6 is not automatically reachable from the Internet: the ISP must provide usable IPv6 connectivity, the router must advertise/configure it correctly, firewall rules must permit the intended inbound service, DNS AAAA records must point to the correct address, and reachability must be tested from an external IPv6 network.

## Privacy and limitations

The current diagnostic uses ICMP probes and local interface/gateway information. It does not upload packet contents, inspect unrelated application traffic, scan arbitrary LAN devices, or change routes, DNS, firewall, NAT, DHCP, or adapter settings. Reverse DNS lookups are attempted for responding hops and may fail or be slow. The Windows desktop adapter implements IPv4 ICMP TTL tracing; the OpenWrt adapter uses the firmware traceroute command. Both report global-unicast IPv6 addresses as an address-readiness check, not an IPv6 traceroute or inbound firewall test.

## Next release gates

- Read the router's real WAN IPv4 and IPv6 delegated prefix through the authenticated router backend.
- Compare WAN IPv4 with an independently observed public IPv4 address.
- Add explicit UDP/TCP inbound reachability checks from an external vantage point (not from the same LAN).
- Implement IPv6 route tracing and externally verified inbound reachability.
- Add OpenWrt/Linux backend parity for the same diagnostic response schema.
