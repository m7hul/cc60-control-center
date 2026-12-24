#!/bin/bash
# SPDX-License-Identifier: GPL-2.0-or-later
set -euo pipefail
# The driver is part of the complete CC60 stack (daemon, GUI and service).
# Delegate to the top-level installer so the DKMS module version, signing and
# file layout stay consistent.
here="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
exec "$here/../install.sh" "$@"
