#!/usr/bin/env bash
# round.sh PREV NAME: waits for round PREV, stops play, applies NAME-patches.txt, waits until the editor has compiled them,
# runs NAME-list.txt. Both files are read only when PREV is done, so they can be added to until then.
# A refused patch, a failed or missing compile: BATCH FAIL, exit 1, no check runs.
. "$(dirname "${BASH_SOURCE[0]}")/round-common.sh"
prev=$1; NAME=$2
for i in $(seq 1 "${DRN_PREV_TRIES:-240}"); do grep -q "BATCH DONE" "$B/$prev.txt" 2>/dev/null && break; sleep "${DRN_PREV_SLEEP:-10}"; done
grep -q "BATCH DONE" "$B/$prev.txt" 2>/dev/null || fail_round "$NAME" "ROUND $prev never finished"
playing() { [[ $(ed_status) != *'"IsPlaying": false'* ]]; }
for t in 1 2 3 4 5 6; do ed_play_stop; sleep "${DRN_STOP_SLEEP:-5}"; playing || break; sleep "${DRN_STOP_SLEEP:-10}"; done
! playing || fail_round "$NAME" "PLAY did not stop, nothing applied"
out=$(bash "$CHECKS/wait-editor.sh") || fail_round "$NAME" "$out" "nothing applied"
before=$(ed_asm); [ -n "$before" ] || fail_round "$NAME" "EDITOR assembly version could not be read, nothing applied"
apply_patches "$NAME"
[ ${#REFUSED[@]} = 0 ] || fail_round "$NAME" "${REFUSED[@]}" "$APPLIED other patch(es) of this round are in the tree"
[ -n "$NEEDS_COMPILE" ] || before=
out=$(bash "$CHECKS/wait-editor.sh" "$before") || fail_round "$NAME" "$out" "$APPLIED patch(es) are in the tree"
echo "$out"
[ -f "$M/$NAME-list.txt" ] || fail_round "$NAME" "MISSING $M/$NAME-list.txt"
exec bash "$CHECKS/batch3.sh" "$NAME" < "$M/$NAME-list.txt"
