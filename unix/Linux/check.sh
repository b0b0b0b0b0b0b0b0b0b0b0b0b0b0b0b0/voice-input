#!/bin/bash
set -uo pipefail
out=dist/shots
mkdir -p "$out"
data=$HOME/.local/share/voice-input
bad=0
check() { if eval "$2"; then echo "верно: $1"; else echo "ОШИБКА: $1"; bad=1; fi; }
shot() { import -window root "$out/$1.png"; }

sudo apt-get install -y -q ./dist/voice-input.deb >/dev/null
check "пакет поставился" "command -v voice-input >/dev/null"
voice-input --download
check "модель скачалась" "[ $? = 0 ]"
espeak-ng -v ru -s 130 -w "$out/voice22.wav" "Привет, это проверка голосового ввода. Сегодня хорошая погода, и мы идём гулять. Потом вернёмся домой и будем пить чай."
sox "$out/voice22.wav" -r 16000 -c 1 -b 16 "$out/voice.wav"
voice-input --recognize "$out/voice.wav" | tee "$out/direct.txt"
pulseaudio --start --exit-idle-time=-1
sleep 2
pactl load-module module-null-sink sink_name=room >/dev/null
pactl set-default-sink room
pactl set-default-source room.monitor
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
voice-input >"$out/app.log" 2>&1 &
app=$!
sleep 6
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
check "в поле то же, что распознано" "[ \"\$(tr -d ' \n' < $out/field.txt)\" = \"\$(head -1 $out/direct.txt | tr -d ' \n')\" ]"
check "буфер вернулся" "[ \"\$(xclip -selection clipboard -o)\" = 'было до' ]"
check "автозапуск" "[ -f $HOME/.config/autostart/voice-input.desktop ]"
check "без ошибок" "[ ! -s $data/errors.log ]"
cat "$data/errors.log" "$out/app.log" 2>/dev/null
sudo apt-get remove -y -q voice-input >/dev/null
check "удалилась" "[ ! -e /usr/bin/voice-input ] && ! kill -0 $app 2>/dev/null"
exit $bad
