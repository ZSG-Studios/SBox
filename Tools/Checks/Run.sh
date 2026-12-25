#!/usr/bin/env bash
# Runs the editor check scripts in Docs/Team/editor-runs. See Tools/Checks/README.md.
#   bash Tools/Checks/Run.sh [options] [script ...]        for a change name its script; no selection means every script (release only)
usage() { sed -n '2,3p' "$0"; cat <<'EOF'
  --changed      scripts whose own file or covered files differ from their last clean run
  --since REF    scripts covering files that differ from git REF (uncommitted and new files included)
  --rows A,B     scripts that declare these rows
  --failed       scripts that had a FAIL or NOTRUN last time
  --list         print the selection and stop
  --dry          offline: run each script against stubs and compile every C# block; no editor
  --pid N        drive this editor instead of opening one
  --no-fresh     do not restart play before each script
EOF
}
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); repo=$(cd "$here/../.." && pwd); cd "$repo" || exit 1
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Warn-Lock.ps1
scripts_dir=${DRN_SCRIPTS:-Docs/Team/editor-runs}
W=${DRN_WORK:-$repo/.data_drn/tmp/checks}; runs=${DRN_OUT:-$repo/.data_drn/runs/checks}; OUT=$runs/last; STATE=$runs/state
# A change here can move any screen, so it selects every script.
SHARED=(Code/Roleplay/Core/ Code/Roleplay/Client/Interface/Theme/ 'Code/Roleplay/Client/DrnMenu*' Localization/ Tools/Checks/lib.sh Tools/Multiplayer/Input/Drive.cs)

changed=; failed=; list=; dry=; fresh=1; since=; rows=; pid=; named=()
while [ $# -gt 0 ]; do
	case $1 in
		--changed) changed=1 ;; --failed) failed=1 ;; --list) list=1 ;; --dry) dry=1 ;; --no-fresh) fresh= ;;
		--since) since=$2; shift ;; --rows) rows=$2; shift ;; --pid) pid=$2; shift ;;
		-h|--help) usage; exit 0 ;;
		-*) echo "Unknown option $1"; usage; exit 2 ;;
		*) named+=("$(basename "$1" .sh)") ;;
	esac; shift
done

