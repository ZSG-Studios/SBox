#!/usr/bin/env bash
# Shared helpers for the editor check scripts in Docs/Team/editor-runs. Source it; it moves to the repo root.
#   con CMD            console command in the editor
#   cs CODE [MAX]      run_csharp a method body; prints the reply on one line, cut to MAX characters (300)
#   drive STEP...      keys and mouse through the game's own input router (Tools/Multiplayer/Input/Drive.cs)
#   shot NAME          screenshot into $D/NAME_WxH.png (the picture's real size), once the UI has stopped changing
#   shot_file NAME     the path of that picture, for a script that reads it back
#   view W H | view 0  the editor's game view at a real size, or back to the user's own; con "rp_dev_viewport W H" does this
#   settle [MAX]       wait until what is on screen stops changing, at most MAX seconds (default 2)
#   wait_for EXPR [MAX] wait until a C# bool expression is true, at most MAX seconds (default 10); exit 1 if it never is
# Nothing here gives the editor window focus.
# DRN_DRY=<empty folder> runs a script offline: nothing is sent, every C# block is written there to be compiled.

DRN_REPO=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
cd "$DRN_REPO" || exit 1
W=${DRN_WORK:-$DRN_REPO/.data_drn/tmp/checks}; mkdir -p "$W"
CLI=${DRN_CLI:-$HOME/Documents/Codex/2026-12-21/gr/outputs/sbox/game/bin/managed/sbox-cli.exe}

# Seconds are the cap: an early return needs the same labels in the same places for 0.4 s and no "Loading" text.
drn_settle_code() { cat <<CS
var clock = System.Diagnostics.Stopwatch.StartNew();
string Snap() => string.Join( "|", Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( s => s.GetPanel() ).Where( p => p is not null )
	.SelectMany( p => p.Descendants ).OfType<Sandbox.UI.Label>().Where( l => l.IsVisible ).Select( l => \$"{l.Text}@{l.Box.Rect.Left:0},{l.Box.Rect.Top:0}" ) );
var last = Snap(); var since = 0.0;
while ( clock.Elapsed.TotalSeconds < $1 )
{
	await Task.Delay( 100 );
	var now = Snap();
	if ( now != last || now.Contains( "Loading", StringComparison.OrdinalIgnoreCase ) ) { last = now; since = clock.Elapsed.TotalSeconds; }
	else if ( clock.Elapsed.TotalSeconds >= $2 && clock.Elapsed.TotalSeconds - since >= 0.4 ) return "SETTLED";
}
return "CAP";
CS
}
drn_wait_code() { cat <<CS
var clock = System.Diagnostics.Stopwatch.StartNew();
do { if ( $1 ) return "WAIT-OK"; await Task.Delay( 100 ); } while ( clock.Elapsed.TotalSeconds < $2 );
return "WAIT-NO";
CS
}


# The game window's size. "rp_dev_viewport W H" in any script sets the editor's own game view to that real resolution
# (the same control as the size menu above the view), so Screen.Width/Height, the layout and the picture are all real;
# "rp_dev_viewport 0" puts back the size the user chose in that menu. The old command drew a scaled imitation inside the
# view: it left strips of world around the UI and could prove neither edges nor sharpness (user, 2026-12-24).
drn_view_code() { cat <<CS
{ var drnView = Editor.SceneViewWidget.Current; var drnW = ${1:-0}; var drnH = ${2:-0};
if ( drnW > 0 && drnH > 0 ) drnView.SetForceResolution( new Vector2( drnW, drnH ) );
else switch ( Sandbox.Internal.GlobalToolsNamespace.ProjectCookie.Get( "EditorDisplayMode", "Free Size" ) )
{
	case "16:9 Aspect": drnView.SetForceAspect( 16f / 9f ); break;
	case "21:9 Aspect": drnView.SetForceAspect( 21f / 9f ); break;
	case "32:9 Aspect": drnView.SetForceAspect( 32f / 9f ); break;
	case "4:3 Aspect": drnView.SetForceAspect( 4f / 3f ); break;
	case "9:16 Aspect": drnView.SetForceAspect( 9f / 16f ); break;
	case "Steam Deck": drnView.SetForceResolution( new Vector2( 1280, 800 ) ); break;
	case "720p": drnView.SetForceResolution( new Vector2( 1280, 720 ) ); break;
	case "1080p": drnView.SetForceResolution( new Vector2( 1920, 1080 ) ); break;
	default: drnView.SetFreeSize(); break;
}
var drnUntil = System.Diagnostics.Stopwatch.StartNew(); var drnLast = ""; var drnSame = 0;
while ( drnUntil.Elapsed.TotalSeconds < 4 && drnSame < 3 )
{
	await Task.Delay( 100 ); var drnNow = \$"{Sandbox.Screen.Width:0}x{Sandbox.Screen.Height:0}";
	drnSame = drnNow == drnLast && ( drnW <= 0 || drnNow == \$"{drnW}x{drnH}" ) ? drnSame + 1 : 0; drnLast = drnNow;
}
if ( drnW > 0 && drnLast != \$"{drnW}x{drnH}" ) return \$"SETUP False view asked {drnW}x{drnH}, the game has {drnLast}"; }
CS
}
# view W H | view 0: the same, and says the size the game really has. A size that did not take is an error, never a pass.
view() {
	DRN_SIZE=; [ "${1:-0}" = 0 ] || DRN_SIZE=${1}x${2:-0}
	local r; r=$(cs "$(drn_view_code "${1:-0}" "${2:-0}")return \$\"VIEW={Screen.Width:0}x{Screen.Height:0};\";" 300)
	[ -z "${DRN_DRY:-}" ] || return 0
	case $r in *"VIEW=$1x${2:-0};"*) ;; *"SETUP False"*) r=${r##*SETUP False }; echo "SETUP False ${r%\"}"; return 1 ;; *VIEW=*) [ "${1:-0}" = 0 ] || { echo "SETUP False view asked $1x$2, the game has ${r#*VIEW=}"; return 1; } ;; *) echo "SETUP False view $1x$2: $r"; return 1 ;; esac
}

