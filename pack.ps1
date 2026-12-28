$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
New-Item -ItemType Directory dist/work | Out-Null
$runtime = @()
$where = "${env:ProgramFiles(x86)}/Microsoft Visual Studio/Installer/vswhere.exe"
if (Test-Path $where) {
    $studio = & $where -latest -products * -property installationPath
    if ($studio) {
        $runtime = @(Get-ChildItem "$studio/VC/Redist/MSVC/*/x64/Microsoft.VC*.CRT/*.dll" |
            Where-Object Name -in 'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll' |
            Sort-Object FullName -Descending | Sort-Object Name -Unique)
    }
}
if ($runtime.Count -ne 4) {
    if ($env:CI) { throw 'Visual C++ runtime not found' }
    Write-Output 'Visual C++ runtime not found, building without it'
}
else {
    New-Item -ItemType Directory dist/work/runtime | Out-Null
    $runtime | Copy-Item -Destination dist/work/runtime
}
dotnet restore app -p:SelfContained=true -p:PublishSingleFile=true -v q --nologo
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages: ', ''
function Find-Package($name, $filter = '*') {
    Get-ChildItem "$packages/$name" -Directory -Filter $filter | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty FullName
}
$onnx = Find-Package 'microsoft.ml.onnxruntime'
$net = Find-Package 'microsoft.netcore.app.runtime.win-x64' '10.*'
$desktop = Find-Package 'microsoft.windowsdesktop.app.runtime.win-x64' '10.*'
$notices = foreach ($file in 'LICENSE', 'LICENSE-ART', 'licenses/NAudio.txt', "$onnx/LICENSE", "$onnx/ThirdPartyNotices.txt", "$net/LICENSE.TXT", "$net/THIRD-PARTY-NOTICES.TXT", "$desktop/LICENSE") {
    "===== $($file.Replace($packages, '').Trim('/\'))"
    [IO.File]::ReadAllText((Resolve-Path $file))
}
[IO.File]::WriteAllText("$PSScriptRoot/dist/work/licenses.txt", ($notices -join "`r`n"))
dotnet publish app -c Release --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:ContinuousIntegrationBuild=true -p:Extras="$PSScriptRoot/dist/work" -o dist/publish --nologo -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$files = @(Get-ChildItem dist/publish -Recurse -File)
if ($files.Count -ne 1) { throw "Extra files: $($files.Name -join ', ')" }
Move-Item dist/publish/VoiceInput.exe dist/VoiceInput.exe
Copy-Item dist/VoiceInput.exe dist/VoiceInput-portable.exe
Get-Item dist/*.exe
