#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
root=dist/deb
rm -rf "$root"
mkdir -p "$root"/{DEBIAN,usr/bin,usr/lib/voice-input,usr/lib/udev/rules.d,usr/lib/modules-load.d,usr/share/applications,usr/share/icons/hicolor/64x64/apps,usr/share/doc/voice-input}
dotnet publish unix -c Release -r linux-x64 --self-contained true -p:DebugType=none -p:ContinuousIntegrationBuild=true -o "$root/usr/lib/voice-input" --nologo -v q
ln -s ../lib/voice-input/voice-input "$root/usr/bin/voice-input"
cp unix/Linux/package/voice-input.desktop "$root/usr/share/applications/"
cp unix/Linux/package/70-voice-input.rules "$root/usr/lib/udev/rules.d/"
echo uinput > "$root/usr/lib/modules-load.d/voice-input.conf"
cp app/Assets/idle.png "$root/usr/share/icons/hicolor/64x64/apps/voice-input.png"
packages=$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')
for file in LICENSE LICENSE-ART "$packages"/microsoft.ml.onnxruntime/*/LICENSE "$packages"/microsoft.ml.onnxruntime/*/ThirdPartyNotices.txt licenses/Avalonia.txt; do
	echo "===== ${file#"$packages"/}"
	cat "$file"
	echo
done > "$root/usr/share/doc/voice-input/copyright"
find "$root" -type d -exec chmod 755 {} +
find "$root" -type f -exec chmod 644 {} +
chmod 755 "$root/usr/lib/voice-input/voice-input"
install -m 755 unix/Linux/package/postinst unix/Linux/package/prerm "$root/DEBIAN/"
cat > "$root/DEBIAN/control" <<END
Package: voice-input
Version: $version
Architecture: amd64
Maintainer: b0b0b0 <noreply@github.com>
Installed-Size: $(du -sk "$root/usr" | cut -f1)
Depends: libc6 (>= 2.31), libstdc++6, libx11-6, libxext6, libxtst6, libxrandr2, libxi6, libxcursor1, libice6, libsm6, libfontconfig1, xclip, pulseaudio-utils, xdg-utils, procps
Section: utils
Priority: optional
Homepage: https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input
Description: Голосовой ввод в любое поле любой программы
END
dpkg-deb --root-owner-group -Zxz --build "$root" dist/voice-input.deb