# drn_sized rp_dev_viewport W H: for a script that builds the size into its own snippet (drn_cmd_code); view and cmds do it.
drn_sized() { DRN_SIZE=; [ "${2:-0}" = 0 ] || DRN_SIZE=${2}x${3:-0}; }
# cmds "name arg arg" ...  several console commands in one compiled snippet, so one call instead of one each. Arguments are
# split at spaces; use con for a quoted one. drn_cmd_code gives the statements alone, to run with other code in one snippet.
drn_cmd_code() { local c w args out=""; for c in "$@"; do set -- $c; if [ "$1" = rp_dev_viewport ]; then out+="$(drn_view_code "$2" "$3") "; continue; fi; args=""; for w in $c; do args+="${args:+, }\"$w\""; done; out+="ConsoleSystem.Run( $args ); "; done; printf '%s' "$out"; }
cmds() {
	local c; for c in "$@"; do case $c in "rp_dev_viewport "*) drn_sized $c ;; esac; done
	local r; r=$(cs "$(drn_cmd_code "$@")return \"ran\";" 300)
	[ -z "${DRN_DRY:-}" ] || return 0
	case $r in *'"ran"'*|*ran) ;; *"SETUP False"*) r=${r##*SETUP False }; echo "SETUP False ${r%\"}"; return 1 ;; *) echo "SETUP False cmds $*: $r"; return 1 ;; esac
}

if [ -n "${DRN_DRY:-}" ]; then
	mkdir -p "$DRN_DRY"
	# A dry run never touches real shots: scripts clear their shot folder at the start.
	export DRN_RUNS=${DRN_RUNS:-$DRN_DRY/shots}
	# Replies no verdict is read from; they only let guards at the top of a script pass so every block is reached.
	cs() { local f; f=$(mktemp "$DRN_DRY/s.XXXXXX") || { echo "SETUP False dry run: no snippet file" >&2; return 1; }; printf '%s\n' "$1" > "$f.cs"; rm -f "$f"; echo "OK: PINS:; PINS=; KEY=M; F=off,off,off; S=open,choice=0; T=1 MAP:thieves.rpdowntown3t;"; }
	CHECK=$DRN_DRY
	call() { :; }
	con() { printf '%s\n' "$1" >> "$DRN_DRY/con.txt"; }
	shot() { :; }
	drive() { printf '%s\n' "$@" >> "$DRN_DRY/drive.txt"; }
	sleep() { :; }
	powershell() { :; }
	settle() { local m=${1:-2}; cs "$(drn_settle_code "$m" 0.3)" >/dev/null; }
	wait_for() { cs "$(drn_wait_code "$1" "${2:-10}")" >/dev/null; }
