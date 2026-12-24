#!/bin/bash
# SPDX-License-Identifier: GPL-2.0-or-later
set -euo pipefail

MODULE="cc60"
PURGE=0
KEEP_DRIVER=0

usage() {
  cat <<'EOF'
Usage: sudo ./uninstall.sh [--purge] [--keep-driver]

  --purge        Also remove /etc/cc60, /var/lib/cc60 and the invoking
                 user's saved GUI presets.
  --keep-driver  Leave the cc60 DKMS module installed.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --purge) PURGE=1 ;;
    --keep-driver) KEEP_DRIVER=1 ;;
    -h|--help) usage; exit 0 ;;
    *) printf 'Unknown option: %s\n' "$1" >&2; usage >&2; exit 2 ;;
  esac
  shift
done

if [[ ${EUID:-$(id -u)} -ne 0 ]]; then
  printf 'Error: run this uninstaller as root: sudo ./uninstall.sh\n' >&2
  exit 1
fi

if command -v systemctl >/dev/null 2>&1; then
  systemctl disable --now cc60d.service 2>/dev/null || true
fi

rm -f \
  /etc/systemd/system/cc60d.service \
  /usr/local/bin/cc60d \
  /usr/local/bin/cc60-gui \
  /usr/local/bin/cc60 \
  /usr/local/share/applications/io.github.cc60.ControlCenter.desktop \
  /usr/local/share/icons/hicolor/scalable/apps/io.github.cc60.ControlCenter.svg
rm -f /usr/local/share/doc/cc60/README.md
rmdir /usr/local/share/doc/cc60 2>/dev/null || true

if command -v systemctl >/dev/null 2>&1; then
  systemctl daemon-reload || true
fi
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/local/share/applications 2>/dev/null || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
  gtk-update-icon-cache -q -t -f /usr/local/share/icons/hicolor 2>/dev/null || true
fi

if [[ "$KEEP_DRIVER" -eq 0 ]]; then
  modprobe -r "$MODULE" 2>/dev/null || true
  if command -v dkms >/dev/null 2>&1; then
    while IFS= read -r version; do
      [[ -n "$version" ]] || continue
      dkms remove -m "$MODULE" -v "$version" --all >/dev/null 2>&1 || \
        printf 'Warning: could not remove DKMS module %s/%s\n' "$MODULE" "$version" >&2
    done < <(dkms status 2>/dev/null | sed -n "s#^${MODULE}/\\([^,]*\\),.*#\\1#p" | sort -u)
  fi
  for source_dir in /usr/src/cc60-*; do
    [[ -e "$source_dir" ]] && rm -rf -- "$source_dir"
  done
  command -v depmod >/dev/null 2>&1 && depmod -a 2>/dev/null || true
else
  printf 'Keeping the cc60 DKMS driver installed.\n'
fi

rmdir /run/cc60 2>/dev/null || true

if [[ "$PURGE" -eq 1 ]]; then
  rm -rf /etc/cc60 /var/lib/cc60 /run/cc60
  if [[ -n "${SUDO_USER:-}" && "${SUDO_USER}" != "root" ]]; then
    user_home="$(getent passwd "$SUDO_USER" | cut -d: -f6 || true)"
    if [[ -n "$user_home" && "$user_home" == /home/* ]]; then
      rm -rf -- "$user_home/.config/cc60-gui"
    fi
  else
    printf 'Saved GUI presets were left in ~/.config/cc60-gui (run as the user via sudo to remove them).\n'
  fi
  printf 'Uninstalled CC60 Control Center, cc60d and its configuration/state.\n'
else
  printf 'Uninstalled CC60 Control Center and cc60d.\n'
  printf 'Kept /etc/cc60/cc60d.json, /var/lib/cc60/state.json and saved GUI presets.\n'
  printf 'Re-run with --purge to remove them as well.\n'
fi
