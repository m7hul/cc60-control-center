# CLV0001 / Clevo DCHU protocol notes

This document records the hardware interface shared by the Linux and Windows
implementations. It is a reference for the driver and application code in this
repository; it is not vendor documentation.

## Target hardware

- Laptop: Acer Aspire A715-79G (Clevo NP50RNA chassis)
- ACPI device: `CLV0001`
- ACPI DSM UUID used by the Linux driver:
  `93f224e4-fbdc-4bbf-add6-db71bdc0afad`

## ACPI DSM commands used by the Linux driver

The Linux driver evaluates the `CLV0001` `_DSM` method with a package containing
one 32-bit integer argument and command number `cmd`.

| Command | Purpose | Argument | Result |
| --- | --- | --- | --- |
| `0x63` | Fan 1 telemetry | `0` | packed duty, temperature and raw value |
| `0x64` | Fan 2 telemetry | `0` | packed duty, temperature and raw value |
| `0x67` | Keyboard lighting | 4-byte packet encoded as a little-endian `u32` | status |
| `0x68` | Maximum fan mode | `0xffffffff` | status |
| `0x69` | Automatic fan mode | `0x0f` | status |
| `0x79` | Performance profile | `0x19000000 | profile` (0-3) | status |

The fan telemetry layout returned by `0x63`/`0x64` is:

- bits 0-7: duty value, where `duty_percent = value * 100 / 255`
- bits 16-23: temperature in degrees Celsius
- remaining bits: raw register value

## Windows user-mode interface

On Windows, the installed vendor DLL exposes the same DCHU commands without a
custom kernel driver:

```c
int SetDCHU_Data(int command, unsigned char *data, int length);
```

- Calling convention: Cdecl.
- Architecture: x64 only. A 32-bit process cannot load the x64 DLL.
- Default DLL path:
  `C:\Program Files (x86)\ControlCenter\InsydeDCHU.dll`
- Keyboard command: `103` decimal, which is `0x67`.
- `data` is a 4-byte packet for keyboard commands and `length` is `4`.
- The vendor DLL and Control Center installer are not redistributed in this
  repository. The DLL must come from the official Acer/Clevo driver package.

Applications should load the DLL dynamically so a missing or mismatched DLL
produces a readable error instead of failing at process start. A 64-bit process
is mandatory.

## Keyboard lighting packets (`0x67`)

The Linux driver encodes keyboard packets as a little-endian 32-bit argument:

- Colour: `0xF0000000 | ((blue & 0xff) << 16) | ((red & 0xff) << 8) | (green & 0xff)`
  which is sent as bytes `G R B F0`.
- Brightness: `0xF4000000 | level`, where `level` is 0-255, sent as bytes
  `L 00 00 F4`.

The NP50RNA packet set documented by the public KeyLume project is:

| Packet bytes | Meaning |
| --- | --- |
| `00 10 00 00` | Backlight on |
| `00 A0 00 00` | Backlight off |
| `G R B F0` | Colour, channel order `G, R, B` |
| `L 00 00 F4` | Brightness, `L` is 0-255 |
| `00 00 00 30` | Firmware breathe |
| `00 00 00 90` | Firmware cycle |
| `00 00 00 A0` | Firmware strobe |

The Linux driver also exposes firmware effect values from the Clevo DCHU
command set used by tuxedo-drivers:

| Effect | Value |
| --- | --- |
| `static` | `0x00000000` |
| `breathe` | `0x1002a000` |
| `cycle` | `0x33010000` |
| `dance` | `0x80000000` |
| `flash` | `0xa0000000` |
| `random` | `0x70000000` |
| `tempo` | `0x90000000` |
| `wave` | `0xb0000000` |

Firmware effects vary by model and firmware version. Only modes verified on the
target laptop should be enabled by default. Software animations should send
colour and brightness packets directly; the firmware effect list is optional
and configurable.

## Implementation notes

- Each `SetDCHU_Data` call has non-trivial overhead. Cache the last sent state
  and skip writes when nothing changed.
- Fold software animation brightness into the RGB bytes so each frame is a
  single colour write where possible.
- Retry transient failures a small number of times, then back off instead of
  busy-looping.
- Never send fan or profile commands from the lighting-only Windows app.

## Sources and credits

- Linux driver command encodings follow the GPL-2.0+ tuxedo-drivers project.
- The user-mode DLL signature and NP50RNA keyboard packet table were confirmed
  from the public MIT-licensed KeyLume project (`mayanksaini002/KeyLume`).
- The DSM UUID was confirmed against the vendor `InsydeDCHU.dll` during Linux
  driver development.