else
	P=${DRN_PID:-$(cat "$W/editor.pid" 2>/dev/null)}
	[ -n "$P" ] || { echo "No editor pid: start one with Tools/Checks/Run.sh, or set DRN_PID"; exit 1; }
	call() { "$CLI" --connect "$P" --call "$@" 2>&1; }
	con() { local c=${1//\\/\\\\} out; out=$(call console_command "{\"command\":\"${c//\"/\\\"}\"}") || { echo "SETUP False console $1: ${out:0:200}"; return 1; }; }
	cs() { printf '%s\n' "$1" > "$W/go.cs"; call run_csharp "{\"path\":\"$(cygpath -m "$W/go.cs")\"}" | tr -d '\r\n' | cut -c1-"${2:-300}"; echo; }
	drive() {
		local q="" s src
		for s in "$@"; do q="$q${q:+, }@\"${s//\"/\"\"}\""; done
		src=$(sed "1s/^\xEF\xBB\xBF//" "$DRN_REPO/Tools/Multiplayer/Input/Drive.cs"); shopt -u patsub_replacement 2>/dev/null
		printf "%s\n" "${src//__LINES__/$q}" > "$W/drive.cs"
		printf '%s -> ' "$*"; call run_csharp "{\"path\":\"$(cygpath -m "$W/drive.cs")\"}" | tr -d '\r\n' | cut -c1-260; echo
	}
	# A reply that is neither word means the wait itself failed: fall back to the plain sleep.
	settle() { local m=${1:-2}; case $(cs "$(drn_settle_code "$m" 0.3)" 200) in *SETTLED*|*CAP*) ;; *) sleep "$m" ;; esac; }
	wait_for() {
		local r; r=$(cs "$(drn_wait_code "$1" "${2:-10}")" 400)
		case $r in *WAIT-OK*) return 0 ;; *WAIT-NO*) echo "NOTE waited ${2:-10} s, never true: $1"; return 1 ;; *) echo "SETUP False wait did not run: $1: $r"; return 1 ;; esac
	}
	# A picture counts only if it was taken now, is saved, and has the size that was set. Anything else is a SETUP False,
	# which counts in the script's result.
	shot() {
		local f size name=$1 mark="$W/shot.mark"
		settle 1
		: > "$mark"
		f=$(call ui_screenshot | grep -oE '[A-Za-z]:[^"]+\.png' | head -1)
		[ -n "$f" ] || { echo "SETUP False shot $1: no picture"; return 1; }
		f=$(cygpath -u "${f//\\\\/\\}")
		[ -s "$f" ] || { echo "SETUP False shot $1: no picture at $f"; return 1; }
		[ ! "$mark" -nt "$f" ] || { echo "SETUP False shot $1: the picture is older than the request"; return 1; }
		# The size in the name is read from the picture itself (PNG header), so a name can never claim another size.
		size=$(od -An -tu1 -j16 -N8 "$f" 2>/dev/null | awk '{ for (i = 1; i <= NF; i++) b[++n] = $i } END { if (n == 8) printf "%dx%d", b[3] * 256 + b[4], b[7] * 256 + b[8] }')
		[ -n "$size" ] || { echo "SETUP False shot $1: the picture has no readable size"; return 1; }
		[[ $name == *"$size"* ]] || name=${name}_$size
		cp "$f" "$D/$name.png" && [ -s "$D/$name.png" ] || { echo "SETUP False shot $1: not saved"; return 1; }
		[ -z "${DRN_SIZE:-}" ] || [ "$size" = "$DRN_SIZE" ] || { echo "SETUP False shot $1: the picture is $size, the size set is $DRN_SIZE"; return 1; }
	}
fi

