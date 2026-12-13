# IP2Location dual-engine lookup

## Architecture

SuSu Router Windows uses IP2Location LITE local BIN databases first and an explicitly consented IP2Location.io request only as a fallback or stale-data refresh.

- **DB11**: city/region/country, coordinates, ISP and the fields included by the DB11 package. IPv4 and IPv6 use separate BIN files.
- **ASN LITE**: ASN and AS/network-name enrichment. When present, its ASN values take precedence over DB11's ASN fields. IPv4 and IPv6 use separate BIN files.
- **Online fallback**: IP2Location.io keyless endpoint. The app sends only the individual globally routable IP being looked up. It never submits RFC1918, RFC6598, loopback, link-local, multicast, documentation, benchmark or other excluded special-purpose addresses.
- **Cache**: bounded in-memory cache, 4,096 entries maximum, 24-hour TTL.
- **Timeout**: 5 seconds for online lookup. An online failure never discards a usable offline result.

## Local database installation

Create this directory:

`%LOCALAPPDATA%\\SuSuRouter\\geoip\\`

Place the licensed/downloaded files there using these exact names. The updater uses the official download package codes shown below:

- `IP2LOCATION-LITE-DB11.BIN` (IPv4)
- `IP2LOCATION-LITE-DB11.IPV6.BIN` (IPv6)
- `IP2LOCATION-LITE-ASN.BIN` (IPv4)
- `IP2LOCATION-LITE-ASN.IPV6.BIN` (IPv6)

| Target file | Official download code |
|---|---|
| DB11 IPv4 | `DB11LITEBIN` |
| DB11 IPv6 | `DB11LITEBINIPV6` |
| ASN IPv4 | `DBASNLITEBIN` |
| ASN IPv6 | `DBASNLITEBINIPV6` |

The application downloads the ZIP archives over HTTPS from the official IP2Location download endpoint, follows only the documented IP2Location / Cloudflare R2 HTTPS redirect hosts, limits each archive to 512 MiB (to accommodate the larger ASN IPv6 package), extracts the expected BIN entry into a staging directory, validates each database with the IP2Location .NET reader, and only then replaces the active files. A failed download or validation leaves the previous databases in place. The update routine does not extract arbitrary ZIP paths.

The download token is encrypted using Windows DPAPI with `DataProtectionScope.CurrentUser` and stored under `%LOCALAPPDATA%\\SuSuRouter\\ip2location-token.dpapi`. It is never committed, displayed after saving, or written to application logs. After a token is saved, the app checks for missing or older-than-20-day databases at startup and every 24 hours while the desktop app is running. If the app is closed, the next startup performs the overdue check. Users can also trigger a manual update from the dashboard.

The database files are not committed or bundled in the repository. Users obtain them from IP2Location under the applicable LITE terms. DB11 and ASN LITE are separate data packages; do not rename a different database package to these names.

The application checks the matching address-family files at query time and reopens a database after its file timestamp changes. A database older than 45 days is considered stale for refresh purposes, but it remains usable offline. Missing IPv6 files do not affect IPv4 lookups, and vice versa. Cache entries are invalidated when either matching BIN file changes.

## Privacy and consent

The path-diagnostics checkbox is the explicit consent gate. With the box unchecked, the lookup endpoint uses only local databases and returns `offline_database_missing` if no local record exists. With the box checked, the local result is still preferred; IP2Location.io is contacted only if local data is absent or older than 45 days.

The online request is made over HTTPS. No API key is required for the baseline free tier. If a future API-key option is added, it must be protected with Windows DPAPI and excluded from logs.

## Response fields

The existing `asn`, `network_name`, `country_code`, and `lookup_status` fields are retained for UI compatibility. Additional fields include country name, region, city, ISP, coordinates, provider, source, and database timestamp. Missing values remain null; the service never guesses an ISP or location.

## License and attribution

The current IP2Location LITE terms identify DB11 and ASN LITE as CC BY-SA 4.0 packages. Keep the prescribed attribution visible in the application:

- SuSu Router uses the IP2Location LITE database for [IP geolocation](https://www.ip2location.com).
- SuSu Router uses the IP2Location ASN LITE database for [autonomous system lookup](https://www.ip2location.com).

The application also displays the notice that its included IP2Location LITE databases may be outdated and links users to the official update page. Review the current [IP2Location LITE license](https://www.ip2location.com/lite-terms) before bundling or redistributing any BIN files. Do not place account download tokens, direct download URLs, or database files in the source repository.

## Validation still required

- Windows 10 and Windows 11 build against the pinned .NET package.
- Confirm all four DB11 / ASN LITE IPv4 and IPv6 files are recognized by the .NET reader.
- Verify known IPv4 and IPv6 public addresses against IP2Location's demo / reference data.
- Verify private, shared, documentation, multicast, loopback and reserved addresses are rejected before any external request.
- Verify no network request occurs with the checkbox unchecked.
- Verify stale-database refresh, online timeout, cache expiry and database replacement.
