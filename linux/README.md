# CC60 Control Center for Linux

A GTK4/libadwaita control center, root service and DKMS driver for the
keyboard lighting, fans, performance profiles and graphics modes of the
Acer Aspire A715-79G (Clevo `CLV0001`).

![CC60 Control Center](../docs/screenshots/linux.png)

## Components

| Path | Purpose |
| --- | --- |
| `driver/` | Kernel module `cc60` (version 0.2) and the small `cc60` CLI |
| `cc60d` | Root service that owns the hardware and exposes a Unix socket |
| `cc60-gui` | GTK4/libadwaita desktop application (`io.github.cc60.ControlCenter`) |
| `cc60d.service` | systemd unit for `cc60d` |
| `cc60d.json` | Default daemon configuration |
| `tests/test_cc60.py` | Unit/integration tests using a temporary fake sysfs tree |
| `install.sh`, `uninstall.sh` | Installer and uninstaller |

## Features

- Software lighting effects: static, breathing, rainbow, random colour,
  temperature, custom sequence/macro, and off.
- A sequence editor with 1–16 steps, per-step colour and 200–10000 ms
  duration, reordering, fading between steps and a looping preview.
- Named lighting presets saved per user in `~/.config/cc60-gui/presets.json`.
- Optional firmware keyboard effects from the Clevo DCHU command set;
  only `breathe` is enabled by default.
- Live fan duty/temperature readings for both fans, with a progress bar
  and raw register value.
- Performance profiles 0–3 and Automatic/Maximum fan modes.
- Graphics mode switching through `envycontrol` (Integrated, Hybrid,
  NVIDIA and reset) with confirmation and a reboot banner.
- State restoration across service restarts and reboots: lighting and
  profile are saved; Maximum fan mode and GPU pending state are not
  restored.
- Access restricted to root and members of the `wheel` group.

## Requirements

Tested on Fedora 45 Workstation (GNOME/Wayland, kernel
`7.3.8-300.fc45.x86_64`). Required packages:

```bash
sudo dnf install dkms gcc make "kernel-devel-$(uname -r)" \
  python3-gobject gtk4 libadwaita
```

- `envycontrol` is optional; without it the Graphics page is read-only
  and reports that envycontrol is missing.
- Your user must be in the `wheel` group (`id -nG`).
- Secure Boot requires the kernel module to be signed. DKMS signs modules
  with its machine-owner key; enroll it once if needed:
  `sudo mokutil --import /var/lib/dkms/mok.pub`, then reboot and choose
  Enroll MOK.

## Install

From this directory:

```bash
sudo ./install.sh
```

The installer:

1. Installs `cc60d`, `cc60-gui`, the CLI, desktop entry, icon, documentation,
   default configuration and systemd unit under `/usr/local`, `/etc` and
   `/var/lib`.
2. Copies the driver source to `/usr/src/cc60-0.2` and builds/installs it
   with DKMS for the running kernel. DKMS handles module signing.
3. Restores SELinux/desktop metadata where tools are available.
4. Enables and starts `cc60d.service`, then waits for
   `/run/cc60/cc60.sock`.

To inspect what would be staged without activating the driver or service:

```bash
DESTDIR=/tmp/cc60-stage ./install.sh
```

Launch **CC60 Control Center** from the app grid, or run `cc60-gui`.

### Uninstall

```bash
sudo ./uninstall.sh                 # keep config, state and presets
sudo ./uninstall.sh --purge         # remove config, state and presets too
sudo ./uninstall.sh --keep-driver   # remove only the app and service
```

By default the uninstaller removes the service, installed application
files and all `cc60` DKMS versions/source directories. Configuration,
saved state and the invoking user's presets are kept unless `--purge` is
given.

## Configuration

`/etc/cc60/cc60d.json`:

```json
{
  "firmware_effects": ["breathe"],
  "allow_fan_max": true
}
```

- `firmware_effects`: enabled subset of
  `static`, `breathe`, `cycle`, `dance`, `flash`, `random`, `tempo`,
  `wave`. Invalid or unsupported entries are ignored. Restart `cc60d`
  after editing: `sudo systemctl restart cc60d`.
