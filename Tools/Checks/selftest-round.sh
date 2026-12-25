#!/usr/bin/env bash
# Made-up failures for round.sh, reopen-round.sh, batch3.sh and wait-editor.sh, against a stand-in editor in a throwaway
# repository. No real editor is touched.
here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); repo=$(cd "$here/../.." && pwd)
S=$repo/.data_drn/test/script-review/round; rm -rf "$S"; mkdir -p "$S/repo" || exit 2; cd "$S/repo" || exit 2
git init -q -b main . && git config user.email t@example.invalid && git config user.name t && git config core.autocrlf false
mkdir -p Code Docs/Team/editor-runs .data_drn/tmp/main .data_drn/runs/editor-runs/_batch
printf 'class A\n{\n}\n' > Code/A.cs; echo note > Docs/note.md; printf '.data_drn/\n' > .gitignore
git add -A && git commit -qm base
printf 'class A\n{\n    int one = 1;\n}\n' > Code/A.cs; git diff > .data_drn/tmp/main/code.patch; git checkout -q -- .
echo more >> Docs/note.md; git diff > .data_drn/tmp/main/doc.patch; git checkout -q -- .
printf 'garbage\n--- a/Code/A.cs\n+++ b/Code/A.cs\n@@ -1 +1 @@\n-nothing like this\n+x\n' > .data_drn/tmp/main/bad.patch

