param([string] $Output = (Join-Path $PSScriptRoot '../skills/coding/assets/native-editor.zip'))
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$publish = Join-Path $repo 'dist/native-windows'
& dotnet publish (Join-Path $PSScriptRoot 'OpusAgent.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $publish --nologo
if ($LASTEXITCODE -ne 0) { throw 'Native publish failed.' }
$package = Join-Path $repo 'dist/native-package'
[void][IO.Directory]::CreateDirectory($package)
Copy-Item -LiteralPath (Join-Path $publish 'Opus Agent Native.exe') -Destination (Join-Path $package 'Opus Agent.exe') -Force
Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $package 'LICENSE.txt') -Force
Compress-Archive -LiteralPath @((Join-Path $package 'Opus Agent.exe'), (Join-Path $package 'LICENSE.txt')) -DestinationPath $Output -Force
Get-Item -LiteralPath $Output | Select-Object FullName,Length