- `allow_fan_max`: when `false`, the service hides/disables Maximum fan
  mode even if the driver offers it.

Saved service state lives in `/var/lib/cc60/state.json` (mode 0600).
`cc60d` writes it atomically. Lighting and profile are restored at
startup; fan mode always starts as Automatic.

### Adding firmware effects

Firmware keyboard modes vary by model and firmware. Only `breathe` is
enabled by default so the app does not send untested commands. To test
others safely, stop the service first so it does not compete for the
keyboard:

```bash
sudo systemctl stop cc60d
cc60 effect list
sudo cc60 effect cycle      # try each name and watch the keyboard
# restore normal control when finished
sudo cc60 effect static
sudo systemctl start cc60d
```

Add only the names that behave correctly to `firmware_effects`, then
restart `cc60d`. Firmware modes are executed by the keyboard, so the
daemon's software brightness/speed sliders do not animate them.

## Using the app

### Lighting

- **Effect** switches between software effects and the enabled firmware
  effects.
- **Colour** and the swatch row choose the base colour for software
  effects. Some effects (rainbow/random) derive their colours from it.
- **Brightness** is the keyboard backlight brightness (0–255).
- **Speed** sets animation speed for breathing/rainbow/random; its note
  explains when it has no effect.
- **Light macro** appears for the custom sequence effect. Add up to 16
  steps, edit a step's colour by clicking its colour button, adjust the
  duration in milliseconds, reorder/remove steps, and enable/disable
  fading between steps.
- **Presets** stores the current colour, effect, brightness, speed,
  firmware mode, sequence and fade setting under a name. Select a preset
  and use the check button to apply it or the trash button to delete it.
  Replacing or deleting asks for confirmation.

Software animations run in `cc60d` at a 0.10 s tick. The daemon writes a
new colour only when the computed colour changes. The software effect
`off` writes brightness 0; switching back restores the selected
brightness and colour.

### Fans and profiles

- Fan cards poll `fan1`/`fan2` every 2 seconds. A reading looks like
  `27 % duty · 53 °C`, with the raw value in the subtitle
  (`raw 0x00352c47`).
- Profile buttons map to driver profile values 0–3. The displayed labels
  (`Quiet`, `Power saving`, `Performance`, `Entertainment`) are a UI
  convenience and should be confirmed against your firmware.
- **Automatic** restores firmware fan control (`fan_auto`).
  **Maximum** requests full duty on both fans (`fan_max`, command
  `0x68` with `0xffffffff`).
- Maximum fan mode is never saved. `cc60d` sets Automatic on startup and
  again when it stops, so a service stop, crash/restart or system shutdown
  returns the fans to automatic control.

### Graphics

- The Graphics page reads the current mode with `envycontrol --query`.
- Switching asks for confirmation before running
  `envycontrol -s integrated|hybrid|nvidia` or `envycontrol --reset`
  via the daemon.
- Switching changes the system graphics configuration and takes effect
  after a reboot; the app does not reboot automatically. Save your work
  before switching.
- While a switch is pending, the app shows a banner and disables repeated
  switching. The pending marker is cleared once the boot ID changes.
- If `envycontrol` is missing or a command fails, the page shows the
  error instead of changing anything else.

## CLI

`cc60` is a thin diagnostic/recovery tool for the driver's sysfs
attributes. Most write operations invoke `sudo`, while the GUI and
`cc60d` do not use this CLI.

```text
cc60 status
cc60 profile 0-3
cc60 color RRGGBB
cc60 brightness 0-255
cc60 effect list
cc60 effect static|breathe|cycle|dance|flash|random|tempo|wave
cc60 auto
cc60 max
cc60 gpu [query|integrated|hybrid|nvidia|reset]
```

## Service and security

- `cc60d` runs as root under systemd, logs to the journal
  (`journalctl -u cc60d`), and creates `/run/cc60/cc60.sock` as
  `root:wheel` mode `0660`.
- Clients are authenticated with `SO_PEERCRED`; root and users whose
  primary or supplementary groups include `wheel` are allowed. Other
  users are rejected. Keep `wheel` membership limited to trusted users.