shot_file() { local hit; hit=$(ls -t "$D"/*.png 2>/dev/null | grep -E "/$1(_[0-9]+x[0-9]+)?\.png$" | head -1); printf '%s' "${hit:-$D/$1.png}"; }

# Every console line passes here, so no script can reach the old imitation; one place decides what a size means.
eval "drn_$(declare -f con)"
con() { case $1 in rp_dev_viewport*) set -- $1; view "${2:-0}" "${3:-0}" ;; *) drn_con "$1" ;; esac; }

# Every script gives the user back their own view size when it ends, however it ends. The scripts listed do so themselves.
case ${0##*/} in
hud-long-thin.sh|hud-right.sh|hud-resize.sh|full-screen.sh|gaps-*) ;;
*)
	builtin trap 'con "rp_dev_viewport 0 0"' EXIT
	# A script's own exit trap keeps running, with the reset after it.
	trap() {
		local action=${1:-} signal
		if [ $# -lt 2 ] || [[ $action == -* ]]; then builtin trap "$@"; return; fi
		shift
		for signal; do
			if [ "$signal" = EXIT ]; then builtin trap "$action"$'\n''con "rp_dev_viewport 0 0"' EXIT; else builtin trap "$action" "$signal"; fi
		done
	}
	;;
esac

# drn_close_menus: a menu left open hides the HUD from the next script. Closes the M menu, overlays and the scoreboard and
# prints which; the Q and C menus follow a held key, so an open one is only named.
drn_close_menus(){
	local r; r=$(cs 'var found = new List<string>(); var scene = Game.ActiveScene;
var all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
var active = typeof( DarkRPNext.Client.CityOverlay ).GetMethod( "ActiveOverlay", all );
for ( var i = 0; i < 4 && active.Invoke( null, new object[] { scene } ) is { } open; i++ )
{
	found.Add( open.GetType().Name );
	if ( DarkRPNext.Client.DrnMenu.IsOpen( scene ) ) DarkRPNext.Client.DrnMenu.Toggle();
	else typeof( DarkRPNext.Client.CityOverlay ).GetMethod( "Close", all, Type.EmptyTypes ).Invoke( open, null );
	await Task.Delay( 200 );
}
if ( scene.GetAllComponents<ScreenPanel>().Select( s => s.GetPanel() ).Where( p => p is not null ).SelectMany( p => p.Descendants ).Any( p => p.IsVisible && p.Box.Rect.Width > 0 && p.HasClass( "portrait-space" ) ) ) { found.Add( "the scoreboard" ); ConsoleSystem.Run( "rp_roster" ); }
if ( Sandbox.SpawnMenuHost.IsOpen ) found.Add( "the Q or C menu (still open)" );
return "MENUS=" + string.Join( ", ", found ) + ";";' 300)
	[ -z "${DRN_DRY:-}" ] || return 0
	case $r in *"MENUS=;"*) ;; *MENUS=*) r=${r#*MENUS=}; echo "NOTE a menu was open and was closed: ${r%%;*}" ;; *) echo "NOTE could not look for open menus: $r" ;; esac
}

# Outside input (a person at the editor, another driver) must not read as a layout fault. drn_stance remembers where the
# player stands and looks; drn_moved is true when that changed without the script; drn_stance_back puts it back.
drn_stance_now(){ cs 'var p = Player.FindLocalPlayer(); if ( p is null ) return "AT=none;"; var w = p.WorldPosition; var e = p.Controller.EyeAngles; return FormattableString.Invariant( $"AT={w.x:0.#},{w.y:0.#},{w.z:0.#},{e.pitch:0.#},{e.yaw:0.#};" );' 200 | grep -oE 'AT=[-0-9.,]+' | cut -d= -f2; }
drn_stance(){ DRN_STANCE=$(drn_stance_now); }
drn_moved(){
	local now; now=$(drn_stance_now)
	[ -n "${DRN_STANCE:-}" ] && [ -n "$now" ] || return 1
	awk -v a="$DRN_STANCE" -v b="$now" 'BEGIN { split(a, x, ","); split(b, y, ",")
		for (i = 1; i <= 3; i++) if ((x[i] - y[i]) ^ 2 > 64) exit 0
		for (i = 4; i <= 5; i++) { d = x[i] - y[i]; while (d > 180) d -= 360; while (d < -180) d += 360; if (d * d > 1) exit 0 }
		exit 1 }'
}
drn_stance_back(){
	[ -n "${DRN_STANCE:-}" ] || return 0
	local x y z pitch yaw; IFS=, read -r x y z pitch yaw <<<"$DRN_STANCE"
	cs "var p = Player.FindLocalPlayer(); if ( p is null ) return \"none\"; p.WorldPosition = new Vector3( ${x}f, ${y}f, ${z}f ); p.Controller.EyeAngles = new Angles( ${pitch}f, ${yaw}f, 0f ); return \"back\";" 200 >/dev/null
}

# No Workshop addon may be mounted in a test (user, 2026-12-24): a hosted game mounts every subscribed, enabled addon
# that names it. WorkshopMounted.cs (from Buildkit, our map let through) reads the live list; only its "mounted" entries count (its "enabled" ones name their
# test game). Linked folders under Assets are not Workshop items. A list that cannot be read is a failure too.
drn_no_workshop() {
	[ -z "${DRN_DRY:-}" ] || return 0
	local probe=${DRN_WORKSHOP:-$DRN_REPO/Tools/Checks/WorkshopMounted.cs} code r
	# whatever the probe joins (its list, or the list without repeats), mark the reply so it can be told from an error
	code=$(sed 's/^\(return string\.Join( "; ", found[^;]*)\);/return "WORKSHOP=" + string.Join( "; ", found.Distinct() ) + ";";/' "$probe" 2>/dev/null)
	case $code in *WORKSHOP=*) ;; *) echo "SETUP False workshop check: no usable probe at $probe"; return 1 ;; esac
	r=$(cs "$code" 8000)
	case $r in *WORKSHOP=*) ;; *) echo "SETUP False workshop check did not run: ${r:0:300}"; return 1 ;; esac
	r=$(grep -oE 'mounted [0-9]+[^;"]*' <<<"${r#*WORKSHOP=}" | paste -sd, -)
	[ -z "$r" ] || { echo "SETUP False Workshop addons are mounted: $r. Turn them off in the Addons page and restart this editor."; return 1; }
}
# A script run by hand joins an editor already in play: look before anything is measured.
if [ -z "${DRN_DRY:-}" ]; then case $(cs 'return Game.IsPlaying ? "IN-PLAY" : "NOT-IN-PLAY";') in *NOT-IN-PLAY*) ;; *IN-PLAY*) drn_no_workshop || exit 1 ;; esac; fi
