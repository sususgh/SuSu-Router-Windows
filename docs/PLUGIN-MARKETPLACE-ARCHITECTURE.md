# Dual Plugin Marketplace Architecture

Status: foundation specification; implementation is not yet complete.

## Product requirement

SuSu Router for Windows MUST expose two distinct marketplace destinations:

1. **Official Plugin Market** — plugins published and maintained by the SuSu Router project.
2. **Community Plugin Market** — plugins published by independent maintainers and community contributors.

They share a client and package lifecycle engine, but they MUST NOT share publisher identity, trust policy, signing keys, moderation status, or visual source labels. The original iStoreOS/LuCI software center remains available and is not silently replaced by these two SuSu destinations.

## Repository layout

- `marketplace/config/marketplaces.json`: two independently configured catalog sources and trust-key references.
- `marketplace/schemas/plugin-manifest.schema.json`: versioned manifest contract.
- `marketplace/catalogs/official/index.json`: official catalog bootstrap (initially empty).
- `marketplace/catalogs/community/index.json`: community catalog bootstrap (initially empty).

Catalogs are data, not executable code. A catalog entry never grants permission to execute its payload. The bootstrap catalogs are explicitly marked `uninitialized`; both market destinations may be visible in the UI, but installation is disabled until trusted public keys, a working signature verifier, and the authenticated OpenWrt package bridge are implemented and tested. No signing keys are provisioned in this repository.

## Trust and signature model

- Use Ed25519 signatures for catalog index documents and plugin artifact digests.
- The verifier MUST use pinned public keys distributed with a trusted application release or a separately authenticated key-rotation mechanism.
- Private signing keys MUST never be stored in this repository, the Windows client, or a plugin package.
- Every release must record a key ID, signature, SHA-256 digest, publisher identity, and immutable version.
- HTTPS is required for remote transport, but HTTPS alone is not a substitute for signature verification.
- Unknown keys, invalid signatures, digest mismatches, revoked keys, expired metadata, or unsigned packages are hard failures. No silent fallback to an unverified source.
- Community submissions must be clearly labelled as pending review, reviewed, or rejected. Review status is metadata, not a substitute for cryptographic verification.
- Key rotation and emergency revocation must be supported before public plugin installation is enabled.

## Manifest and compatibility

Each plugin manifest declares:
- stable plugin ID, display name, semantic version, channel, publisher, description, and license;
- minimum/maximum supported OpenWrt versions;
- supported target architectures;
- dependencies and conflicts;
- requested capabilities/permissions with human-readable reasons;
- artifact URL, SHA-256 digest, signature, and signing key ID;
- release notes and project/source URL.

The client MUST compare the manifest against the actual guest OpenWrt release, target architecture, installed packages, and dependency graph before enabling installation. Unknown compatibility is not compatible.

## Permission and installation policy

- Display requested capabilities before installation and require explicit user confirmation.
- Network configuration, firewall, DHCP/DNS, WAN/LAN, kernel modules, startup services, and access to host resources are privileged capabilities.
- Community plugins receive no implicit trust escalation.
- Install into the OpenWrt guest using its package manager and package lifecycle, not by running plugin scripts as arbitrary Windows host commands.
- Validate and stage artifacts before changing the live system.
- Record transaction logs and package state; provide rollback where the package manager and package metadata make it safe.
- Never promise rollback for irreversible migrations or external side effects. Warn and require confirmation where rollback cannot be guaranteed.
- Do not kill the OpenWrt guest or interrupt active routing merely because the desktop window is closed.

## API boundary

The desktop UI talks to a local marketplace service. That service talks to the authenticated OpenWrt guest package API through the host runtime bridge. The UI MUST NOT execute package-manager commands directly.

Suggested operations:
- `GET /api/marketplaces`
- `GET /api/marketplaces/{channel}/catalog`
- `GET /api/plugins/{pluginId}`
- `POST /api/plugins/{pluginId}/install`
- `POST /api/plugins/{pluginId}/update`
- `POST /api/plugins/{pluginId}/uninstall`
- `GET /api/plugin-transactions/{transactionId}`

All mutating operations require authenticated local IPC/API access, CSRF protection where applicable, explicit user intent, structured audit logging, and server-side validation. These are proposed contracts, not implemented endpoints.

## UI requirements

- Two separate navigation entries/cards: Official Plugin Market and Community Plugin Market.
- Every listing displays its source, publisher, version, compatibility, license, permissions, signature status, review status, and update date.
- Filters/search may be shared, but source identity must remain visible in detail pages, install confirmations, installed-plugin lists, and logs.
- The original iStoreOS UI and software-center features must remain intact.

## Delivery stages

1. **Foundation (this change):** repository layout, manifest schema, separate catalog bootstrap files, and this security/architecture specification.
2. Catalog service: fetch, parse, validate, verify signatures, cache safely, and support key revocation.
3. Guest package bridge: inspect OpenWrt target/version/packages; plan and execute package transactions.
4. UI integration: two separate market pages in the approved iStoreOS/LuCI UI.
5. Tests: schema validation, signature tampering, digest mismatch, expired/revoked key, incompatible architecture, dependency conflict, permission confirmation, install/update/uninstall, interrupted transaction, and guest-running/window-hidden behavior.

## Release gates

The marketplace MUST NOT advertise installation as available until signature verification, trusted key provisioning, authenticated guest package operations, compatibility checks, and transaction logging are implemented and tested. Empty catalogs are intentional; no fake or sample installable plugins are shipped.