cat > "$S/stub.sh" <<EOF
STATE="$S/state"
ed_pid() { cat "\$STATE/pid"; }
ed_status() { printf '"IsPlaying": %s, "IsCompiling": false, "LastCompileSucceeded": %s, "LastCompileErrors": %s' "\$(cat \$STATE/playing)" "\$(cat \$STATE/ok)" "\$([ \$(cat \$STATE/ok) = true ] && echo 0 || echo 2)"; }
ed_play_stop() { [ -f "\$STATE/stuck" ] || echo false > "\$STATE/playing"; }
ed_asm() { if [ -f "\$STATE/compiles" ] && [ -n "\$(git -C "$S/repo" status --porcelain Code)" ]; then echo 0.0.2.0; else echo 0.0.1.0; fi; }
ed_close_ours() { echo closed; }
ed_open() { [ -f "\$STATE/noreopen" ] || echo 222 > "\$STATE/pid"; }
ed_ready() { [ -f "\$STATE/notready" ] && { echo NOT READY; return 1; }; echo true > "\$STATE/playing"; echo READY; }
EOF
export DRN_ROOT="$S/repo" DRN_ROUND_STUB="$S/stub.sh" DRN_WAIT_TRIES=2 DRN_WAIT_SLEEP=0 DRN_PREV_TRIES=2 DRN_PREV_SLEEP=0 DRN_STOP_SLEEP=0
B=.data_drn/runs/editor-runs/_batch; M=.data_drn/tmp/main
png() { printf '\x89PNG\r\n\x1a\n\0\0\0\rIHDR' > "$2"; printf "\\x00\\x00\\x$(printf %02x $((${1%x*}/256)))\\x$(printf %02x $((${1%x*}%256)))\\x00\\x00\\x$(printf %02x $((${1#*x}/256)))\\x$(printf %02x $((${1#*x}%256)))" >> "$2"; }
script() { printf '#!/usr/bin/env bash\n%s\n' "$2" > "Docs/Team/editor-runs/$1.sh"; }
script good 'echo "U1-01 works True"'
script falsely 'echo "U1-01 works True"; echo "U1-02 broken False"'
script silent 'echo nothing to say'
script dies 'echo "U1-01 True"; exit 3'
script nopic 'echo "U1-01 True"; echo "SETUP False shot x: no picture"'
script oldshot 'echo "U1-01 True"; echo "NOTE x no shot"'
script view 'echo "U1-01 True"; echo "VIEW False asked 1024x768, the game has 1920x1080"'
script moved 'echo "U1-01 True"; echo "DISTURBED player-moved"'
fail=0
reset() { rm -rf "$S/state"; mkdir -p "$S/state"; echo 111 > "$S/state/pid"; echo true > "$S/state/playing"; echo true > "$S/state/ok"; : > "$S/state/compiles"; rm -f "$B"/* "$M"/*.txt .data_drn/tmp/rounds.log; git checkout -q -- Code Docs/note.md; echo "BATCH DONE" > "$B/p.txt"; }
setup() { reset; printf '%s\n' $1 > "$M/r-patches.txt"; printf '%s\n' $2 > "$M/r-list.txt"; }
run() { out=$(bash "$here/${1:-round.sh}" p r 2>&1); code=$?; res=$(cat "$B/r.txt" 2>/dev/null); }
check() { if eval "$2"; then echo "ok   $1"; else echo "FAIL $1"; fail=1; printf '     code=%s\n%s\n' "$code" "$res"; fi; }
has() { grep -q -- "$1" <<<"$res"; }
last() { tail -1 <<<"$res" | grep -q -- "$1"; }

setup $M/code.patch good; run
check "a good round passes" '[ $code = 0 ] && last "^BATCH PASS (BATCH DONE" && has "good exit=0"'
setup "$M/code.patch $M/bad.patch" good; run
check "refused patch: fails, first line, no check run" '[ $code = 1 ] && head -1 <<<"$res" | grep -q "^REFUSED $M/bad.patch" && last "^BATCH FAIL (BATCH DONE" && ! has "good exit" && [ ! -f $B/good.log ]'
setup $M/code.patch good; rm "$S/state/compiles"; run
check "no new compile after a code patch fails" '[ $code = 1 ] && has "no new compile" && [ ! -f $B/good.log ]'
setup $M/doc.patch good; rm "$S/state/compiles"; run
check "a patch with no compiled file needs no new compile" '[ $code = 0 ]'
setup $M/code.patch good; echo false > "$S/state/ok"; run
check "a failed compile fails" '[ $code = 1 ] && last "^BATCH FAIL" && [ ! -f $B/good.log ]'
setup $M/code.patch good; : > "$S/state/stuck"; run
check "play that will not stop: nothing applied" '[ $code = 1 ] && has "nothing applied" && git diff --quiet'
setup $M/code.patch good; rm "$B/p.txt"; run
check "a previous round that never finished fails" '[ $code = 1 ] && has "never finished"'
setup $M/doc.patch good; : > "$S/state/notready"; run
check "editor not ready fails" '[ $code = 1 ] && has "EDITOR NOT READY" && last "^BATCH FAIL"'
for c in "falsely false=1" "silent true0=1" "dies exit-not-0=1" "nopic no-picture=1" "oldshot no-picture=1" "view wrong-size=1" "moved disturbed=1" "nosuch missing-script=1"; do
	set -- $c; setup $M/doc.patch "good $1"; run
	check "$1 fails the batch ($2)" "[ \$code = 1 ] && last '^BATCH FAIL (BATCH DONE' && last ' $2'"
done
setup $M/doc.patch ""; run
check "an empty list fails" '[ $code = 1 ] && last "^BATCH FAIL"'
mkdir -p .data_drn/runs/editor-runs/pics
script sized "mkdir -p .data_drn/runs/editor-runs/pics; $(declare -f png); png 800x600 .data_drn/runs/editor-runs/pics/menu_1024x768.png; echo 'U1-01 True'"
setup $M/doc.patch sized; run
check "a picture of another size than its name fails" '[ $code = 1 ] && last " wrong-size=1" && has "WRONG SIZE"'
script sized "$(declare -f png); png 1024x768 .data_drn/runs/editor-runs/pics/menu_1024x768.png; echo 'U1-01 True'"
setup $M/doc.patch sized; run
check "a picture of the named size passes" '[ $code = 0 ]'
setup $M/code.patch good; run reopen-round.sh
check "a good reopen round passes" '[ $code = 0 ] && last "^BATCH PASS"'
setup $M/bad.patch good; run reopen-round.sh
check "reopen round: refused patch fails, no check run" '[ $code = 1 ] && head -1 <<<"$res" | grep -q "^REFUSED" && [ ! -f $B/good.log ]'
setup $M/code.patch good; : > "$S/state/noreopen"; run reopen-round.sh
check "reopen round: editor that did not reopen fails" '[ $code = 1 ] && has "did not reopen"'
[ $fail = 0 ] && echo "ALL PASS" || echo FAILED
cd "$repo" && rm -rf "$S"
exit $fail
