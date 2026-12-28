#!/bin/bash
set -uo pipefail
out=dist/shots
mkdir -p "$out"
data="$HOME/Library/Application Support/voice-input"
bad=0
check() { if eval "$2"; then echo "верно: $1"; else echo "ОШИБКА: $1"; bad=1; fi; }
"dist/mac/Voice Input.app/Contents/MacOS/voice-input" --download
check "модель скачалась" "[ $? = 0 ]"
VOICE_INPUT_FROM="file://$PWD/dist" bash install.sh
check "установка одной командой" "[ $? = 0 ]"
program="/Applications/Voice Input.app/Contents/MacOS/voice-input"
sleep 10
check "программа работает" "pgrep -f 'Voice Input.app' >/dev/null"
screencapture -x "$out/1-start.png"
"$program"
sleep 1
screencapture -x "$out/2-pulse.png"
id=io.github.b0b0b0.voice-input
allow() { sudo sqlite3 "$1" "insert or replace into access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier, flags) values ('$2', '$id', 0, 2, 3, 1, 'UNUSED', 0);"; }
allow "/Library/Application Support/com.apple.TCC/TCC.db" kTCCServiceAccessibility
allow "/Library/Application Support/com.apple.TCC/TCC.db" kTCCServicePostEvent
allow "$HOME/Library/Application Support/com.apple.TCC/TCC.db" kTCCServiceMicrophone
pkill -f 'Voice Input.app'
sudo pkill tccd
sleep 2
say -v '?' | grep ru_RU
say -v Milena -o "$out/voice.aiff" "Привет, это проверка голосового ввода. Сегодня хорошая погода, и мы идём гулять."
afconvert -f WAVE -d LEI16@16000 -c 1 "$out/voice.aiff" "$out/voice.wav"
"$program" --recognize "$out/voice.wav" | tee "$out/text.txt"
check "речь распознана" "grep -qi погода $out/text.txt"
kind=$([ "$(uname -m)" = arm64 ] && echo arm64 || echo x64)
dotnet publish unix -c Release -r "osx-$kind" --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:Checks=true -o dist/check/publish --nologo -v q
tester="$PWD/dist/check/Voice Input.app"
cp -R "/Applications/Voice Input.app" "$tester"
cp dist/check/publish/voice-input "$tester/Contents/MacOS/"
codesign --force -s - "$tester"
"$tester/Contents/MacOS/voice-input" --download
touch "$out/field.txt"
open -g "/Applications/Voice Input.app"
sleep 5
open -e "$out/field.txt"
sleep 3
pkill UserNotificationCenter
pkill universalAccessAuthWarn
printf 'было до' | pbcopy
open -g -n -W --stdout "$PWD/$out/type.log" --stderr "$PWD/$out/type.log" "$tester" --args --type "Привет с Мака" &
for i in $(seq 60); do grep -q запустилась "$out/type.log" 2>/dev/null && break; sleep 0.5; done
sleep 1
open -a TextEdit
sleep 1
screencapture -x "$out/3-before.png"
wait $!
cat "$out/type.log"
screencapture -x "$out/3-typed.png"
for i in $(seq 40); do grep -q Мака "$out/field.txt" && break; sleep 1; done
echo "в поле: $(cat "$out/field.txt")"
check "вставка в чужую программу" "grep -q 'Привет с Мака' $out/field.txt"
check "буфер вернулся" "[ \"\$(pbpaste)\" = 'было до' ]"
open -g -n -W "/Applications/Voice Input.app" --args --type "НЕЛЬЗЯ" &
sleep 1.5
open -a TextEdit
wait $!
sleep 8
check "поле на месте" "grep -q 'Привет с Мака' $out/field.txt"
check "чужая программа через нас не печатает" "! grep -q НЕЛЬЗЯ $out/field.txt"
"$program" --toggle
sleep 3
screencapture -x "$out/4-toggle.png"
"$program" --toggle
sleep 3
screencapture -x "$out/5-end.png"
check "автозапуск" "plutil -lint '$HOME/Library/LaunchAgents/io.github.b0b0b0.voice-input.plist'"
check "без ошибок" "[ ! -s '$data/errors.log' ]"
cat "$data/errors.log" 2>/dev/null
"$tester/Contents/MacOS/voice-input" --update > "$out/update.txt"
for i in $(seq 40); do grep -q Готово "$data/update.log" 2>/dev/null && break; sleep 1; done
sleep 8
cat "$out/update.txt"
tail -3 "$data/update.log"
new=$(sed -n 's/^ставлю //p' "$out/update.txt")
check "обновилась из меню до $new" "[ -n '$new' ] && [ \"\$(defaults read '/Applications/Voice Input.app/Contents/Info' CFBundleShortVersionString)\" = '$new' ]"
check "после обновления запустилась сама" "pgrep -f '/Applications/Voice Input.app' >/dev/null"
exit $bad
