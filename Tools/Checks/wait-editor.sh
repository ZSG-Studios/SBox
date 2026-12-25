#!/usr/bin/env bash
# wait-editor.sh [VERSION_BEFORE]: waits (max 5 min) until our editor answers, has stopped compiling and its last compile
# succeeded with 0 errors. With VERSION_BEFORE it also waits for a different game assembly version: proof that a compile
# that started after that reading is in. None within the limit is a failure.
. "$(dirname "${BASH_SOURCE[0]}")/round-common.sh"
before=${1:-}; asm=
for i in $(seq 1 "${DRN_WAIT_TRIES:-30}"); do
	s=$(ed_status)
	if [[ $s == *'"LastCompileErrors": 0'* && $s == *'"LastCompileSucceeded": true'* && $s != *'"IsCompiling": true'* ]]; then
		[ -z "$before" ] && { echo "EDITOR OK pid $(ed_pid) $(date +%T)"; exit 0; }
		asm=$(ed_asm)
		[ -n "$asm" ] && [ "$asm" != "$before" ] && { echo "EDITOR OK pid $(ed_pid) new compile $before -> $asm $(date +%T)"; exit 0; }
	fi
	sleep "${DRN_WAIT_SLEEP:-8}"
done
if [ -n "$before" ] && [[ $s == *'"LastCompileErrors": 0'* ]]; then echo "EDITOR NOT OK no new compile after the apply (assembly still ${asm:-$before})"
else echo "EDITOR NOT OK pid $(ed_pid): $(tr -d '\r\n' <<<"${s:0:400}")"; fi
exit 1
