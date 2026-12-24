#!/bin/bash
# Собирает KotdVoice.aar из KotdMic.java. Нужны JDK и android.jar: build_aar.sh <android.jar>
set -e
here=$(cd "$(dirname "$0")" && pwd); aar=$here/../../../Assets/Kingdom/Plugins/Android/KotdVoice.aar; t=$(mktemp -d)
(cd "$t" && unzip -q "$aar" && rm classes.jar && mkdir cls && javac -nowarn -source 8 -target 8 -encoding UTF-8 -cp "$1" -d cls "$here/KotdMic.java" && jar cf classes.jar -C cls . && rm -r cls && rm -f "$aar.new" && zip -qr "$aar.new" . && mv "$aar.new" "$aar")
rm -r "$t"; unzip -l "$aar"
