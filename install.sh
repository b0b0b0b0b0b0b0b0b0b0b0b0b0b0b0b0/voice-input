#!/bin/bash
set -euo pipefail

FROM="${VOICE_INPUT_FROM:-https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/latest/download}"
TMP=""

cleanup() { if [ -n "$TMP" ]; then rm -rf "$TMP"; fi; }
die() { printf '✖ %s\n' "$1" >&2; exit 1; }
get() { curl -fL --progress-bar -o "$TMP/$1" "$FROM/$1" || die "Не получилось скачать. Проверь интернет и попробуй ещё раз."; }

linux() {
	command -v apt-get >/dev/null || die "Пока есть только пакет для Ubuntu и Debian."
	[ "$(dpkg --print-architecture)" = amd64 ] || die "Нужен обычный 64-битный компьютер, x64."
	echo "Качаю голосовой ввод…"
	get voice-input.deb
	chmod 755 "$TMP"
	echo "Ставлю, нужен пароль от компьютера…"
	sudo apt-get install -y "$TMP/voice-input.deb" </dev/null || die "Пакет не поставился. Обнови список: sudo apt update, и повтори."
	echo "✔ Готово. Программа есть в меню: «Голосовой ввод»."
	if [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]; then
		nohup voice-input >/dev/null 2>&1 </dev/null &
	fi
}

mac() {
	local kind=x64 app="Voice Input.app" dest=/Applications
	if [ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" = 1 ]; then kind=arm64; fi
	echo "Качаю голосовой ввод…"
	get "voice-input-mac-$kind.tar.gz"
	tar -xzf "$TMP/voice-input-mac-$kind.tar.gz" -C "$TMP"
	local need have
	need="$(defaults read "$TMP/$app/Contents/Info" LSMinimumSystemVersion)"
	have="$(sw_vers -productVersion)"
	[ "$(printf '%s\n%s\n' "$need" "$have" | sort -V | head -1)" = "$need" ] || die "Нужна macOS $need или новее, а здесь $have."
	[ -w "$dest" ] || { dest="$HOME/Applications"; mkdir -p "$dest"; }
	if pkill -f "$app/Contents/MacOS/voice-input"; then sleep 2; fi
	rm -rf "$dest/$app"
	ditto "$TMP/$app" "$dest/$app"
	xattr -dr com.apple.quarantine "$dest/$app" 2>/dev/null || true
	tccutil reset Accessibility io.github.b0b0b0.voice-input >/dev/null 2>&1 || true
	echo "✔ Готово: $dest/$app"
	open "$dest/$app"
}

main() {
	TMP="$(mktemp -d)"
	trap cleanup EXIT
	case "$(uname -s)" in
		Linux) linux ;;
		Darwin) mac ;;
		*) die "Для Windows скачай VoiceInput.exe со страницы программы." ;;
	esac
}

main "$@"
