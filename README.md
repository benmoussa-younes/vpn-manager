# VPN Manager

A per-user WireGuard client for Debian GNOME: it imports profiles, connects and disconnects through NetworkManager, shows the live tunnel state, and never displays a private key.

## Why

- Manages per-user WireGuard profiles through NetworkManager, one active tunnel at a time.
- Keeps imported profiles read-only; profiles created with `+` stay editable.
- Shows tunnel state, bandwidth, peers and DNS containment.
- Applies reconnection, DNS mode and split search domains per profile.
- Keeps the GUI unprivileged; `--fix-sysctl` is the one fixed polkit action. The session D-Bus service and polkit actions use `com.bit-crafts`.
- Provides a headless CLI and a session D-Bus service for scripts and desktop integration.
- Manages WireGuard only: no server, no multi-protocol and no kill switch.

## Get started

Prerequisites:

- Debian 13 (trixie) amd64 with GNOME, NetworkManager and `wireguard-tools`.
- x86-64-v3 (AVX2, BMI2, FMA; Haswell 2013+) for the Native AOT binaries.
- `systemd-resolved` is optional; notifications use the GNOME session bus.

Install a release package and start the client:

```sh
sudo apt-get install -y ./vpn-manager_<version>-1_amd64.deb
vpn-manager
```

The package includes the `vpn-manager(1)` manual page. Useful commands:

```sh
vpn-manager --help
vpn-manager --status
vpn-manager --diagnostics
```

Build, test and package from source:

```sh
./tools/scripts/binaries/core-dependency.scs
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build VpnManager.slnx -c Release
dotnet test VpnManager.slnx -c Release --no-build
scripts run tools/scripts/binaries/gate.scs
packaging/build-deb.scs
```

The gate needs the Scripts interpreter, Git, `reuse`, `shellcheck`, the Native AOT toolchain and `dbus-run-session`.

## Help

- Manual: `vpn-manager --help` and `man vpn-manager`
- Security policy and private reports: [SECURITY.md](SECURITY.md)
- Licence: [LICENSE](LICENSE) (`GPL-3.0-or-later`); third-party notices: [THIRD-PARTY](THIRD-PARTY)
- Changes: [CHANGELOG.md](CHANGELOG.md)

## Contributing

- Fork-only: external contributions are not accepted; forks are welcome under the licence terms.
- Workflow: [CONTRIBUTING.md](CONTRIBUTING.md).
- Security reports: [SECURITY.md](SECURITY.md), never a public issue.

## Maintainers

- Younes BENMOUSSA; maintained as is by one author with no support contract, service level or warranty beyond the licence.
