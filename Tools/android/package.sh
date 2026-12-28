#!/usr/bin/env bash
# Готовит APK к установке: выравнивает, подписывает, проверяет и кладёт рядом SHA-256.
# Использование: ANDROID_HOME=... Tools/android/package.sh [неподписанный.apk] [папка результата]
# Ключ: SHASHKI_KEYSTORE, SHASHKI_KEY_ALIAS, SHASHKI_KEYSTORE_PASS. Без них создаётся тестовый ключ вне репозитория.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd); IN=${1:-$ROOT/Output/Android/ShashkiGorod.apk}; OUT=${2:-$ROOT/Output/Release}
[ -f "$IN" ] || { echo "Нет файла $IN: сначала соберите игру (Tools/android/build.sh)"; exit 1; }
BT=$(ls -d "${ANDROID_HOME:?нужна переменная ANDROID_HOME}"/build-tools/* | sort -V | tail -1); mkdir -p "$OUT"
VERSION=$(python3 -c "import json;v=json.load(open('$ROOT/ShashkiGorod.flaxproj'))['Version'];print('%d.%d.%d'%(v['Major'],v['Minor'],v['Revision']))")
KIND=release; KEYSTORE=${SHASHKI_KEYSTORE:-}; ALIAS=${SHASHKI_KEY_ALIAS:-shashki}; export SHASHKI_KEYSTORE_PASS=${SHASHKI_KEYSTORE_PASS:-}
if [ -z "$KEYSTORE" ]; then
  KIND=test; KEYSTORE="${XDG_DATA_HOME:-$HOME/.local/share}/shashki/test.keystore"; ALIAS=test; export SHASHKI_KEYSTORE_PASS=android
  [ -f "$KEYSTORE" ] || { mkdir -p "$(dirname "$KEYSTORE")"; keytool -genkeypair -keystore "$KEYSTORE" -storepass:env SHASHKI_KEYSTORE_PASS -keypass:env SHASHKI_KEYSTORE_PASS -alias test -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Shashki test build"; }
fi
APK="$OUT/ShashkiGorod-$VERSION-arm64-$KIND.apk"
"$BT/zipalign" -f -P 16 4 "$IN" "$OUT/aligned.apk"
"$BT/apksigner" sign --ks "$KEYSTORE" --ks-key-alias "$ALIAS" --ks-pass env:SHASHKI_KEYSTORE_PASS --key-pass env:SHASHKI_KEYSTORE_PASS --out "$APK" "$OUT/aligned.apk"
rm "$OUT/aligned.apk"
"$BT/apksigner" verify --verbose "$APK" | head -6; "$BT/zipalign" -c -P 16 4 "$APK" && echo "выравнивание: верно"
"$BT/aapt2" dump badging "$APK" | grep -E "^package|sdkVersion|targetSdkVersion|native-code|uses-permission|launchable|debuggable"
unzip -l "$APK" | awk '$4 ~ /\.so$/ {print $4, $1}'
(cd "$OUT" && sha256sum "$(basename "$APK")" | tee "$(basename "$APK").sha256"); ls -l "$APK"
[ "$KIND" = release ] || echo "Подпись тестовая: сборка для проверки, не для публикации"
