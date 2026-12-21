param([string] $Output = (Join-Path $PSScriptRoot '../skills/coding/assets/native-editor.zip'))
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$publish = Join-Path $repo 'dist/native-windows'
& dotnet publish (Join-Path $PSScriptRoot 'Alvis.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $publish --nologo
if ($LASTEXITCODE -ne 0) { throw 'Native publish failed.' }
$package = Join-Path $repo 'dist/native-package'
[void][IO.Directory]::CreateDirectory($package)
Copy-Item -LiteralPath (Join-Path $publish 'Alvis.exe') -Destination (Join-Path $package 'Alvis.exe') -Force
# The package holds two files only, so the licenses of the included components follow the app's own.
$notices = [IO.File]::ReadAllText((Join-Path $repo 'LICENSE')).TrimEnd() + "`n`n---`n`n" + [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.txt'))
# Include the license files shipped with the locked Windows dependencies of System Share.
$manifest = Join-Path $repo 'pc-share/Cargo.toml'
$metadata = & cargo metadata --manifest-path $manifest --format-version 1 --locked --filter-platform x86_64-pc-windows-msvc
if ($LASTEXITCODE -ne 0) { throw 'Could not list System Share dependencies.' }
$licenses = [ordered]@{}
foreach ($crate in ($metadata | ConvertFrom-Json).packages) {
    $files = Get-ChildItem -LiteralPath (Split-Path $crate.manifest_path) -File | Where-Object Name -Match '^(LICEN[CS]E|COPYING|NOTICE)'
    foreach ($file in $files) {
        $text = [IO.File]::ReadAllText($file.FullName).Trim()
        if ($text) { $licenses[$text] = @($licenses[$text]) + "$($crate.name) $($crate.version) · $($file.Name)" }
    }
}
foreach ($entry in $licenses.GetEnumerator()) {
    $notices += "`n`n---`n" + ($entry.Value -join "`n") + "`n`n" + $entry.Key
}
[IO.File]::WriteAllText((Join-Path $package 'LICENSE.txt'), $notices)
Compress-Archive -LiteralPath @((Join-Path $package 'Alvis.exe'), (Join-Path $package 'LICENSE.txt')) -DestinationPath $Output -Force
Get-Item -LiteralPath $Output | Select-Object FullName,Length
