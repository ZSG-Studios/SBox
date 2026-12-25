#!/usr/bin/env bash
# closing-round.sh [--list]: runs Docs/Team/editor-runs/closing-round.txt from top to bottom in the running editor, through
# batch3.sh, and ends with one line per check: passed or not, who judges it, and where its pictures are.
# --list only counts the checks and their expected minutes; it touches nothing.
# Results: .data_drn/runs/editor-runs/_batch/closing.txt (and closing-long.txt), then closing-judges.txt.
. "$(dirname "${BASH_SOURCE[0]}")/round-common.sh"
LIST=$ROOT/Docs/Team/editor-runs/closing-round.txt
rows=$(tr -d '\r' < "$LIST" | grep -vE '^#|^ *$')
trim(){ sed -E 's/^ +//; s/ +$//'; }
runs(){ cut -d'|' -f1 | sed 's/(look only)//' | trim; }
echo "$(wc -l <<<"$rows") checks, $(cut -d' ' -f1 <<<"$rows" | sort -u | wc -l) scripts, about $(awk -F'|' '{ s += $2 } END { printf "%d", s / 60 + 0.5 }' <<<"$rows") minutes"
missing=0
while read -r f _; do [ -f "Docs/Team/editor-runs/$f.sh" ] || { echo "MISSING $f"; missing=1; }; done < <(runs <<<"$rows")
[ $missing = 0 ] || exit 1
[ "${1:-}" != --list ] || exit 0

# Checks over five minutes run last, with a limit of their own, so a hung short one cannot hold the round for long.
short=$(awk -F'|' '$2 <= 300' <<<"$rows"); long=$(awk -F'|' '$2 > 300' <<<"$rows")
DRN_SCRIPT_LIMIT=420 bash "$CHECKS/batch3.sh" closing <<<"$(runs <<<"$short")"
if [ -n "$long" ] && ! grep -qE 'EDITOR NOT|before any check ran' "$B/closing.txt"; then DRN_SCRIPT_LIMIT=1800 bash "$CHECKS/batch3.sh" closing-long <<<"$(runs <<<"$long")"; else : > "$B/closing-long.txt"; fi

# batch3 fails a script without a True and counts full-screen's "0 DISTURBED lines" as one, so the logs are read again here.
bad=0
while IFS='|' read -r what _ judge look; do
	cmd=$(runs <<<"$what"); read -r f a <<<"$cmd"; n=$f${a:+-${a// /_}}; log=$B/$n.log
	line=$(cat "$B/closing.txt" "$B/closing-long.txt" | grep -F " $n exit=" | tail -1)
	if [ -z "$line" ]; then said="NOT RUN"
	else
		said=ok; why=
		[[ $line == *" exit=0 "* ]] || why="$why exit"
		[[ $line == *" false=0 "* ]] || why="$why $(grep -cE ' False|STOP' "$log")-false"
		[[ $line == *" no-picture=0 "* ]] || why="$why no-picture"
		[[ $line == *" wrong-size=0 "* ]] || why="$why wrong-size"
		! grep -qE '^DISTURBED|NOTRUN' "$log" || why="$why disturbed"
		[[ $line != *" true=0 "* || $what == *"(look only)"* ]] || why="$why nothing-checked"
		[ -z "$why" ] || said="FAIL:$why"
	fi
	[ "$said" = ok ] || bad=$((bad + 1))
	d=$(grep -m1 -oE '(D=|shots in ).*' "$log" 2>/dev/null | sed -E 's/^(D=|shots in )//'); [ "$f" != full-screen ] || d=$ROOT/.data_drn/runs/editor-runs/full-screen
	echo "$said | $cmd | judge: $(trim <<<"$judge") | $(trim <<<"$look") | ${d:-no pictures}"
done <<<"$rows" > "$B/closing-judges.txt"
cat "$B/closing-judges.txt"
echo "CLOSING ROUND DONE $(date +%T): $bad of $(wc -l <<<"$rows") checks need a look at their log. A pass still needs its pictures judged."
[ $bad = 0 ]
