#!/usr/bin/env bash
# Tests the runner itself, offline: verdict parsing and summing, script headers, selection, and a whole run against a
# stand-in for sbox-cli. No editor, no lock. Usage: bash Tools/Checks/selftest.sh
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); repo=$(cd "$here/../.." && pwd); cd "$repo" || exit 1
T=$repo/.data_drn/tmp/checks/selftest; rm -rf "$T"; mkdir -p "$T/scripts"; bad=0
ok() { if eval "$2"; then echo "ok   $1"; else echo "FAIL $1"; bad=$((bad+1)); fi; }

# ---- parse and sum ----
cat > "$T/a.log" <<'L'
== U1-01 True in a heading does not count
NOTE U1-02 True in a note does not count
U1-03 True fine
U1-04 True first part | U1-04 False second part
U1-05 False (check did not run: error CS0103)
U1-06 False [fail: real fault] [check did not run: x]
U1-07 False detail (not proven: control failed)
U1-08 LOOK see the shot (True only if it is there)
U1-09.sub True a sub-check
U1-10 name ends the line False
glass True on a pane
printed about U1-11 True mid-line
U1-12 (True only if seen) still nothing
L
awk -v script=a -f "$here/parse.awk" "$T/a.log" > "$T/a.tsv"
{ printf 'DECLARED\tU1-13\ta\n'; cat "$T/a.tsv"; } | awk -f "$here/sum.awk" > "$T/a.rows"
is() { ok "$1 is $2" "grep -q '^$2 $1 ' '$T/a.rows'"; }
is U1-03 PASS; is U1-04 FAIL; is U1-05 NOTRUN; is U1-06 FAIL; is U1-07 NOTRUN; is U1-08 LOOK; is U1-09 PASS; is U1-10 FAIL; is U1-13 NOTRUN
ok "headings, notes and mid-line words give no verdict" "! grep -qE ' U1-(01|02|11|12) ' '$T/a.rows'"
ok "a mid-line verdict is reported as unread" "grep -q '^UNREAD.*mid-line' '$T/a.tsv'"
printf 'UNFINISHED\t-\ta\tscript did not finish\n' | cat - "$T/a.tsv" | awk -f "$here/sum.awk" > "$T/b.rows"
ok "an unfinished script cannot PASS a row" "! grep -q '^PASS' '$T/b.rows' && grep -q '^FAIL U1-04' '$T/b.rows'"

# ---- every script has headers, and declares only rows it mentions ----
for f in Docs/Team/editor-runs/*.sh; do
	n=$(basename "$f" .sh); rows=$(sed -n 's/^# rows: *//p' "$f" | tr -d '\r'); covers=$(sed -n 's/^# covers: *//p' "$f" | tr -d '\r')
	missing=; for r in $rows; do grep -v '^#' "$f" | grep -qE "(^|[^A-Za-z0-9-])$r([^0-9]|$)" || missing="$missing $r"; done
	ok "$n: headers, rows all mentioned$missing" "[ -n '$rows' ] && [ -n '$covers' ] && [ -z '$missing' ]"
	read -ra c <<<"$covers"
	# a cover is a prefix, so it matches as one here as it does for --since and --changed
	ok "$n: covered paths exist" '[ $(git ls-files -co --exclude-standard -- "${c[@]/%/*}" | wc -l) -gt 0 ]'
done
ok "--rows selects the declaring scripts" "bash '$here/Run.sh' --rows U4-19 --list | grep -q '^  ballot '"
ok "--since a ref lists a selection" "bash '$here/Run.sh' --since HEAD --list | grep -q 'scripts selected'"

# ---- a whole run against a stand-in for sbox-cli ----
cat > "$T/cli.sh" <<L
#!/usr/bin/env bash
T='$T'
[ "\$1" = --list ] && { echo '{ "pid": 1234 }'; exit; }
tool=\$4; arg=\$5
case \$tool in
	editor_status) echo '{ "LastCompileSucceeded": true }' ;;
	run_csharp) f=\${arg#*'"path":"'}; f=\${f%'"}'}
		if grep -q SETTLED "\$f"; then echo SETTLED; elif grep -q WAIT-OK "\$f"; then echo WAIT-OK
		elif grep -q REPLY: "\$f"; then sed -n 's/^REPLY://p' "\$f"
		elif grep -q WORKSHOP= "\$f"; then echo 'WORKSHOP=;'
		elif grep -q MENUS= "\$f"; then echo 'MENUS=;'
		elif grep -q VIEW= "\$f"; then echo "VIEW=\$(grep -oE 'var drnW = [0-9]+; var drnH = [0-9]+' "\$f" | tail -1 | grep -oE '[0-9]+' | paste -sd x);"
		elif grep -q 'return "ran"' "\$f"; then echo ran
		else echo 'objects 1'; fi ;;
	# only a PNG header: the runner reads the picture's size from it (1920x1080)
	ui_screenshot) printf '\x89PNG\r\n\x1a\n\0\0\0\x0dIHDR\0\0\x07\x80\0\0\x04\x38' > "\$T/shot.png"; printf '{ "path": "%s" }\n' "\$(cygpath -m "\$T/shot.png")" ;;
	*) echo "\$tool \$arg" >> "\$T/calls.txt" ;;
esac
L
chmod +x "$T/cli.sh"
fake() { # name rows body
	{ echo '#!/usr/bin/env bash'; echo "# rows: $2"; echo "# covers: Tools/Checks/"; echo "source '$here/lib.sh'"
	  echo 'D="$DRN_RUNS/'"$1"'"; mkdir -p "$D"'; printf '%s\n' "$3"; } > "$T/scripts/$1.sh"; }
fake good "U6-901 U6-902" $'con "say \\"hi\\""; cs "REPLY:U6-901 True seen"; shot one; settle 2; wait_for true 2; echo "U6-902 LOOK the shot"'
fake broken "U6-903 U6-904" 'echo "U6-903 True before it died"; exit 7'
out=$(DRN_SCRIPTS="$T/scripts" DRN_OUT="$T/out" DRN_WORK="$T/work" DRN_STATUS=/dev/null DRN_CLI="$T/cli.sh" bash "$here/Run.sh" --pid 1234 2>&1); code=$?
printf '%s\n' "$out" > "$T/run.out"; R=$T/out/last/results.txt
ok "a run with a NOTRUN row exits 3 (got $code)" "[ $code = 3 ]"
ok "one line per row" "[ \$(wc -l < '$R') = 4 ]"
ok "PASS from a snippet reply" "grep -q '^PASS U6-901 good' '$R'"
ok "LOOK row" "grep -q '^LOOK U6-902 good' '$R'"
ok "rows of a script that died are NOTRUN" "grep -q '^NOTRUN U6-903 broken' '$R' && grep -q '^NOTRUN U6-904 broken' '$R'"
ok "the screenshot was copied" "[ -f '$T/out/last/shots/good/one_1920x1080.png' ]"
ok "play was restarted for each script" "[ \$(grep -c '^play_start' '$T/calls.txt') = 2 ]"
ok "only the clean script is remembered" "[ -f '$T/out/state/good.fp' ] && [ ! -f '$T/out/state/broken.fp' ]"
out=$(DRN_SCRIPTS="$T/scripts" DRN_OUT="$T/out" bash "$here/Run.sh" --failed --list)
ok "--failed picks the script that died" "grep -q '^  broken ' <<<\"\$out\" && ! grep -q '^  good ' <<<\"\$out\""

echo; [ $bad = 0 ] && echo "selftest passed" || echo "$bad selftest checks failed (run output: $T/run.out)"
[ $bad = 0 ]
