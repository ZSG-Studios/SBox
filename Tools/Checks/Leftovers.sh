#!/usr/bin/env bash
# One line per piece of work that is not in the main code; exit 1 if there is any. Read only.
# Usage: Tools/Checks/Leftovers.sh [repo root]
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="${1:-$here/../..}"
exec powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -m "$here/Leftovers.ps1")" -Root "$(cygpath -m "$root")"
