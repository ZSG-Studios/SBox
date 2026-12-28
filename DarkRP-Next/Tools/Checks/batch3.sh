#!/usr/bin/env bash
# batch3.sh NAME < lines of "script args". Runs them one after another in the running editor, a log per line, and ends with
# BATCH PASS or BATCH FAIL and the counts (the line also says BATCH DONE, which waiting rounds look for). Exit 1 on FAIL.
. "$(dirname "${BASH_SOURCE[0]}")/round-common.sh"
NAME=$1; S=$B/$NAME.txt
mapfile -t list
: > "$S"
out=$(ed_ready 2>&1) || fail_round "$NAME" "EDITOR NOT READY: $(tail -1 <<<"$out")"
printf '%s\n' "$out" > "$B/ready.log"

# A picture whose name states a size must have that size (PNG header).
wrong_sized() {
	local f name want got n=0
	while IFS= read -r f; do
		name=${f##*/}; want=$(grep -oE '[0-9]{3,4}x[0-9]{3,4}' <<<"$name" | tail -1); [ -n "$want" ] || continue
		got=$(od -An -tu1 -j16 -N8 "$f" | awk '{ for (i = 1; i <= NF; i++) b[++c] = $i } END { if (c == 8) printf "%dx%d", b[3] * 256 + b[4], b[7] * 256 + b[8] }')
		[ "$got" = "$want" ] || { n=$((n + 1)); echo "WRONG SIZE $f is ${got:-unreadable}" >> "$S"; }
	done < <(find "$ROOT/.data_drn/runs/editor-runs" -name '*.png' -newer "$1" 2>/dev/null)
	return $n
}

scripts=0; bad_exit=0; true0=0; false_n=0; nopic=0; wrong=0; disturbed=0; missing=0; stopped=0; total=0
mark=$B/$NAME.start; : > "$mark"
for i in "${!list[@]}"; do
	line=${list[$i]%$'\r'}; read -r f a <<<"$line"; [ -n "$f" ] || continue
	total=$((total + 1))
	[ $stopped = 0 ] || continue
	p=Docs/Team/editor-runs/$f.sh; [ -f "$p" ] || p=.data_drn/tmp/adminlogging/$f.sh
	[ -f "$p" ] || { echo "MISSING $f" >> "$S"; missing=$((missing + 1)); continue; }
	n=$f${a:+-${a// /_}}; log=$B/$n.log; t=$SECONDS
	DRN_PID=$(ed_pid) timeout "${DRN_SCRIPT_LIMIT:-170}" bash "$p" $a > "$log" 2>&1 < /dev/null; c=$?
	tr=$(grep -c ' True' "$log"); fa=$(grep -cE ' False|STOP' "$log")
	ws=$(grep -cE 'VIEW False|SETUP False view|the size set is' "$log"); np=$(grep -E 'SETUP False shot|no shot' "$log" | grep -vc 'the size set is'); di=$(grep -c 'DISTURBED' "$log")
	echo "$(date +%T) $n exit=$c $((SECONDS - t))s true=$tr false=$fa no-picture=$np wrong-size=$ws disturbed=$di" >> "$S"
	scripts=$((scripts + 1)); [ $c = 0 ] || bad_exit=$((bad_exit + 1)); [ "$tr" != 0 ] || true0=$((true0 + 1))
	false_n=$((false_n + fa)); nopic=$((nopic + np)); wrong=$((wrong + ws)); disturbed=$((disturbed + di))
	s=$(ed_status); [[ $s == *'"IsPlaying": true'* ]] || { s=$(ed_status); [[ $s == *'"IsPlaying": true'* ]] || { echo "$(date +%T) EDITOR NOT PLAYING after $n: $(tr -d '\r\n' <<<"${s:0:150}")" >> "$S"; stopped=1; }; }
done
wrong_sized "$mark"; wrong=$((wrong + $?)); rm -f "$mark"
notrun=$((total - scripts - missing))
verdict=PASS
[ $scripts -gt 0 ] && [ $((bad_exit + true0 + false_n + nopic + wrong + disturbed + missing + notrun + stopped)) = 0 ] || verdict=FAIL
echo "BATCH $verdict (BATCH DONE $(date +%T)): scripts=$scripts exit-not-0=$bad_exit true0=$true0 false=$false_n no-picture=$nopic wrong-size=$wrong disturbed=$disturbed missing-script=$missing not-run=$notrun" >> "$S"
cat "$S"
[ $verdict = PASS ]
