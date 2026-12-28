#!/bin/bash
set -uo pipefail
out=dist/shots
mkdir -p "$out"
data="$HOME/Library/Application Support/voice-input"
bad=0
check() { if eval "$2"; then echo "верно: $1"; else echo "ОШИБКА: $1"; bad=1; fi; }
VOICE_INPUT_FROM="file://$PWD/dist" bash install.sh
check "установка одной командой" "[ $? = 0 ]"
program="/Applications/Voice Input.app/Contents/MacOS/voice-input"
sleep 10
check "программа работает" "pgrep -f 'Voice Input.app' >/dev/null"
screencapture -x "$out/1-start.png"
"$program"
sleep 1
screencapture -x "$out/2-pulse.png"
"$program" --download
check "модель скачалась" "[ $? = 0 ]"
say -v '?' | grep ru_RU
say -v Milena -o "$out/voice.aiff" "Привет, это проверка голосового ввода. Сегодня хорошая погода, и мы идём гулять."
afconvert -f WAVE -d LEI16@16000 -c 1 "$out/voice.aiff" "$out/voice.wav"
"$program" --recognize "$out/voice.wav" | tee "$out/text.txt"
check "речь распознана" "grep -qi погода $out/text.txt"
touch "$out/field.txt"
open -e "$out/field.txt"
sleep 4
printf 'было до' | pbcopy
"$program" --type "Привет с Мака"
echo "вставка ответила: $?"
sleep 1
screencapture -x "$out/3-typed.png"
echo "в буфере: $(pbpaste)"
"$program" --toggle
sleep 3
screencapture -x "$out/4-toggle.png"
check "автозапуск" "plutil -lint '$HOME/Library/LaunchAgents/io.github.b0b0b0.voice-input.plist'"
check "без ошибок" "[ ! -s '$data/errors.log' ]"
cat "$data/errors.log" 2>/dev/null
exit $bad
