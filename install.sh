#!/bin/bash
# SPDX-License-Identifier: GPL-2.0-or-later
set -euo pipefail

ROOT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
DESTDIR="${DESTDIR:-}"
KERNEL="$(uname -r)"
MODULE="cc60"
VERSION="0.2"

say() { printf '%s\n' "$*"; }
die() { printf 'Error: %s\n' "$*" >&2; exit 1; }

if [[ -z "$DESTDIR" && ${EUID:-$(id -u)} -ne 0 ]]; then
  die "run this installer as root: sudo ./install.sh"
fi

# Application, service and documentation files.
install -d -m 0755 \
  "${DESTDIR}/usr/local/bin" \
  "${DESTDIR}/usr/local/share/applications" \
  "${DESTDIR}/usr/local/share/icons/hicolor/scalable/apps" \
  "${DESTDIR}/usr/local/share/doc/cc60" \
  "${DESTDIR}/etc/cc60" \
  "${DESTDIR}/etc/systemd/system"
install -d -m 0700 "${DESTDIR}/var/lib/cc60"

install -m 0755 "$ROOT_DIR/cc60d" "${DESTDIR}/usr/local/bin/cc60d"
install -m 0755 "$ROOT_DIR/cc60-gui" "${DESTDIR}/usr/local/bin/cc60-gui"
install -m 0755 "$ROOT_DIR/cc60-linux/cc60" "${DESTDIR}/usr/local/bin/cc60"
install -m 0644 "$ROOT_DIR/io.github.cc60.ControlCenter.desktop" \
  "${DESTDIR}/usr/local/share/applications/io.github.cc60.ControlCenter.desktop"
install -m 0644 "$ROOT_DIR/io.github.cc60.ControlCenter.svg" \
  "${DESTDIR}/usr/local/share/icons/hicolor/scalable/apps/io.github.cc60.ControlCenter.svg"
install -m 0644 "$ROOT_DIR/README.md" \
  "${DESTDIR}/usr/local/share/doc/cc60/README.md"
install -m 0644 "$ROOT_DIR/cc60d.service" \
  "${DESTDIR}/etc/systemd/system/cc60d.service"

if [[ -e "${DESTDIR}/etc/cc60/cc60d.json" ]]; then
  say "Keeping existing /etc/cc60/cc60d.json"
else
  install -m 0644 "$ROOT_DIR/cc60d.json" "${DESTDIR}/etc/cc60/cc60d.json"
fi

if [[ -n "$DESTDIR" ]]; then
  install -d -m 0755 "${DESTDIR}/usr/src/${MODULE}-${VERSION}"
  install -m 0644 "$ROOT_DIR/cc60-linux/cc60.c" \
    "$ROOT_DIR/cc60-linux/Makefile" "$ROOT_DIR/cc60-linux/dkms.conf" \
    "$ROOT_DIR/cc60-linux/README.txt" \
    "${DESTDIR}/usr/src/${MODULE}-${VERSION}/"
  say "Staged installation under $DESTDIR (driver and service activation skipped)."
  exit 0
fi

# Host and dependency checks.
if ! compgen -G '/sys/bus/acpi/devices/CLV0001*' >/dev/null; then
  die "no CLV0001 ACPI device found; this software is for the Acer Aspire A715-79G / Clevo CLV0001"
fi
for tool in dkms gcc make /usr/bin/python3; do
  command -v "$tool" >/dev/null 2>&1 || \
    die "missing required tool '$tool' (install: sudo dnf install dkms gcc make python3-gobject gtk4 libadwaita kernel-devel-$KERNEL)"
done
[[ -d "/lib/modules/$KERNEL/build" ]] || \
  die "kernel headers are missing; install: sudo dnf install kernel-devel-$KERNEL"

if ! /usr/bin/python3 -I - <<'PY'
import gi
gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
from gi.repository import Gtk, Adw  # noqa: F401
PY
then
  die "GTK4/libadwaita Python bindings are missing; install: sudo dnf install python3-gobject gtk4 libadwaita"
fi

if ! command -v envycontrol >/dev/null 2>&1; then
  say "Note: envycontrol was not found; graphics mode switching will be unavailable."
