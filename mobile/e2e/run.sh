#!/bin/bash
# Tests the installed app on a running emulator, with the server and its database on the same computer.
set -u
cd "$(dirname "$0")"
mkdir -p result
failed=0
flow() {
  (cd result && maestro test --format junit --output "$1.xml" --debug-output "debug-$1" "../$1.yaml") && return
  failed=1
  adb exec-out screencap -p > "result/failed-$1.png"
  find "result/debug-$1" -name maestro.log -exec grep -hE "ERROR|Exception|FAILED" {} + | cut -c1-300 | tail -8
}
adb shell settings put secure show_ime_with_hard_keyboard 1
# The phone has just started, and a message about its own apps would cover ours.
adb shell settings put global hide_error_dialogs 1
adb logcat -c
# A tap in the moment the app opens can get lost, so the first tap of each flow repeats if nothing changed.
# The first contact with a phone that has just started can fail.
maestro hierarchy > /dev/null 2>&1 || sleep 10
for f in 0*.yaml; do flow "${f%.yaml}"; done
# Another announcement, written while the app is closed. Then the phone does its regular check now.
adb shell input keyevent KEYCODE_HOME
psql "$DATABASE" -c "INSERT INTO \"Announcements\" SELECT (json_populate_record(a, json_build_object('Id', gen_random_uuid(), 'Title', 'Lift stopped'))).* FROM \"Announcements\" a WHERE a.\"Title\" = 'Cleaning the gutters'"
adb shell am kill pt.condomix.app
adb shell dumpsys jobscheduler | grep -oP 'JOB (\S+:)?#?u0a\d+/\d+: .*pt\.condomix\.app.*' | sort -u | sed -nE 's/^JOB (([^ ]+):)?#?u0a[0-9]+\/([0-9]+):.*/\2 \3/p' | while read -r space job; do adb shell cmd jobscheduler run -f ${job:+-n "$space"} pt.condomix.app "${job:-$space}" < /dev/null; done
sleep 20
adb shell cmd statusbar expand-notifications
flow 10-notice
adb shell cmd statusbar collapse
adb shell locksettings set-pin 1111
flow 11-lock
adb logcat -d > result/logcat.txt
exit $failed
