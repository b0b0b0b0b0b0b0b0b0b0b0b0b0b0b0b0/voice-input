#!/bin/bash
set -uo pipefail
out=dist/shots
mkdir -p "$out"
data=$HOME/.local/share/voice-input
bad=0
check() { if eval "$2"; then echo "верно: $1"; else echo "ОШИБКА: $1"; bad=1; fi; }
shot() { import -window root "$out/$1.png"; }

dist/deb/usr/lib/voice-input/voice-input --download
check "модель скачалась" "[ $? = 0 ]"
echo "Привет, это проверка голосового ввода. Сегодня хорошая погода, и мы идём гулять. Потом вернёмся домой и будем пить чай." | RHVoice-test -p anna -o "$out/voice22.wav"
sox "$out/voice22.wav" -r 16000 -c 1 -b 16 "$out/voice.wav"
dist/deb/usr/lib/voice-input/voice-input --recognize "$out/voice.wav" | tee "$out/direct.txt"
pulseaudio --start --exit-idle-time=-1
sleep 2
pactl load-module module-null-sink sink_name=room >/dev/null
pactl set-default-sink room
pactl load-module module-remap-source master=room.monitor source_name=desk source_properties=device.description=Desk >/dev/null
pactl load-module module-null-sink sink_name=quiet >/dev/null
pactl set-default-source quiet.monitor
openbox &
picom --backend xrender >/dev/null 2>&1 &
xsetroot -solid "#3a5a7a"
sleep 1
cat > "$out/field.py" <<'END'
import sys, tkinter
root = tkinter.Tk()
root.geometry("700x300+100+80")
field = tkinter.Text(root, font=("DejaVu Sans", 16))
field.pack()
field.focus_force()
def save():
    open(sys.argv[1], "w").write(field.get("1.0", "end-1c"))
    root.after(200, save)
save()
root.mainloop()
END
python3 "$out/field.py" "$out/field.txt" &
sleep 2
printf 'было до' | xclip -selection clipboard
printf 'выделено до' | xclip -selection primary
mkdir -p "$data"
echo '{ "ButtonSize": 96, "ButtonLook": "Microphone", "Microphone": "desk", "MicrophoneName": "Desk" }' > "$data/settings.json"
VOICE_INPUT_FROM="file://$PWD/dist" bash install.sh >"$out/install.log" 2>&1
check "установка одной командой" "[ $? = 0 ] && command -v voice-input >/dev/null"
sleep 6
app=$(pgrep -x voice-input)
check "программа работает" "kill -0 $app"
shot 1-start
voice-input
sleep 0.6
shot 2-pulse
sleep 3
voice-input --toggle
sleep 4
paplay "$out/voice.wav" &
sleep 4
shot 3-listening
wait $!
sleep 2
voice-input --toggle
sleep 6
shot 4-done
echo "в поле: $(cat "$out/field.txt")"
check "текст появился в поле" "[ \$(wc -m < $out/field.txt) -gt 20 ]"
check "первая и последняя фразы на месте" "grep -qi привет $out/field.txt && grep -qi чай $out/field.txt"
check "буфер вернулся" "[ \"\$(xclip -selection clipboard -o)\" = 'было до' ]"
check "выделенное вернулось" "[ \"\$(xclip -selection primary -o)\" = 'выделено до' ]"
voice-input --type "НЕЛЬЗЯ"
sleep 5
check "чужая программа через нас не печатает" "! grep -q НЕЛЬЗЯ $out/field.txt"
dotnet publish unix -c Release -r linux-x64 --self-contained true -p:Checks=true -p:DebugType=none -o dist/check --nologo -v q
memory() { VOICE_INPUT_HOME="$PWD/dist/home" /usr/bin/time -f %M -o "$out/memory.txt" dist/check/voice-input --type "$1" >/dev/null; tail -1 "$out/memory.txt"; }
small=$(memory "раз")
sleep 1
head -c 67108864 /dev/zero | xclip -selection clipboard -t image/png
big=$(memory "два")
echo "память: обычно $small КБ, с большой картинкой $big КБ"
check "вставка с большой картинкой в буфере" "grep -q 'раздва' $out/field.txt"
check "большая картинка не съедает память" "[ $((big - small)) -lt 60000 ]"
check "надиктованное не осталось в буфере" "! xclip -selection clipboard -o 2>/dev/null | grep -q два && ! xclip -selection primary -o 2>/dev/null | grep -q два"
check "автозапуск" "[ -f $HOME/.config/autostart/voice-input.desktop ]"
check "без ошибок" "[ ! -s $data/errors.log ]"
cat "$data/errors.log" 2>/dev/null
if sudo modprobe uinput && [ -e /dev/uinput ]; then
	sudo chmod 666 /dev/uinput
	sudo python3 unix/Linux/keys.py &
	keys=$!
	WAYLAND_DISPLAY=check dist/check/voice-input --type "проверка"
	wait $keys
	check "виртуальная клавиатура для Wayland" "[ $? = 0 ]"
else
	echo "виртуальную клавиатуру здесь не проверить"
fi
printf '#!/bin/sh\nexec sudo "$@" --allow-downgrades --reinstall\n' | sudo tee /usr/local/bin/pkexec >/dev/null
sudo chmod 755 /usr/local/bin/pkexec
dist/check/voice-input --update | tee "$out/update.txt"
for _ in $(seq 40); do
	sleep 1
	[ "$(pgrep -xc voice-input)" = 1 ] && ! kill -0 $app 2>/dev/null && break
done
sleep 3
cat "$data/update.log" | tail -5
new=$(sed -n 's/^ставлю //p' "$out/update.txt")
check "обновилась из меню до $new" "[ -n '$new' ] && [ \"\$(dpkg-query -W -f '\${Version}' voice-input)\" = '$new' ]"
check "после обновления запустилась сама" "[ \"\$(pgrep -xc voice-input)\" = 1 ] && ! kill -0 $app 2>/dev/null"
check "скачанное убрано" "! ls -d /tmp/voice-input-*"
app=$(pgrep -x voice-input)
sudo apt-get remove -y -q voice-input >/dev/null
check "удалилась" "[ ! -e /usr/bin/voice-input ] && ! kill -0 $app 2>/dev/null"
echo $bad > "$out/result"
exit $bad
