#!/usr/bin/env bash
# reopen-round.sh PREV NAME: after round PREV, stops play, closes OUR editor only, applies NAME-patches.txt, reopens it,
# runs NAME-list.txt. The new editor process compiles from the files as they are then.
# A refused patch, an editor that did not reopen or did not compile: BATCH FAIL, exit 1, no check runs.
. "$(dirname "${BASH_SOURCE[0]}")/round-common.sh"
prev=$1; NAME=$2
for i in $(seq 1 "${DRN_PREV_TRIES:-240}"); do grep -q "BATCH DONE" "$B/$prev.txt" 2>/dev/null && break; sleep "${DRN_PREV_SLEEP:-8}"; done
grep -q "BATCH DONE" "$B/$prev.txt" 2>/dev/null || fail_round "$NAME" "ROUND $prev never finished"
ed_play_stop; sleep "${DRN_STOP_SLEEP:-4}"
old=$(ed_pid)
out=$(ed_close_ours) || fail_round "$NAME" "EDITOR not closed: $out" "nothing applied"
echo "$out"
apply_patches "$NAME"
ed_open
[ "$(ed_pid)" != "$old" ] || fail_round "$NAME" ${REFUSED[@]+"${REFUSED[@]}"} "EDITOR did not reopen (pid file still says $old)"
[ ${#REFUSED[@]} = 0 ] || fail_round "$NAME" "${REFUSED[@]}" "$APPLIED other patch(es) of this round are in the tree"
out=$(bash "$CHECKS/wait-editor.sh") || fail_round "$NAME" "$out" "$APPLIED patch(es) are in the tree"
echo "$out"
[ -f "$M/$NAME-list.txt" ] || fail_round "$NAME" "MISSING $M/$NAME-list.txt"
exec bash "$CHECKS/batch3.sh" "$NAME" < "$M/$NAME-list.txt"