header() { sed -n "s/^# $2: *//p" "$scripts_dir/$1.sh" | tr -d '\r' | tr '\n' ' '; }
all=(); for f in "$scripts_dir"/*.sh; do grep -q "^# manual:" "$f" || all+=("$(basename "$f" .sh)"); done

# ---- selection ----
matches() { local f=$1 p; shift; for p in "$@"; do [[ $f == $p* ]] && return 0; done; return 1; }
fingerprint() { local -a c; read -ra c <<<"$(header "$1" covers)"
	git ls-files -z -co --exclude-standard -- "$scripts_dir/$1.sh" "${SHARED[@]/%/*}" "${c[@]/%/*}" | sort -z | xargs -0 sha1sum 2>/dev/null | sha1sum | cut -c1-40; }
declare -A why
pick() { why[$1]="${why[$1]:+${why[$1]}; }$2"; }
for n in "${named[@]}"; do
	[ -f "$scripts_dir/$n.sh" ] || { echo "No script $scripts_dir/$n.sh"; exit 2; }
	if grep -q "^# manual:" "$scripts_dir/$n.sh"; then echo "$n is run by hand, not by this runner: see its header"; else pick "$n" named; fi
done
if [ -n "$rows" ]; then
	for r in ${rows//,/ }; do hit=; for n in "${all[@]}"; do [[ " $(header "$n" rows) " == *" $r "* ]] && { pick "$n" "row $r"; hit=1; }; done
		[ -n "$hit" ] || echo "No script declares row $r"; done
fi
if [ -n "$since" ]; then
	git rev-parse -q --verify "$since^{commit}" >/dev/null || { echo "Not a git ref: $since"; exit 2; }
	files=$( { git diff --name-only "$since"; git ls-files --others --exclude-standard; } | sort -u)
	uncovered=0
	# headers once: reading them per changed file starts thousands of processes and takes many minutes on Windows
	declare -A cov; for n in "${all[@]}"; do cov[$n]=$(header "$n" covers); done
	while IFS= read -r f; do
		[ -n "$f" ] || continue
		if matches "$f" "${SHARED[@]}"; then for n in "${all[@]}"; do [ -n "${why[$n]:-}" ] || pick "$n" "shared file $f"; done; continue; fi
		hit=
		for n in "${all[@]}"; do
			if [ "$f" = "$scripts_dir/$n.sh" ]; then pick "$n" "script changed"; hit=1; continue; fi
			read -ra c <<<"${cov[$n]}"
			matches "$f" "${c[@]}" && { [[ ${why[$n]:-} == *files* ]] || pick "$n" "files, e.g. $f"; hit=1; }
		done
		if [ -z "$hit" ] && [[ $f == Code/* ]]; then echo "No script covers $f"; uncovered=$((uncovered+1)); fi
	done <<<"$files"
	[ $uncovered = 0 ] || echo "$uncovered changed code files have no check script"
fi
if [ -n "$changed" ]; then
	for n in "${all[@]}"; do [ "$(fingerprint "$n")" = "$(cat "$STATE/$n.fp" 2>/dev/null)" ] || pick "$n" "changed since its last clean run"; done
fi
if [ -n "$failed" ]; then
	for n in "${all[@]}"; do grep -qE '^(FAIL|NOTRUN)' "$STATE/$n.rows" 2>/dev/null && pick "$n" "failed or did not run last time"; done
fi
selected=()
if [ ${#named[@]} = 0 ] && [ -z "$rows$since$changed$failed" ]; then selected=("${all[@]}")
else for n in "${all[@]}"; do [ -n "${why[$n]:-}" ] && selected+=("$n"); done; fi
echo "${#selected[@]} of ${#all[@]} scripts selected"
[ -z "$list" ] || { for n in "${selected[@]}"; do echo "  $n  ${why[$n]:-all}"; done; exit 0; }
[ ${#selected[@]} != 0 ] || exit 0

# ---- dry run ----
if [ -n "$dry" ]; then
	dryw=$W/dry; build=$repo/.data_drn/build/checks; dlls=${DRN_GAMEDLL:-$build/gamedll}
	export FACEPUNCH_ENGINE=${DRN_ENGINE:-$HOME/Documents/Codex/2026-12-21/gr/outputs/sbox/game}
	export MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false DOTNET_CLI_USE_MSBUILD_SERVER=0
	dotnet=$HOME/.dotnet/dotnet.exe; if [ -x "$dotnet" ]; then export DOTNET_ROOT="$HOME/.dotnet"; else dotnet=dotnet; fi
	mkdir -p "$build" "$dryw"
	"$dotnet" build "$(cygpath -m "$here/SnipCheck/SnipCheck.csproj")" --artifacts-path "$(cygpath -m "$build/harness")" -p:SboxGame="$(cygpath -m "$FACEPUNCH_ENGINE")" > "$build/harness.log" 2>&1 || { tail -20 "$build/harness.log"; exit 2; }
	snip=$(find "$build/harness/bin" -name SnipCheck.dll | head -1)
	newer=$(find Code -newer "$(ls "$dlls"/*.gamedll 2>/dev/null | head -1)" \( -name '*.cs' -o -name '*.razor' \) -print -quit 2>/dev/null)
	if ! ls "$dlls"/*.gamedll >/dev/null 2>&1 || [ -n "$newer" ]; then
		# A slot in the build queue (Tools/Build), never the lock file by hand. With an older build to fall back on, wait a minute only.
		wait=(); ! ls "$dlls"/*.gamedll >/dev/null 2>&1 || wait=(-WaitMinutes 1)
		. "$repo/Tools/Build/queue.sh"
		# drn_queue can report success with no slot (its pipeline hides the failure), so require the slot itself.
		if drn_queue checks "${wait[@]}" 2> "$build/queue.log" && [ -n "${DRN_BUILD_SLOT:-}" ]; then
			"$dotnet" "$(cygpath -m "$snip")" build "$(cygpath -m "$build/gamedll")"; code=$?; drn_release
			[ $code = 0 ] || exit 2; dlls=$build/gamedll
		elif ls "$dlls"/*.gamedll >/dev/null 2>&1; then stale=1; echo "WARNING: no build slot ($(tail -1 "$build/queue.log" | tr -d '\r')); compiling snippets against an older build of Code/"
		else echo "No build slot and there is no build of Code/ to compile against (see $build/queue.log)"; exit 2; fi
	fi
	bad=0; old=0
	for n in "${selected[@]}"; do
		f=$scripts_dir/$n.sh; o=$dryw/$n; rm -rf "$o"; mkdir -p "$o/snips"; note=
		bash -n "$f" || note="syntax error"
		[ -n "$(header "$n" rows)" ] || note="${note:+$note; }no rows header"
		if [ -z "$note" ]; then
			DRN_DRY="$o/snips" DRN_RUNS="$o/shots" timeout 300 bash "$f" > "$o/out.log" 2>&1 || note="exit $?"
			! grep -q "^SETUP False dry run" "$o/out.log" || note="${note:+$note; }a snippet was not written"
			"$dotnet" "$(cygpath -m "$snip")" check "$(cygpath -m "$dlls")" "$(cygpath -m "$o/snips")" > "$o/compile.log" 2>&1 || note="${note:+$note; }compile failed, see $o/compile.log"
		fi
		[ -z "$note" ] || bad=$((bad+1))
		# Against an older build a clean compile proves nothing about the code as it is now.
		word=OK; [ -z "${stale:-}" ] || { word=NOTRUN; old=$((old+1)); }; [ -z "$note" ] || word=BAD
		echo "DRY $word $n: $(grep '^snippets:' "$o/compile.log" 2>/dev/null | cut -d' ' -f2) C# blocks${note:+ ($note)}"
	done
	echo "$bad of ${#selected[@]} scripts have problems${stale:+, $old not proven (older build)}"; [ $((bad+old)) = 0 ]; exit
fi

# ---- live run ----
export DRN_WORK=$W
mkdir -p "$W" "$STATE"; rm -rf "$OUT"; mkdir -p "$OUT/logs" "$OUT/shots"
if [ -z "$pid" ]; then
	out=$(powershell -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$here/Editor.ps1")" -PidFile "$(cygpath -w "$W/editor.pid")" | tr -d '\r'); echo "$out"
	pid=$(sed -n 's/^PID //p' <<<"$out"); [ -n "$pid" ] || exit 2
fi
export DRN_PID=$pid DRN_RUNS=$OUT/shots
source "$here/lib.sh"
alive() { "$CLI" --list 2>/dev/null | grep -qE "\"pid\": *$pid\b"; }
alive || { echo "Editor $pid is not listed by sbox-cli"; exit 2; }
# ready SECONDS EXPR: like wait_for, but keeps asking while the editor cannot yet run a snippet.
ready() { local end=$((SECONDS + $1)); while [ $SECONDS -lt $end ]; do wait_for "$2" 5 >/dev/null && return 0; command sleep 1; done; return 1; }
ready 180 'true' || { echo "The editor does not run snippets; stopping"; exit 2; }
status=$(call editor_status); printf '%s\n' "$status" > "$OUT/editor_status.txt"
grep -qE '"LastCompileSucceeded": *false' <<<"$status" && { echo "The editor's last compile failed (see $OUT/editor_status.txt); stopping"; exit 2; }

fresh_play() {
	call play_stop >/dev/null; ready 60 '!Game.IsPlaying' || return 1
	con "rp_dev_session 1"; call play_start >/dev/null
	ready 180 'Game.IsPlaying && Player.FindLocalPlayer() is { } p && p.IsValid() && p.Health > 0' || return 1
	drn_no_workshop || exit 2 # nothing run with a Workshop addon mounted counts: stop the whole run
	# a run stopped from outside can leave a preview behind
	con "rp_dev_look reset"; con "rp_dev_page_state clear"; con "rp_dev_viewport 1920 1080"
	# the map's own objects are built after the player spawns: wait until their number holds for 3 s
	cs 'var last = -1; var same = 0; for ( var i = 0; i < 80 && same < 6; i++ ) { await Task.Delay( 500 ); var n = Game.ActiveScene.GetAllObjects( true ).Count(); same = n == last ? same + 1 : 0; last = n; } return "objects " + last;' >/dev/null
	settle 10
}
tidy() { local c; for c in "rp_dev_viewport 0" "rp_dev_look reset" "rp_dev_page_state clear" "rp_dev_staff_access 0"; do con "$c"; done; }

: > "$OUT/checks.tsv"; : > "$OUT/summary.tsv"; dead=; started=$SECONDS
for n in "${selected[@]}"; do
	t=$SECONDS; why_not=
	f=$scripts_dir/$n.sh; before=$(sha1sum < "$f"); print=$(fingerprint "$n")
	log=$OUT/logs/$n.log; : > "$log"
	if [ -n "$dead" ] || ! alive; then dead=1; why_not="the editor was gone"
	elif [ -n "$fresh" ] && ! fresh_play; then why_not="play did not start"
	else
		[ -n "$fresh" ] || tidy
		closed=$(drn_close_menus); [ -z "$closed" ] || echo "$n: $closed" | tee -a "$OUT/summary.tsv"
		timeout 1500 bash "$f" > "$log" 2>&1; code=$?
		[ $code = 0 ] || why_not="script did not finish (exit $code)"
		[ "$(sha1sum < "$f")" = "$before" ] || why_not="the script was edited while it ran"
	fi
	{ for r in $(header "$n" rows); do printf 'DECLARED\t%s\t%s\n' "$r" "$n"; done
	  [ -z "$why_not" ] || printf 'UNFINISHED\t-\t%s\t%s\n' "$n" "$why_not"
	  awk -v script="$n" -f "$here/parse.awk" "$log"; } > "$OUT/one.tsv"
	cat "$OUT/one.tsv" >> "$OUT/checks.tsv"
	awk -f "$here/sum.awk" "$OUT/one.tsv" | sort -k2,2V > "$STATE/$n.rows"
	# Only a clean run is remembered, so --changed picks up anything else again.
	if [ -z "$why_not" ] && ! grep -qE '^(FAIL|NOTRUN)' "$STATE/$n.rows"; then echo "$print" > "$STATE/$n.fp"; else rm -f "$STATE/$n.fp"; fi
	echo "$n: PASS $(grep -c '^PASS' "$STATE/$n.rows") FAIL $(grep -c '^FAIL' "$STATE/$n.rows") LOOK $(grep -c '^LOOK' "$STATE/$n.rows") NOTRUN $(grep -c '^NOTRUN' "$STATE/$n.rows"), $((SECONDS - t)) s${why_not:+, $why_not}" | tee -a "$OUT/summary.tsv"
done
[ -n "$dead" ] || tidy
rm -f "$OUT/one.tsv"

# A full run also names the rows Status.md expects an editor run to settle that no script declares.
if [ ${#selected[@]} = ${#all[@]} ]; then
	have=" $(for n in "${all[@]}"; do header "$n" rows; done) "
	for r in $(grep -F '| An editor run (one player) |' "${DRN_STATUS:-Docs/Team/Status.md}" | head -1 | cut -d'|' -f4); do
		[[ $r =~ ^(H2|U[1-6]|[BDRCPL])-[0-9]+$ ]] && [[ $have != *" $r "* ]] && printf 'DECLARED\t%s\tnone\n' "$r" >> "$OUT/checks.tsv"
	done
fi
awk -f "$here/sum.awk" "$OUT/checks.tsv" | sort -k2,2V > "$OUT/results.txt"
grep '^UNREAD' "$OUT/checks.tsv" | cut -f3,4 > "$OUT/unread.txt"
echo
grep -E '^(FAIL|NOTRUN)' "$OUT/results.txt" | cut -c1-220
echo
echo "Rows: PASS $(grep -c '^PASS' "$OUT/results.txt") FAIL $(grep -c '^FAIL' "$OUT/results.txt") LOOK $(grep -c '^LOOK' "$OUT/results.txt") NOTRUN $(grep -c '^NOTRUN' "$OUT/results.txt") in $((SECONDS - started)) s"
echo "One line per row: $OUT/results.txt"
echo "Diagnostics: $OUT/logs/, every check in $OUT/checks.tsv, unreadable check lines ($(wc -l < "$OUT/unread.txt")) in $OUT/unread.txt, shots in $OUT/shots/"
grep -q '^FAIL' "$OUT/results.txt" && exit 1
grep -q '^NOTRUN' "$OUT/results.txt" && exit 3
exit 0