fi

# Install the driver from a space-free DKMS tree and sign it through DKMS.
say "Installing cc60 driver $VERSION with DKMS for kernel $KERNEL..."
if lsmod | awk '$1 == "cc60" { found = 1 } END { exit !found }'; then
  modprobe -r cc60 || die "could not unload the running cc60 module; close apps using it or reboot and run the installer again"
fi
if dkms status -m "$MODULE" -v "$VERSION" 2>/dev/null | grep -q .; then
  dkms remove -m "$MODULE" -v "$VERSION" --all
fi
rm -rf "/usr/src/${MODULE}-${VERSION}"
install -d -m 0755 "/usr/src/${MODULE}-${VERSION}"
install -m 0644 "$ROOT_DIR/cc60-linux/cc60.c" \
  "$ROOT_DIR/cc60-linux/Makefile" "$ROOT_DIR/cc60-linux/dkms.conf" \
  "$ROOT_DIR/cc60-linux/README.txt" \
  "/usr/src/${MODULE}-${VERSION}/"

dkms install "${MODULE}/${VERSION}" -k "$KERNEL"
depmod -a "$KERNEL"

driver_loaded=1
if modprobe cc60; then
  say "Loaded cc60 $(cat /sys/module/cc60/version 2>/dev/null || echo "$VERSION")."
else
  driver_loaded=0
  say "Warning: cc60 was built and installed, but did not load."
fi

if [[ "$driver_loaded" -eq 0 ]]; then
  say "Secure Boot is probably blocking the module. Enroll DKMS's signing key:"
  say "  sudo mokutil --import /var/lib/dkms/mok.pub"
  say "Then reboot, choose Enroll MOK, and the service will bind to the device automatically."
fi

# Refresh desktop/SELinux metadata before starting the service.
if command -v restorecon >/dev/null 2>&1; then
  restorecon -F \
    /usr/local/bin/cc60d \
    /usr/local/bin/cc60-gui \
    /usr/local/bin/cc60 \
    /usr/local/share/applications/io.github.cc60.ControlCenter.desktop \
    /usr/local/share/icons/hicolor/scalable/apps/io.github.cc60.ControlCenter.svg \
    /etc/systemd/system/cc60d.service \
    /etc/cc60/cc60d.json 2>/dev/null || true
fi
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/local/share/applications 2>/dev/null || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
  gtk-update-icon-cache -q -t -f /usr/local/share/icons/hicolor 2>/dev/null || true
fi

# Enable and start the root service.
if ! command -v systemctl >/dev/null 2>&1; then
  die "systemctl is unavailable; cannot start cc60d.service"
fi
systemctl daemon-reload
systemctl enable cc60d.service >/dev/null
if ! systemctl restart cc60d.service; then
  systemctl status cc60d.service --no-pager || true
  die "cc60d.service failed to start; inspect: journalctl -u cc60d -n 50"
fi

socket_ready=0
for _ in {1..30}; do
  if systemctl is-active --quiet cc60d.service && [[ -S /run/cc60/cc60.sock ]]; then
    socket_ready=1
    break
  fi
  sleep 0.5
done
if [[ "$socket_ready" -ne 1 ]]; then
  systemctl status cc60d.service --no-pager || true
  die "cc60d did not create /run/cc60/cc60.sock; inspect: journalctl -u cc60d -n 50"
fi

socket_group="$(stat -c '%G' /run/cc60/cc60.sock 2>/dev/null || true)"
if [[ "$socket_group" == "wheel" ]]; then
  say "cc60d is running; /run/cc60/cc60.sock is root:wheel (0660)."
else
  say "Warning: socket group is '$socket_group' instead of 'wheel'; add the group and restart cc60d."
fi

if [[ "$driver_loaded" -eq 1 ]]; then
  say "Driver: /sys/bus/platform/drivers/cc60 (version $(cat /sys/module/cc60/version 2>/dev/null || echo unknown))"
fi
say ""
say "Installed. Launch 'CC60 Control Center' from the app grid, or run: cc60-gui"
say "CLI diagnostic: cc60 status | cc60 effect list"
say "Service log: journalctl -u cc60d -n 50"
