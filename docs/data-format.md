# Data formats and storage

This repository keeps user presets and service/app state in small JSON files.
The preset schema is shared between the Linux and Windows applications so a
preset file can be moved between platforms.

## Lighting object

The lighting object is used in presets and saved state:

```json
{
  "effect": "static",
  "color": "ffffff",
  "brightness": 180,
  "speed": 50,
  "firmware": "breathe",
  "sequence": [["ff0000", 600], ["0000ff", 600]],
  "smooth": true
}
```

Validation rules:

| Field | Type | Rules |
| --- | --- | --- |
| `effect` | string | one of `static`, `breathing`, `rainbow`, `random`, `temperature`, `sequence`, `firmware`, `off` |
| `color` | string | six hex digits, `RRGGBB`, lowercase or uppercase accepted and normalized lowercase |
| `brightness` | integer | 0-255 |
| `speed` | integer | 1-100 |
| `firmware` | string | one of `breathe`, `cycle`, `dance`, `flash`, `random`, `tempo`, `wave` |
| `sequence` | array | 1-16 items; each item is `[color, duration_ms]` with duration 200-10000 ms |
| `smooth` | boolean | fade between sequence steps |

Platforms may expose only a subset of effects (for example, the Windows
lighting app does not provide fans/profiles). Unknown or unsupported effects in
a preset must be rejected or fall back to `static` with a visible warning; they
must not crash the app.

## Presets file (`presets.json`)

```json
{
  "version": 1,
  "presets": [
    {
      "name": "Warm desk",
      "lighting": {
        "effect": "static",
        "color": "ffb070",
        "brightness": 180,
        "speed": 50,
        "firmware": "breathe",
        "sequence": [["ff0000", 600], ["0000ff", 600]],
        "smooth": true
      }
    }
  ]
}
```

Rules for parsing:

- Invalid files or missing files fall back to an empty preset list.
- Maximum 50 presets; duplicate names are ignored after the first.
- Names are trimmed and limited to 40 characters.
- Writes are atomic: write a temporary file, flush/fsync where available, then
  replace the destination.

### Locations

| Platform | Presets | Settings | Service/app state | Logs |
| --- | --- | --- | --- | --- |
| Linux | `~/.config/cc60-gui/presets.json` (or `$XDG_CONFIG_HOME/cc60-gui/presets.json`) | `/etc/cc60/cc60d.json` | `/var/lib/cc60/state.json` | systemd journal (`journalctl -u cc60d`) |
| Windows | `%APPDATA%\CC60\presets.json` | `%APPDATA%\CC60\settings.json` | `%LOCALAPPDATA%\CC60\state.json` | `%LOCALAPPDATA%\CC60\logs\` |

On Windows, `APPDATA` is the roaming per-user data directory and
`LOCALAPPDATA` is the machine-local per-user data directory. The app must
create missing directories with user-only permissions and must work without
administrator rights.

## Service state (`state.json`)

The Linux daemon persists:

```json
{
  "version": 1,
  "lighting": { "...lighting object..." },
  "profile": 2,
  "gpu_pending": null
}
```

- `profile` is `null` or an integer 0-3.
- `gpu_pending` is `null` or `{"mode": "integrated|hybrid|nvidia|reset", "boot_id": "..."}`.
- Fan mode is deliberately not persisted; fans return to automatic control on
  service start and stop.
- Windows lighting app state stores the same `version` and `lighting` object;
  it does not include Linux-only profile/GPU fields. Missing or invalid fields
  fall back to the lighting defaults above.

## Configuration

Linux `/etc/cc60/cc60d.json`:

```json
{
  "firmware_effects": ["breathe"],
  "allow_fan_max": true
}
```

Windows `%APPDATA%\CC60\settings.json` uses equivalent lighting settings:

```json
{
  "firmware_effects": ["breathe"],
  "dll_path": "C:\\Program Files (x86)\\ControlCenter\\InsydeDCHU.dll",
  "start_at_login": true,
  "idle_off_minutes": 0
}
```

Invalid entries in `firmware_effects` are ignored and unsafe/unknown firmware
modes are not enabled by default. The Windows app must never call fan, profile
or GPU commands.

## Moving presets between platforms

The schemas match, so a Linux `~/.config/cc60-gui/presets.json` can be copied to
`%APPDATA%\CC60\presets.json` on Windows (and back). Effects not supported by
the destination platform are skipped or reported by that platform.
