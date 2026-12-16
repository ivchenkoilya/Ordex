#!/usr/bin/env bash
set -eu
mkdir -p screens
adb install -r mobile/app/build/outputs/apk/debug/app-debug.apk
adb shell am start -W -n dev.ordex.mobile/dev.ordex.MainActivity
sleep 5
adb shell pidof dev.ordex.mobile
adb exec-out screencap -p > screens/android-home.png
read -r w h <<< "$(adb shell wm size | head -1 | grep -oE '[0-9]+x[0-9]+' | tr x ' ')"
adb shell input tap "$((w*9/10))" "$((h-h/11))"
sleep 2
adb exec-out screencap -p > screens/android-settings.png
adb shell pidof dev.ordex.mobile
