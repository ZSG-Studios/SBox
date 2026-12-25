#!/usr/bin/env bash
# Makes sure play runs with the dev session and a spawned player; restarts play once if nobody spawns. Prints READY or why not.
export DRN_PID=$(tr -dc 0-9 < "$TEMP/drn-main/r3/editor.pid")
. "$TEMP/drn-main/r3/lib.sh"
up(){ cs 'return Player.FindLocalPlayer().IsValid() && DarkRPNext.DrnDevSession.Active ? "PLAYER-UP" : "PLAYER-NO";' 200 | grep -q PLAYER-UP; }
playing(){ call editor_status "{}" | grep -q '"IsPlaying": true'; }
for try in 1 2; do
  con "rp_dev_session 1"; playing || { call play_start "{}" >/dev/null; sleep 8; con "rp_dev_session 1"; }
  for i in $(seq 1 18); do up && { sleep 5; ( . "$(dirname "${BASH_SOURCE[0]}")/lib.sh" ) || exit 1; echo "READY $(date +%T) try $try"; exit 0; }; sleep 3; done
  echo "no player on try $try"; call play_stop "{}" >/dev/null; sleep 6
done
echo "NOT READY"; exit 1
