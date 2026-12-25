# Source from a Git Bash script, then:  drn_queue <role> [-Exclusive|-Priority|-MemGB 6]
# The slot is given back when the script ends. If the script sets its own EXIT trap, call drn_release in it.
_drn_queue_ps1="$(cygpath -m "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)")/Queue.ps1"

drn_queue() {
    local role=$1; shift
    DRN_SLOT=$(powershell -NoProfile -ExecutionPolicy Bypass -File "$_drn_queue_ps1" -Acquire -Role "$role" -OwnerPid "$(cat /proc/$$/winpid)" "$@") || { DRN_SLOT=; echo "[queue] $role got no slot" >&2; return 1; }
    DRN_SLOT=${DRN_SLOT//$'\r'/}
    [ -n "$DRN_SLOT" ] && export DRN_BUILD_SLOT="$DRN_SLOT"
    trap drn_release EXIT
}

drn_release() {
    [ -n "$DRN_SLOT" ] || return 0
    powershell -NoProfile -ExecutionPolicy Bypass -File "$_drn_queue_ps1" -Release -Id "$DRN_SLOT"
    DRN_SLOT=; unset DRN_BUILD_SLOT
}
