# Security policy

## Status

No version is supported: the software is provided as is, with no warranty,
service level or promised response time. A private report is read on a
best-effort basis; a fix, if any, lands on `main` and may be released when the
owner decides.

## Report a vulnerability privately

Do not open a public issue, a public pull request or a discussion for a
vulnerability. Send a private report to
<younes.benmoussa@bit-crafts.com> with:

- the version and the Debian release;
- the smallest reproduction, and whether it needs a malicious profile, a local
  account, a network position or a display session;
- the impact you observed and the impact you suspect;
- the fix you would accept, if you have one.

There is no guaranteed acknowledgement, timeline or fix. If a fix is made it
lands on `main` through the gate, and a release follows only when the owner
orders it.

## Scope

In scope: the application, its Debian packaging, its profile parser and
validator, the process boundary, the profile/state store and the diagnostics.
Out of scope: NetworkManager, the WireGuard kernel module, GNOME, Avalonia and
Core, which have their own security policies.

## Security model

- The GUI runs as the operator. It never invokes `sudo` or an arbitrary root
  command, and never reads or writes `/etc/wireguard`. The one privileged path is
  `--fix-sysctl`, which launches the fixed helper through `pkexec`/polkit.
- A private key is never displayed, logged or passed as a command-line argument.
- `nmcli`, `wg`, `resolvectl` and the fixed helper receive an argument vector; no
  shell is involved and a bare tool name never resolves through `PATH`. Desktop
  notifications go through the session bus (`org.freedesktop.Notifications`).
- A profile is read with a bounded, no-follow read and validated before it is
  handed to NetworkManager. Hook keys are stripped from the copy handed to
  NetworkManager and never executed; the stored profile keeps them.
- The profile and state directories are owner-only; the state directory refuses
  group- or world-write access.
- The session D-Bus service runs as the operator on the user session bus; any
  process of the same account can call its methods. It is not a privilege
  boundary and never runs on the system bus.
- The display name is also the NetworkManager connection id. It is at most 64
  characters, may not contain control characters or start with `-`, and may not
  collide with another tunnel or another NetworkManager connection; the id is
  passed to `nmcli` as one argument. Renaming a foreign connection is refused.
- The policy page writes through the same validated service as the CLI: the DNS
  mode is one of the three known values, and a routing domain is validated
  before it reaches `nmcli`. `Split` sends each listed domain to the VPN as a
  routing domain (`~domain`).
- There is no tray icon and no GNOME extension. Closing the window quits, asking
  before disconnecting a connected profile. A session end (the GNOME session
  manager's `QueryEndSession`/`EndSession` signals, or `SIGTERM`/`SIGINT`) takes
  the same shutdown path without the dialog.
- DNS containment is reported, never promised.

## Threat model

This section names what the design protects, from whom, and where it stops. A
control not named here is not claimed.

### Assets

- The profile private key: in the stored `.conf` (owner-only), and in the
  NetworkManager connection (root-owned, because the engine needs it).
- The tunnel traffic and its metadata: peer endpoints, handshake timing.
- The operator's machine and session, which the tunnel is meant to protect.
- The application state (aliases, DNS mode, search domains). Not secret, but its
  integrity decides which resolver and which name are used.

### Adversaries in scope

- **A malformed or malicious profile** the operator imports. It is read with a
  bound, parsed, validated, and its hook keys are stripped before NetworkManager
  ever sees it; a stored profile keeps them but they are never executed.
- **A hostile network** between the operator and the peer. This is WireGuard's
  job; the application only decides what enters the tunnel.
- **Another local account** on the machine. It cannot read the store (`0700`
  directory, `0600` files, no-follow reads) and cannot call the session D-Bus
  service, which lives on the operator's own session bus.
- **A local process running as the operator after the application is
  compromised.** It inherits the account's rights: it can read the stored key and
  call the service. The design does not pretend otherwise; see the residual risks.

### Out of scope, named rather than hidden

- A root attacker, a compromised NetworkManager or kernel: all sit below the
  application and can rewrite the tunnel or the store.
- Disk theft: the key is at rest in a `0600` file, not encrypted. Encrypting it
  was considered and dropped for 0.2.0.
- Memory scraping of the running process.
- The VPN server and its operator; the peer's honesty about its `AllowedIPs`.
- Traffic leaving the machine when the tunnel drops: there is no kill switch.

### Trust boundaries

- GUI (operator) → session D-Bus service (same account) → NetworkManager
  (system) → kernel. The application never crosses into root on this path.
- GUI → `pkexec` → polkit → the fixed helper (root). This is the only privileged
  edge.
- The profile store is user-only; the NetworkManager connection store is
  root-owned. A profile is validated before it is handed across the boundary.

### The one privileged action, and what it cannot do

- Action `com.bit-crafts.vpn-manager.sysctl-src-valid-mark`, with
  `allow_any=no`, `allow_inactive=no`, `allow_active=auth_admin_keep`.
- The polkit file pins both the helper path and `argv1`; the application invokes
  exactly `[HelperPath, Verb]`; the helper accepts only
  `["sysctl-src-valid-mark"]` or `["--self-test"]` and writes one fixed
  `/proc/sys/net/ipv4/conf/all/src_valid_mark`.
- It cannot run another command, read or write another file, take a path or a
  value from the caller, or stay resident. It is one idempotent sysctl write, so
  the cached authorization is harmless.
- It runs as root for its lifetime: a bug in the helper is root code. That is why
  the verb surface is a single branch and the gate asserts the strings.

### Residual risks

- **No kill switch / always-on.** A dropped tunnel lets the machine's default
  route carry traffic. The leak warning covers DNS modes, not traffic.
- **No update channel.** The `.deb` is installed by hand; a framework CVE in
  Avalonia, Skia or .NET does not reach the operator automatically.
- **The key is unencrypted at rest** (`0600`). Anyone who can read the operator's
  files, or the disk, has it.
- **Same-account processes are inside the boundary** by design. The session bus
  is not a privilege boundary.
- **NetworkManager holds the key** in its root-owned connection store.
- **DNS containment is reported, never promised.** The banner warns; it does not
  enforce.

### Assumptions

- The operating system, NetworkManager and the session bus are not malicious.
- The operator's account is the trust anchor; a second account is not trusted
  with it.
- The peer's configuration describes the routes the operator intends to use.
