# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The release workflow attests a JSON SBOM for the release assets.

### Changed

- The README follows the five entry-point questions.
- The Debian package is built by `packaging/build-deb.scs` instead of
  `packaging/build-deb.sh`.
- The legacy mark document is retired; the owner copyright and contact domain
  remain. The D-Bus and polkit identifiers stay `com.bit-crafts`.

## [0.3.0] - 2026-12-17

### Added

- Core moves to `v0.5.0`: the shared light/dark theme, typography, control
  styles and Fluent palette bridge replace the product-local theme.
- The redesigned master-detail surface carries a sticky action bar, shared
  cards, labelled editor fields and a bandwidth graph with smooth curves and a
  filled download area.
- NetworkManager-managed connections show a read-only summary card with their
  state, peers and source instead of an empty pane.
- The empty state distinguishes an empty profile list from a profile that is
  not selected.
- The product icon is refreshed from the branding assets and licensed under
  GPL-2.0-or-later, with the licence text shipped and the Debian copyright
  updated.
- Diagnostics probes `wg`, `nmcli`, `resolvectl` and the privileged helper
  and reports whether each is available.

### Changed

- Changing auto-reconnect on a live profile updates only its autoconnect
  setting; DNS and device reapply happen only when the DNS policy changes, so
  the tunnel is no longer interrupted for several seconds.
- Tunnel `Profile` and `Split` DNS disable opportunistic DNS-over-TLS, so a
  plain resolver answers without a multi-second fallback delay.
- Failed policy updates are refused before the stored state changes; connect
  and disconnect verify the resulting NetworkManager state and report
  authorization refusals without echoing the raw command.
- Read-only refusals use a generic message instead of naming internal
  operations; connecting an unknown profile reports not found before the
  one-active-tunnel check.
