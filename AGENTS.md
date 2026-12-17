# AGENTS.md — VPN Manager

A per-user WireGuard client for Debian GNOME: it lists profiles, imports and
exports them, and connects and disconnects through NetworkManager. The GUI never
elevates; one fixed helper action is explicit. No private key is printed. This
repository ships one product, not a library and not a tool.

## Gates

Gate profile: csharp-app + vpn

The gate is `tools/scripts/binaries/gate.scs` and the only entry point. It runs
the mandatory checks `tree`, `secrets`, `build`, `format`, `analyzers`, `tests`,
`integration`, `aot`, `packaging`, `sbom`, `core`, `reuse`, `shellcheck`, `vpn`
and `self`, writes `$TMPDIR/opencode/vpn-manager/logs/gate.log` and prints one
`VERDICT` line. `bench` and `profile` are advisory. `gate.scs release --tag
vX.Y.Z` is the pre-tag check: the tag is signed, on `main`, matches the changelog
version, and the `.deb` of that version exists. The `gate` skill holds the
contract.

## Build and test

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1   # Debian ships no ICU

dotnet build VpnManager.slnx -c Release
dotnet test  VpnManager.slnx -c Release --no-build
scripts check --deny-warnings tools/scripts/binaries/gate.scs
scripts run tools/scripts/binaries/gate.scs        # one VERDICT line, exit 0/1
```

The gate checks the tracked tree, the secrets, the version, the build, the
format, the analyzers, the tests, the D-Bus integration, the AOT publish and
self-test, the Debian packaging, the SBOM, the Core pin, `reuse`, shellcheck and
the VPN security invariants. It needs Git, `reuse`, `shellcheck`, the Native AOT
toolchain, `dbus-run-session` and the Scripts interpreter on `PATH`; it writes
nothing tracked and keeps its publish and log trees under
`$TMPDIR/opencode/vpn-manager`.

## Core

Core is source-only and pinned by [`CORE_VERSION`](CORE_VERSION) (`v0.5.0`) and
[`CORE_COMMIT`](CORE_COMMIT)
(`1bbdf4ebc280e4b31893623800cc3488d56e51b4`). It is never a NuGet package, never
vendored and never the developer's sibling checkout. A gitignored clone at
`build-dependencies/core` is the only source:

```sh
tools/scripts/binaries/core-dependency.scs           # clone at the pin and verify
tools/scripts/binaries/core-dependency.scs --refresh # re-clone
```

The projects reference `../../build-dependencies/core/src/...`; the pin and the
references change in the same commit as the API adaptation. The clone comes from
`https://github.com/benmoussa-younes/core.git` only. The bootstrap rejects a
linked worktree (`.git` is a file), any other origin, a tag that is not the pin,
a commit that is not `CORE_COMMIT` and a dirty tree; the remediation is
`rm -rf build-dependencies/core` and a rerun. Working on a local core checkout
cannot change what this repository builds.

## Conventions

- No comment: a code file carries only its two SPDX header lines; a `.scs` file
  keeps its shebang. A reason lives in the commit body, the test name or `docs/`.
- An imported profile is immutable: its configuration, routing and DNS mode
  follow the `.conf`; only a created profile is editable. Change an imported
  profile by fixing the file and importing it again.
- Three assemblies: `VpnManager.Core` is headless; `VpnManager.App` is the
  Avalonia shell and CLI; `VpnManager.Helper` is the fixed root helper.
- MVP: a passive view publishes a `ShellSnapshot`; commands travel back as ids.
  No business rule in code-behind, no DI container, no service locator.
- `Result<T>`/`CoreError` for an expected failure; an exception is a bug.
- Native AOT only: `PublishAot` on the executable, `IsAotCompatible` and the trim
  analyzer on the library. No reflection, no dynamic code, no runtime codegen.
  The app and the helper target `x86-64-v3` (AVX2, BMI2, FMA; Haswell 2013+).
- Every package version is central in `Directory.Packages.props`. Only nuget.org.
- The product names Core, Avalonia and the reference implementation in `NOTICE`
  and `THIRD-PARTY`.

## Security

- No secret in a tracked file, a command line, a log or a process argument.
- `nmcli`, `wg`, `resolvectl` and the fixed helper are started with an argument
  vector through `IProcessRunner`; never a shell string, never `PATH`. The
  long-lived `nmcli monitor` is the one exception: an absolute path, no shell,
  and its lines only trigger a poll. Desktop notifications go through the
  session bus, not an external command.
- The profile store is owner-only (`0600`/`0700`), read no-follow and bounded,
  written atomically. A stored profile is validated before NetworkManager sees it.
- The GUI never invokes `sudo` or an arbitrary root command and never reads or
  writes `/etc/wireguard`. `--fix-sysctl` is the one fixed helper path, through
  `pkexec` and polkit; installing the `.deb` is the operator's decision.
- A vulnerability report is private: follow `SECURITY.md`.

## Repository facts

- Product version `0.3.0`; licence `GPL-3.0-or-later`; documentation
  `CC-BY-SA-4.0`.
- Core pin `v0.5.0`; the desktop id is `vpn-manager`; the XDG namespace is
  `benmoussa/vpn-manager`. The session D-Bus service and polkit actions use
  `com.bit-crafts` (the reverse-DNS of the owned `bit-crafts.com` domain); the
  two namespaces are intentional and must not be unified.
- There is no tray icon. Closing the window quits, asking before disconnecting a
  connected profile; a logout or shutdown closes without the dialog.
- The display name is the NetworkManager connection id; the file stem, the
  interface and the real tunnel name never change. The policy (reconnection, DNS
  mode, routing domains) is edited in the pane's policy card and stored in
  `state.json`, not in the `.conf`.
- The UI is a master-detail surface: a persistent sidebar and one editable pane,
  no pushed detail page and no toolbar. The configuration form saves explicitly
  (dirty dot from `ShellSnapshot.IsDirty`), the display name commits inline and
  the policy applies on change.
- A release is a signed tag `v<version>` and the `.deb`, the source archive, an
  SPDX document and a `SHA256SUMS` that covers all three.

## Commits and releases

- One branch per task, `work/<slug>`; one concern per commit; English, imperative subject; the body says why.
- Delegated under the skill gates: branch push, auto-merge after a fresh review bound to the head sha with all checks green, signed-tag release and pending-deployment approval per `OWNER.md`; any missing precondition stops for the owner.
- A change lands on `main` only when the gate prints `VERDICT: PASS`; the owner
  reviews the pull request and orders the release.

## Limits

- External contributions are not accepted; a fork is the supported way (see
  `README.md` and `CONTRIBUTING.md`). No warranty or support beyond the licence.
- WireGuard only; no server, no multi-protocol, no kill switch.
- NetworkManager is the engine; X11 is reached through XWayland, native Wayland when offered.
