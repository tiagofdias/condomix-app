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
adb logcat -c
# The first contact with a phone that has just started can fail.
maestro hierarchy > /dev/null 2>&1 || sleep 10
flow 99-live
adb logcat -d > result/logcat.txt
exit $failed