- The daemon reads/writes the `cc60` sysfs attributes and runs
  `envycontrol` as root. It has no network listener.
- The wire protocol is one JSON object per line with a 64 KiB limit:
  `{"method": "get_state"}` or
  `{"method": "set_lighting", "args": {"lighting": {...}}}`. Supported
  methods are `get_state`, `set_lighting`, `set_profile`, `set_fan_mode`,
  `set_gpu`, `refresh` and `ping`.
- Request changes are validated in the daemon (colours, ranges, sequence
  length/durations, known method names, firmware mode allow-list). The
  service serialises lighting writes, profile/fan changes and GPU
  operations.

## Testing

Run the test suite from this directory:

```bash
python3 -m unittest discover -s tests -v
```

The tests load `cc60d` and `cc60-gui` as modules, use a temporary fake
sysfs tree, a fake `envycontrol`, and a temporary Unix socket. They do
not touch the real keyboard, fans, graphics configuration or running
service. Tests cover validation, colour/animation math, state
restoration, startup fan reset, firmware fallback, GPU pending state,
socket round-trips, error handling, preset storage and GUI normalization
helpers.

## Installed files

```text
/usr/local/bin/cc60d
/usr/local/bin/cc60-gui
/usr/local/bin/cc60
/usr/local/share/applications/io.github.cc60.ControlCenter.desktop
/usr/local/share/icons/hicolor/scalable/apps/io.github.cc60.ControlCenter.svg
/usr/local/share/doc/cc60/README.md
/etc/systemd/system/cc60d.service
/etc/cc60/cc60d.json
/var/lib/cc60/state.json
/usr/src/cc60-0.2/
/lib/modules/<kernel>/extra/cc60.ko.*   (installed by DKMS)
```

User presets are stored in `~/.config/cc60-gui/presets.json`. The socket
is `/run/cc60/cc60.sock`.

## Troubleshooting

- **“CC60 service is not running” / permission denied**
  Check `systemctl status cc60d`, `journalctl -u cc60d -n 50`, and that
  your user is in `wheel` (`id -nG`). The socket must be `root:wheel` and
  mode `0660`.
- **Driver not available**
  Check `lsmod | grep cc60`, `dkms status`, and
  `ls /sys/bus/platform/drivers/cc60/CLV0001*`. On Secure Boot systems,
  build/load failures are usually signing related; enroll the DKMS MOK
  key and reboot. After a kernel update, make sure the matching
  `kernel-devel` package is installed so DKMS can rebuild.
- **Firmware effect fails or behaves unexpectedly**
  Disable that entry in `/etc/cc60/cc60d.json`, restart `cc60d`, or use a
  software effect. `static` is always available.
- **Maximum fan unavailable**
  The running driver may be the older 0.1 module, or `allow_fan_max` is
  false. Confirm the loaded module is 0.2:
  `cat /sys/module/cc60/version`. Re-run the installer or reboot after
  DKMS installation.
- **GPU page says envycontrol is not installed**
  Install `envycontrol` on `PATH` (the daemon expects `/usr/bin/envycontrol`
  by default) and restart `cc60d`.
- **Preset save fails**
  The GUI writes `~/.config/cc60-gui/presets.json`. Check that the config
  directory is writable by your user.

## Limitations

- The driver targets the `CLV0001` ACPI device (Acer Aspire A715-79G /
  Clevo DCHU). Other laptops are not supported.
- Per-key RGB zones, gradients, custom fan curves and automatic GPU
  reboot are intentionally not implemented.
- Profile labels and firmware keyboard effect behaviour are firmware
  dependent; verify them on your machine.
- The GUI and daemon are designed for a single local user session group
  (`wheel`); they do not provide remote access or per-user authorization.

## Credits

The `cc60` kernel module follows the Clevo DCHU command set and ACPI DSM
interface documented by the GPL-2.0+ [tuxedo-drivers](https://github.com/tuxedo-computers/tuxedo-drivers)
project.

## License

GPL-2.0-or-later. See [LICENSE](../LICENSE).