- A launch without `XDG_RUNTIME_DIR` places its fallback runtime directory
  under the `benmoussa` vendor namespace. (#22)
- A launch using the fallback runtime directory removes the legacy fallback
  directory left by 0.2.0 when it only holds stale socket files, and leaves it
  untouched when a live socket or other files are present.

## [0.2.0] - 2026-12-09

### Added

- Importing a profile asks for the interface name (sanitised and cut to the 15
  characters the kernel accepts) and the display name (the full file stem, the
  NetworkManager connection id), stores the alias, and offers to remove the
  source file once the copy is stored.
- The tunnel pane carries Export, Delete, Cancel and Save in one row at its top;
  the chrome subtitle carries the tunnel name and the pane keeps the state and
  the source line.
- New and Refresh are icon buttons with a tooltip and an automation name.
- The pane shows the selected tunnel's live bandwidth as a sparkline under the
  peers, and says so when the tunnel is not connected instead of drawing zeros.
- The DNS mode and the routing mode are derived from the profile, and a
  combination that can send queries outside the tunnel — a full route with the
  system resolver, a full route with split DNS, a mesh with the profile resolver
  — is shown as a persistent banner and confirmed before a manual change
  introduces it.
- An eight-case matrix covers the DNS mode against the routing mode.

### Fixed

- The DNS is applied before the autoconnect, so a connection that starts on a
  policy change no longer carries the previous resolver.
- DNS-over-TLS is opportunistic on the tunnel connection (`connection.dns-over-tls 1`,
  fall back to plain DNS) and the default (`-1`) is restored in system mode. With
  the host's global `DNSOverTLS=yes`, the plain resolver inside the tunnel was
  queried on port 853 with no fallback and every internet name timed out while
  the tunnel was up; the LAN routing domains kept working, which made it look
  like a partial failure. The resolver inside WireGuard needs no TLS of its own.
- The `ipv6.*` resolver fields are skipped when the interface disables IPv6;
  `nmcli` no longer validates fields NetworkManager ignores.
- Importing opens the configuration in the editor instead of leaving the row
  selected over an empty form.

### Changed

- An imported profile is read-only: its configuration, routing and DNS mode
  follow the `.conf`, and only connect, export, delete, the display name and
  auto-reconnect stay editable. A profile created with `+` stays editable, and
  several profiles may share one tunnel address; only one of them can be up at a
  time.
- Core moves to `v0.4.2`: an expected failure is a dismissible banner at the top
  instead of a corner toast, a success toast lasts ten seconds and sits at the
  top centre, and the current DNS warning keeps the same banner.
- Every expected failure logs its `CoreError` message beside its code.
- The notice address is `younes.benmoussa@bit-crafts.com` everywhere.
- The code and the scripts carry no comment except the two SPDX header lines.
- The public API baseline and its analyzer are gone; the product publishes no
  package and promises no binary compatibility.

### Removed

- The state backup and restore commands, their file pickers, the presenter
  methods and their tests: the feature was incomplete and is gone rather than
  half-offered, with the store helpers only it used.
- The Export, Import, "Back up state" and "Restore state" entries of the
  application menu. Export is a pane action and Import a glyph beside New and
  Refresh; only Paste profile stays in the menu.

## [0.1.1] - 2026-12-09

### Added

- A root `LICENSE` carrying the GNU GPL version 3 text, so a code host reports
  `GPL-3.0`; `LICENSES/` keeps the SPDX texts.

### Changed

- Core moves to the published `v0.4.1` release and Avalonia to 12.2.0, the
  version Core.UI requires; no product source changes.
- The Native AOT app and helper target `x86-64-v3` (AVX2, BMI2, FMA), so the
  `.deb` requires a Haswell (2013) or newer CPU.
- The six outdated top-level packages are current: `Microsoft.NET.Test.Sdk`
  18.12.0 (fixes CVE-2026-105544), `coverlet.collector` 10.1.1,
  `xunit.v3.mtp-off` 4.0.3, `xunit.runner.visualstudio` 4.0.1,
  `Microsoft.CodeAnalysis.PublicApiAnalyzers` 5.6.0 and
  `Tmds.DBus.Protocol` 0.95.2.
- The gate refuses a tracked build artifact (`artifacts/`, `*.deb`), a root
  `LICENSE` that diverges from `LICENSES/GPL-3.0-or-later.txt`, and a `LICENSE`
  that is not a regular file.
- Core is consumed from a gitignored `build-dependencies/core` clone at
  `CORE_VERSION` and `CORE_COMMIT`, never from a sibling checkout. The bootstrap
  rejects a linked worktree, any other origin, a moved tag, a wrong commit and a
  dirty clone; the gate runs it before the build.
- The gate follows the `csharp-app` contract with `tree`, `secrets`, `build`,
  `format`, `analyzers`, `tests`, `integration`, `aot`, `packaging`, `sbom`,
  `core`, `reuse`, `shellcheck`, `vpn` and `self`; CI runs it and uploads the
  log.
- The release workflow verifies that the tag is signed and on `main`; CI
  publishes the AOT binary and runs the GUI integration.
- The README carries the standard sections, `CODEOWNERS` names the owner, and
  the Scripts interpreter is pinned to `v0.3.0` with its checksum.
- The tree gate no longer hardcodes `0.1.0`; the packaging route compares
  `VersionPrefix`, the changelog and the Debian changelog.
- The application tests use sentence names; the D-Bus suite runs on a private
  bus with per-test directories; the state transfer and the shutdown use the
  presenter base.
- The view is passive: the presenter decides the connect/disconnect toggle, the
  dirty-save prompt and the read-only outcome; the view only displays and raises
  intents. The file pickers no longer filter extensions; the profile parser
  validates the content.
- The application tests are split into one-behaviour cases; the operation
  journal covers connect, disconnect, save, rename and policy; the D-Bus waits
  are condition waits. The shell command ids (`toggle`, `paste`, `export`,
  `backup`, `editor.addPeer`, `editor.generate`) are covered.

### Fixed

- Closing no longer quits with a tunnel still up: a failed profile list or a
  failed disconnect keeps the window open, shows the error and records it.
- Restoring the application state reloads the tunnel list; the presenter owns
  the backup and the restore.
- The CLI and the session D-Bus service write expected and unexpected failures
  to the application log and the crash log; a D-Bus error no longer carries the
  raw exception text.
- The application log redacts secret-shaped text before the sink, editor
  failures are logged, and a notification failure is recorded.
- The operation journal carries typed operation names and records failures as
  well as successes.
- A failing shell disposal still shuts down the host and the desktop and flushes
  the journal.
- The D-Bus integration suite runs on a private bus, and a plain `dotnet test`
  skips it instead of using the ambient session bus.

### Removed

- The unused application reconnect path, its policy, the physical-link reader,
  its parser and their tests; NetworkManager's autoconnect remains the reconnect
  policy.
- The dead product logger under `VpnManager.Core.Logging`; the product uses
  `Core.Diagnostics`.
- The hardcoded `0.1.0` tree version check; the packaging route owns the version
  comparison.
- The view's `StartRequested`/`StopRequested` events; `ToggleRequested` is the
  one connect intent.

## [0.1.0] - 2026-11-22

The first release of VPN Manager: a per-user WireGuard client for Debian GNOME,
written as `VpnManager.*` on Core v0.2.3.

### Added

- A master-detail surface: a persistent profile sidebar and one editable pane.
  The configuration form saves explicitly and shows a dirty dot in the header
  (Core 0.2.3), the display name commits inline, and the policy applies on
  change.
- The `CoreHost` composition: XDG paths, durable application log, operation
  journal, crash log, single-instance lock and the desktop notifier.
- The shared `Core.UI` shell: `CoreWindow` stack navigation, header commands,
  dialogs, toasts, banners, preferences and the About dialog.
- `--self-test` on the published Native AOT binary, and a `--diagnostics` path
  that runs without a display.
- A `tools/scripts/binaries/gate.scs` gate, a `.slnx` solution and Xunit v3 test
  projects.
- Per-profile NetworkManager policy: automatic reconnection, and the `Profile`,
  `System` and `Split` DNS modes applied through `nmcli`.
- A headless CLI: `--status [--json]`, `--connect`, `--disconnect` and
  `--policy --auto-reconnect/--dns-mode/--dns-search`.
- A fixed root helper and the polkit action
  `com.bit-crafts.vpn-manager.sysctl-src-valid-mark`; `--fix-sysctl` sets and
  verifies the full-tunnel sysctl through `pkexec`.
- An `nmcli monitor` event stream for immediate state refresh, with the periodic
  poll as fallback.
- A user-session D-Bus service, `com.bit-crafts.VpnManager`, with status,
  connect, disconnect and policy methods; the package ships its activation file.
- The product has no tray icon: closing the window quits, asking before
  disconnecting a connected profile, and a session end closes without that
  dialog.
- The policy card in the pane edits reconnection, the DNS mode and the routing
  domains for a profile; a live connection is updated without reconnecting.
- The display name is the NetworkManager connection id: a rename renames the
  connection too, while the file, the interface and the real tunnel name stay
  unchanged.
- The window identity on Wayland is set explicitly to `vpn-manager`, the
  desktop entry's base name, so the GNOME dash and the Alt+Tab switcher show
  the product name and icon instead of "Unknown".
- The window remembers its size and position (`window.json` under the state
  directory) and the first launch clamps the default size to the work area.
- The empty profile list offers an "Import a profile…" action.
- List rows carry an automation name and editor fields are labelled for
  assistive technology; keyboard focus is drawn as a ring.

### Changed

- Namespaces and assemblies are `VpnManager.Core`, `VpnManager.App` and
  `VpnManager.Helper`; the product identity is `VPN Manager`, the desktop id
  `vpn-manager`, the XDG namespace `benmoussa/vpn-manager`.
- Core is consumed at the pinned tag `v0.2.3` as a sibling source clone.
- Process execution uses the product `IProcessRunner` with argument vectors,
  fixed trusted directories, capped output and a timeout.
- The single-instance claim is `<vendor>-<application>.socket` under the
  per-user XDG runtime directory; the account suffix is no longer repeated.
- Profiles are stored through the platform atomic writer, owner-only, and the
  state and preferences through `JsonSettingsStore<T>`.
- The appearance preferences use `Core.Mvp.Services.AppearanceService`; the old
  product-local preferences dialog is gone.
- One button language: normal, accent (Save, Connect) and destructive (Delete,
  Remove peer) share the same box, border and disabled state.
- The application menu keeps the file actions only (paste, import, export,
  backup, restore); New, Delete and Refresh live in the sidebar and the pane.
- Network loss and automatic reconnection are desktop notifications, not
  toasts; success toasts no longer print a filesystem path. A connectivity
  change reported by NetworkManager while a tunnel is up also notifies.

### Fixed

- Selecting a profile no longer marks it dirty: Avalonia raises `TextChanged`
  through the dispatcher, after the presenter has loaded the fields, so the
  filled values looked like operator edits and switching profile asked to save.
  The editor compares a fingerprint of its values with the loaded one.
- A GNOME logout or shutdown no longer hangs: the session watcher answers
  `QueryEndSession` on the client object, closes on `EndSession` and `Stop`, and
  the process exits even when a disposal wedges.
- A second launch can no longer re-show a closed window and leave an
  unreachable process behind.
- Opening a new profile while a connected one was selected shows "New tunnel"
  and no Connect button instead of the previous profile and "Disconnect".
- The edit pane fills the window instead of shrinking to its cards, and no
  longer repeats the bandwidth the sidebar already shows.
- A destructive button is a strong red fill with a white label in both themes.
- A state file written before the full-tunnel DNS mode was retired still loads:
  the retired value reads as Profile instead of failing the document.
- A network that goes down is reported even when NetworkManager says `limited`
  or the daemon is asleep/disconnected, and every connectivity change is
  journalled with its value.
- `Split` DNS requires at least one routing domain; the policy is refused
  without one instead of sending every name to the profile DNS.
- A D-Bus operation that fails returns a typed
  `com.bit_crafts.VpnManager1.Failed` reply instead of a successful string.
- `--read-only --fix-sysctl` is refused like every other changing action.
- Disconnecting a name that never existed is a typed failure instead of a
  reported success.
- Connecting an already-connected profile is a no-op instead of deleting and
  re-importing the live connection.
- The editor preserves the stored `SaveConfig` line, like the hook keys.
- A failure shown as a toast is also written to the application log, so it
  stays readable after the toast disappears.
- A failed NetworkManager listing is no longer reported as "already
  disconnected": the failure reaches the caller.
- Deleting a profile only deletes the NetworkManager connection whose id
  represents it, never a connection matched by interface alone.
- A refused NetworkManager rename rolls the stored display name back, so the
  application and NetworkManager never keep different names after a failure.
- The `--dbus` service exits when the session bus ends, and on `SIGTERM`.
- A D-Bus call whose body does not match the method signature receives a typed
  error reply and leaves the service running.
- A second `--dbus` instance exits with a message instead of idling without the
  well-known name.
- An import path that starts with `-` is refused before it reaches `nmcli`,
  where it would be read as an option.
- A launch without `XDG_RUNTIME_DIR` uses an owner-only directory under the
  state home instead of the sticky `/tmp` fallback.
- A pseudo-file read under `/proc` or `/sys` is capped like a profile read.

### Security

- A stored profile is re-parsed and re-validated before it is handed to
  NetworkManager; a parse failure refuses the connection instead of passing the
  raw text.
- Hook keys (`PreUp`, `PostUp`, `PreDown`, `PostDown`) are stripped from the
  copy handed to NetworkManager: NetworkManager does not run them, and the
  product never passes a command it cannot honour. The stored profile keeps the
  original hook lines for reference.
- Profile reads are bounded and no-follow; a symbolic link or an oversized file
  is refused. The import temporary directory is owner-only and lives under the
  application state directory.
- A manual disconnect marks the NetworkManager profile as `autoconnect no`
  until the next manual connect, so NM does not override the operator's intent.
- DNS is applied through NetworkManager; `/etc/resolv.conf` is never edited.
- The Debian post-install applies only the package's own sysctl drop-in, not
  every drop-in on the machine.
- `network-manager` and `wireguard-tools` are dependencies of the package, not
  recommendations.

### Removed

- The vendored shared-library source, the old privileged helper, the system
  scope, the `wg-quick` activation path and the product-local
  About/Preferences/tray implementations.
