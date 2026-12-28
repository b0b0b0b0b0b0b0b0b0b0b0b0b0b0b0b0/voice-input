$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content app/VoiceInput.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }
$folder = 'dist/VoiceInput'
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet publish app -c Release --self-contained true -p:DebugType=none -p:ContinuousIntegrationBuild=true -o $folder --nologo -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages: ', ''
$notices = "$folder/licenses"
New-Item -ItemType Directory $notices | Out-Null
Copy-Item licenses/* $notices
Copy-Item LICENSE "$folder/LICENSE.txt"
$onnx = Get-ChildItem "$packages/microsoft.ml.onnxruntime" -Directory | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty FullName
Copy-Item "$onnx/LICENSE" "$notices/OnnxRuntime.txt"
Copy-Item "$onnx/ThirdPartyNotices.txt" "$notices/OnnxRuntime-ThirdParty.txt"
$net = Get-ChildItem "$packages/microsoft.netcore.app.runtime.win-x64" -Directory -Filter '10.*' | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty FullName
Copy-Item "$net/LICENSE.TXT" "$notices/DotNet.txt"
Copy-Item "$net/THIRD-PARTY-NOTICES.TXT" "$notices/DotNet-ThirdParty.txt"
$desktop = Get-ChildItem "$packages/microsoft.windowsdesktop.app.runtime.win-x64" -Directory -Filter '10.*' | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty FullName
Copy-Item "$desktop/LICENSE" "$notices/DotNet-Desktop.txt"
$archive = "dist/VoiceInput-$version-win-x64.zip"
Compress-Archive $folder $archive
Write-Output $archive
