# CC60 Control Center for Windows

A keyboard-lighting-only companion app for the Acer Aspire A715-79G (Clevo
`CLV0001` / NP50RNA) running Windows. It is a .NET 8 WPF application that uses
the vendor-installed `InsydeDCHU.dll` in user mode. It needs no custom kernel
driver and no administrator rights at runtime.

The vendor DLL and Acer Control Center are not part of this repository. Install
Acer Control Center first so the DLL exists at:

```text
C:\Program Files (x86)\ControlCenter\InsydeDCHU.dll
```

The DLL path can be changed in the app's Settings tab.

## Features

- Lighting turn-on and turn-off.
- Static colour, software breathing, rainbow, random and multi-step light
  macros with optional fades.
- Built-in firmware modes: breathe, cycle and flash/strobe, enabled
  individually in Settings.
- Brightness 0-255, software effect speed 1-100, and 1-16 macro steps
  (200-10000 ms each).
- Presets, settings persistence, idle auto-off, tray icon, start with Windows
  sign-in (minimized to tray), single-instance-style background operation and
  a diagnostics panel.
- Only keyboard-lighting DCHU commands are sent. The app has no fan,
  performance-profile or graphics-mode controls.

## Build and test

Requirements: Windows 10/11 x64 and the .NET 8 SDK.

```powershell
cd windows
dotnet test CC60.Windows.sln -c Release
.\scripts\build.ps1
```

`build.ps1` tests, then publishes a self-contained single-file app to
`windows\dist\CC60`. Pass `-FrameworkDependent` to publish a smaller build that
requires the .NET 8 Desktop Runtime on the target machine.

The Core project can be compiled on Linux with
`EnableWindowsTargeting=true`, but the WPF app itself must be built and run on
Windows. The GitHub Actions workflow
[`.github/workflows/windows.yml`](../.github/workflows/windows.yml) builds,
tests and publishes the app on `windows-latest`.

## Install and remove

```powershell
cd windows
.\scripts\install.ps1
```

The installer copies the published files to
`%LOCALAPPDATA%\Programs\CC60` and creates a Start Menu shortcut. Use
`-NoShortcut` to skip the shortcut or `-Launch` to start the app afterwards.

```powershell
.\scripts\uninstall.ps1
```

Pass `-RemoveUserData` to also delete the per-user settings, presets and state.

## Data locations

| File | Path |
| --- | --- |
| Presets | `%APPDATA%\CC60\presets.json` |
| Settings | `%APPDATA%\CC60\settings.json` |
| Runtime state | `%LOCALAPPDATA%\CC60\state.json` |
| Logs directory | `%LOCALAPPDATA%\CC60\logs\` |

Set `CC60_DATA_DIR` to override both roots; the app then uses
`<dir>\roaming` and `<dir>\local`. Preset files use the shared schema from
[`docs/data-format.md`](../docs/data-format.md).

## Hardware notes

- The app lazily loads the 64-bit `InsydeDCHU.dll` and calls
  `SetDCHU_Data(103, data, length)` over the `0x67` keyboard command.
- Verified packets and limits are documented in
  [`docs/protocol.md`](../docs/protocol.md). Retries use exponential backoff
  (250 ms up to 10 s) and cached state avoids spamming the controller.
- Firmware effects are opt-in because the vendor firmware has modes that are
  not verified for this keyboard. Only breathe, cycle and flash are exposed.
- The shared format includes a temperature effect; the Windows app does not
  have a temperature source, so it is not shown and saved settings fall back
  to static.
- Turning the display off or locking Windows can invalidate cached hardware
  state; the app re-sends lighting after resume and unlock.

## Limitations

- Tested only against the shared protocol and Core unit tests so far; real
  hardware verification on a Windows install is still required.
- Lighting only. Fan control, performance profiles and graphics modes remain
  out of scope for this app.
- The application depends on the vendor DLL shipped by Acer Control Center.
