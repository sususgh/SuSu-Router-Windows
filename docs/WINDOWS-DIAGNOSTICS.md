# Windows diagnostics and topology validation

## Local diagnostic logs

The desktop process writes structured JSON Lines records to:

`%LOCALAPPDATA%\SuSuRouter\logs\susu-router.jsonl`

The logger records application startup/exit, dashboard startup failures, local HTTP listener failures, request handling failures, and unhandled application/task exceptions. Log files rotate at 5 MiB with up to five archives retained.

Common credential assignments (token, password, secret, API key) and URL query strings are redacted. This is best-effort redaction, not a guarantee that every sensitive value is removed. Inspect logs before sharing them. Stack traces may contain local usernames or filesystem paths.

Logging is best-effort and must never crash the application.

## Local endpoints

All endpoints are served by the loopback-only desktop HTTP host at `127.0.0.1:17890`.

### GET /cgi-bin/susu-diagnostics

Returns schema version, UTC sample time, application version, uptime, and local log-file presence/path. It does not expose log contents.

### GET /cgi-bin/susu-topology-validate?wan_id={adapter-id}&lan_id={adapter-id}

Performs read-only validation of selected Windows network adapters:
- Both adapter IDs must exist.
- WAN and LAN must be different adapters.
- WAN must be link-up; LAN link-down is a warning.
- WAN default gateway visibility is checked.
- Assigned IPv4 networks are checked for overlap.
- Existing DHCP server addresses recorded on the LAN adapter are reported as observations, not proof of an active competing DHCP server.

The endpoint never changes network configuration. It is an initial validation primitive, not a replacement for an active DHCP conflict probe or a full topology safety check.

## Security boundary

The current local HTTP host is loopback-only and has no authentication layer. Do not expose port 17890 to LAN/WAN interfaces or forward it through a firewall. Before adding privileged network changes, replace mutating operations with authenticated local IPC to a least-privilege service, use explicit user consent, maintain a durable rollback journal, and verify recovery after process termination.
