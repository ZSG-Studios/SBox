#!/usr/bin/env bash
# Shared by round.sh, reopen-round.sh, batch3.sh, wait-editor.sh and ready.sh. A round is: apply held patches to the tree,
# wait until the running editor has compiled them, run a list of check scripts, and say BATCH PASS or BATCH FAIL.
# DRN_ROUND_STUB=file replaces the editor functions below (selftest); DRN_ROOT replaces the repository root.
ROOT=${DRN_ROOT:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}
cd "$ROOT" || exit 1
CHECKS=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
M=.data_drn/tmp/main                       # round lists: NAME-patches.txt, NAME-list.txt
B=$ROOT/.data_drn/runs/editor-runs/_batch  # results: NAME.txt, one log per script
mkdir -p "$M" "$B"

ed_pid() { tr -dc 0-9 < "$TEMP/drn-main/r3/editor.pid"; }
ed_call() { DRN_PID=$(ed_pid) timeout "${3:-15}" bash -c '. "$TEMP/drn-main/r3/lib.sh"; call "$0" "$1"' "$1" "$2" 2>&1; }
ed_status() { ed_call editor_status "{}"; }
ed_play_stop() { ed_call play_stop "{}" 60 >/dev/null; }
# The version of the game assembly the editor has loaded: it changes only when a new compile is in.
ed_asm() {
	local f=$ROOT/$M/asm.cs
	printf 'return "ASM=" + typeof( DarkRPNext.DrnDevSession ).Assembly.GetName().Version + ";";\n' > "$f"
	ed_call run_csharp "{\"path\":\"$(cygpath -m "$f")\"}" 30 | grep -oE 'ASM=[0-9.]+' | head -1 | cut -d= -f2
}
# Close only the editor whose command line opens darkrp_next.sbproj and whose PID we recorded.
ed_close_ours() {
	powershell -NoProfile -Command "\$p=Get-CimInstance Win32_Process -Filter 'ProcessId=$(ed_pid)'; if(\$p -and \$p.Name -eq 'sbox-dev.exe' -and \$p.CommandLine -match 'darkrp_next' -and \$p.CommandLine -notmatch 'buildkit'){ \$q=Get-Process -Id $(ed_pid); [void]\$q.CloseMainWindow(); if(-not \$q.WaitForExit(25000)){ Stop-Process -Id $(ed_pid) -Force -Confirm:\$false }; 'closed our editor' } elseif(\$p) { 'NOT OURS, left open'; exit 3 } else { 'our editor was already closed' }"
}
ed_open() { powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$TEMP/drn-main/r3/editor-visible.ps1")" 2>&1 | tail -3; sleep 20; }
ed_ready() { bash "$CHECKS/ready.sh"; }
[ -z "${DRN_ROUND_STUB:-}" ] || . "$DRN_ROUND_STUB"

# fail_round NAME "why" [more lines...]: nothing is checked; the result says so in its first line and in its last.
fail_round() {
	local name=$1 line; shift
	{ for line in "$@"; do echo "$line"; done
	  echo "BATCH FAIL (BATCH DONE $(date +%T)): round stopped before any check ran"; } | tee "$B/$name.txt"
	exit 1
}

# apply_patches NAME: applies NAME-patches.txt. Sets APPLIED (count), REFUSED (lines) and NEEDS_COMPILE (1 when a file the
# editor compiles is touched; *.Server.cs is left out of its client build).
apply_patches() {
	local p why; APPLIED=0; REFUSED=(); NEEDS_COMPILE=
	[ -f "$M/$1-patches.txt" ] || fail_round "$1" "REFUSED $M/$1-patches.txt: no such patch list"
	while IFS= read -r p || [ -n "$p" ]; do
		p=${p%$'\r'}; [ -n "$p" ] || continue
		if git apply "$p" 2> "$M/apply.err"; then
			echo "in $p" | tee -a .data_drn/tmp/rounds.log; APPLIED=$((APPLIED + 1))
			if grep -E '^(\+\+\+|---) ' "$p" | tr -d '\r' | cut -f1 | grep -E '(^|[ /])Code/.*\.(cs|razor)$' | grep -qv '\.Server\.cs$'; then NEEDS_COMPILE=1; fi
		else
			why=$(head -1 "$M/apply.err")
			echo "REFUSED $p: $why" | tee -a .data_drn/tmp/rounds.log; REFUSED+=("REFUSED $p: $why")
		fi
	done < "$M/$1-patches.txt"
}
