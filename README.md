# CC60 Control Center

Linux and Windows utilities for the keyboard lighting, fans, performance
profiles and graphics modes of the Acer Aspire A715-79G (Clevo `CLV0001` /
NP50RNA).

## Platforms

| Platform | Status | Scope | Documentation |
| --- | --- | --- | --- |
| Linux | Available | Keyboard lighting, fans, performance profiles and graphics modes | [`linux/README.md`](linux/README.md) |
| Windows | In development on `feature/windows-lighting` | Keyboard lighting only | [`windows/README.md`](windows/README.md) |

## Repository layout

| Path | Purpose |
| --- | --- |
| `linux/` | Kernel driver, root daemon, GTK4/libadwaita GUI, installer and tests |
| `windows/` | .NET 8 WPF lighting application (on the Windows feature branch) |
| `docs/protocol.md` | Shared CLV0001/DCHU hardware protocol and packet formats |
| `docs/data-format.md` | Shared preset/state JSON schemas and per-OS storage paths |
| `docs/screenshots/` | Application screenshots |

## Linux quick start

```bash
cd linux
sudo ./install.sh
```

See [`linux/README.md`](linux/README.md) for requirements, configuration,
the CLI, uninstall instructions and troubleshooting.

## Windows status

The Windows version is being developed separately on the
`feature/windows-lighting` branch as a .NET 8 WPF app. It uses the
vendor-installed `InsydeDCHU.dll` in user mode, needs no custom kernel driver,
and is scoped to keyboard lighting only. The vendor DLL and the Acer Control
Center installer are not included in this repository. See
[`windows/README.md`](windows/README.md) for build, install and data-path
details.

## License

GPL-2.0-or-later. See [`LICENSE`](LICENSE).
