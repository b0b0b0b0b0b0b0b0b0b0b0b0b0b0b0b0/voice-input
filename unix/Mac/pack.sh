#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/../.."
kind=$1
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
app="dist/mac/Voice Input.app"
rm -rf dist/mac
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish unix -c Release -r "osx-$kind" --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:ContinuousIntegrationBuild=true -o dist/mac/publish --nologo -v q
ls -l dist/mac/publish
cp dist/mac/publish/voice-input "$app/Contents/MacOS/"
packages=$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')
minimum=$(for file in dist/mac/publish/voice-input "$packages"/microsoft.ml.onnxruntime/*/runtimes/"osx-$kind"/native/libonnxruntime.dylib; do
	otool -l "$file" | awk '/minos/{print $2} /LC_VERSION_MIN_MACOSX/{old=1} old&&/version/{print $2;old=0}'
done | sort -V | tail -1)
echo "нужна macOS $minimum"
sed -e "s/VERSION/$version/" -e "s/MINIMUM/$minimum/" unix/Mac/package/Info.plist > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist"
cp unix/Mac/package/icon.icns "$app/Contents/Resources/"
for file in LICENSE LICENSE-ART "$packages"/microsoft.ml.onnxruntime/*/LICENSE "$packages"/microsoft.ml.onnxruntime/*/ThirdPartyNotices.txt licenses/Avalonia.txt; do
	echo "===== ${file#"$packages"/}"
	cat "$file"
	echo
done > "$app/Contents/Resources/licenses.txt"
codesign --force -s - "$app"
codesign --verify --strict "$app"
tar -czf "dist/voice-input-mac-$kind.tar.gz" -C dist/mac "Voice Input.app"
