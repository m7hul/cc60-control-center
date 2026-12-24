cc60 0.2 for Fedora (Acer Aspire A715-79G / CLV0001)

The driver exposes fan readings, profile selection, static keyboard colour
and brightness, keyboard effect commands, and automatic/maximum fan control.
The cc60d service and GUI use these interfaces; the CLI remains available
for diagnostics and recovery.

Install everything from the parent directory:  sudo ./install.sh
CLI:     cc60 status | profile 0-3 | color RRGGBB | brightness 0-255
         cc60 effect list | effect breathe | auto | max
         cc60 gpu [query|integrated|hybrid|nvidia|reset]

Firmware effects vary by model. `cc60 effect <name>` can be used to test
them; add confirmed modes to firmware_effects in /etc/cc60/cc60d.json.
Maximum fan runs both fans at full speed; `cc60 auto` restores automatic.
Settings applied through the GUI are restored by cc60d at startup.
