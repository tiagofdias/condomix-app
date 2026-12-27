#!/bin/sh
# Makes condomix.apk, the file people install. Needs Node, Java 17 and the Android SDK (ANDROID_HOME).
# Android only updates an app when the new file is signed with the same key, so never lose it or publish it:
#   keytool -genkeypair -keystore condomix.jks -alias condomix -keyalg RSA -keysize 4096 -validity 10000 -dname CN=Condomix
# Then: KEY=/path/condomix.jks KEY_PASSWORD=... ./build-apk.sh
set -eu
cd "$(dirname "$0")"
: "${ANDROID_HOME:?Set ANDROID_HOME to the folder of the Android SDK}" "${KEY:?Set KEY to the file of the signing key}" "${KEY_PASSWORD:?Set KEY_PASSWORD}"
export KEY_PASSWORD
npm ci
npm run check
CI=1 npx expo prebuild --platform android --clean --no-install
(cd android && ./gradlew :app:assembleRelease)
tools=$(ls -d "$ANDROID_HOME"/build-tools/* | sort -V | tail -1)
# The build signs with a key that everyone has. This puts the real one in its place.
"$tools/apksigner" sign --ks "$KEY" --ks-pass env:KEY_PASSWORD --out condomix.apk android/app/build/outputs/apk/release/app-release.apk
"$tools/apksigner" verify --print-certs condomix.apk
