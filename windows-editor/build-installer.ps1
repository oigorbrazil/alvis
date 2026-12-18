param(
    [string] $InnoCompiler = 'ISCC.exe',
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '../dist/windows')
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath (Join-Path $repo 'native-desktop/OpusAgent.csproj') -PathType Leaf) {
    & (Join-Path $repo 'native-desktop/build.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Native desktop build failed.' }
}
$nativePackage = Join-Path $repo 'skills/coding/assets/native-editor.zip'
$nativeEditor = Test-Path -LiteralPath $nativePackage -PathType Leaf
if (Test-Path -LiteralPath $InnoCompiler -PathType Leaf) {
    $compiler = (Resolve-Path -LiteralPath $InnoCompiler).Path
} else {
    $compiler = (Get-Command $InnoCompiler -CommandType Application).Source
}

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression.FileSystem

$pythonVersion = '3.13.17'
$pythonHash = '9E35319BFFEDAB8B36AD44D8F377CB4F1733BCEC257A0B6D04D94F01486DDB38'
$releasePins = [ordered]@{
    'alvis-memory' = '6f81b93e95f291bc69ab9bfeb08e3543bc74fbf6'
    'orchestration-opus' = '56f02aea77c87f401795dc57513bf7269eae6dc2'
}
$versionLine = Select-String -LiteralPath (Join-Path $repo 'skills/coding/SKILL.md') -Pattern '^\s+version:\s+"?([0-9.]+)'
if (-not $versionLine) { throw 'Could not read the Opus Agent version.' }
$version = $versionLine.Matches[0].Groups[1].Value
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
$stage = Join-Path $tempRoot ('coding-opus-setup-' + [Guid]::NewGuid().ToString('N'))
$inputs = Join-Path $tempRoot 'coding-opus-installer-inputs'
$payload = Join-Path $stage 'payload'
$utf8 = [Text.UTF8Encoding]::new($false)

function Get-Download([string] $Url, [string] $Destination) {
    if (-not (Test-Path -LiteralPath $Destination -PathType Leaf)) {
        $partial = $Destination + '.' + [Guid]::NewGuid().ToString('N') + '.part'
        try {
            & curl.exe --fail --silent --show-error --location --retry 2 --max-time 90 --output $partial $Url
            if ($LASTEXITCODE -ne 0) { throw "Could not download $Url" }
            Move-Item -LiteralPath $partial -Destination $Destination
        } finally {
            if (Test-Path -LiteralPath $partial -PathType Leaf) { Remove-Item -LiteralPath $partial }
        }
    }
}

[void][IO.Directory]::CreateDirectory($payload)
[void][IO.Directory]::CreateDirectory($inputs)
try {
    $pythonPackage = Join-Path $inputs "python-$pythonVersion-embed-amd64.zip"
    Get-Download "https://www.python.org/ftp/python/$pythonVersion/python-$pythonVersion-embed-amd64.zip" $pythonPackage
    if ((Get-FileHash -LiteralPath $pythonPackage -Algorithm SHA256).Hash -ne $pythonHash) {
        throw "Python package hash does not match the Python Software Foundation release: $pythonPackage"
    }
    $runtime = Join-Path $payload 'runtime'
    [IO.Compression.ZipFile]::ExtractToDirectory($pythonPackage, $runtime)
    $pythonPath = Join-Path $runtime 'python313._pth'
    [IO.File]::WriteAllText($pythonPath, "python313.zip`n.`n..\coding\scripts`n", $utf8)

    if (-not $nativeEditor) {
    $webview = Join-Path $inputs 'MicrosoftEdgeWebview2Setup.exe'
    Get-Download 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' $webview
    $signature = Get-AuthenticodeSignature -LiteralPath $webview
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'CN=Microsoft Corporation') {
        throw "WebView2 bootstrapper signature is not from Microsoft: $($signature.Status)"
    }
    Copy-Item -LiteralPath $webview -Destination $stage
    }

    $files = & git -C $repo -c core.quotepath=false ls-files --cached --others --exclude-standard -- 'skills/coding'
    if ($LASTEXITCODE -ne 0 -or -not $files) { throw 'Could not list the Opus Agent payload.' }
    foreach ($file in $files) {
        if ($nativeEditor -and $file -eq 'skills/coding/assets/windows-editor.zip') { continue }
        $relative = $file.Substring('skills/coding/'.Length)
        $target = Join-Path $payload ('coding/' + $relative)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath (Join-Path $repo $file) -Destination $target
    }
    [IO.File]::WriteAllText((Join-Path $payload 'coding/.coding-opus-installer'), $version, $utf8)
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $payload 'LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'installer_setup.py') -Destination $payload
    $editor = Join-Path $payload 'editor'
    $editorPackage = if ($nativeEditor) { $nativePackage } else { Join-Path $repo 'skills/coding/assets/windows-editor.zip' }
    [IO.Compression.ZipFile]::ExtractToDirectory($editorPackage, $editor)
    $icon = [Drawing.Icon]::ExtractAssociatedIcon((Join-Path $editor 'Opus Agent.exe'))
    $iconFile = [IO.File]::Create((Join-Path $stage 'CodingOpus.ico'))
    try {
        $icon.Save($iconFile)
    } finally {
        $iconFile.Dispose()
        $icon.Dispose()
    }

    foreach ($name in $releasePins.Keys) {
        $revision = $releasePins[$name]
        $archive = Join-Path $inputs "$name-$revision.zip"
        Get-Download "https://codeload.github.com/oigorbrazil/$name/zip/$revision" $archive
        $extract = Join-Path $stage "$name-source"
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $extract)
        $commitRoot = Join-Path $extract "$name-$revision"
        $bundle = Join-Path $payload "components/$name"
        if (-not (Test-Path -LiteralPath (Join-Path $commitRoot "skills/$name/SKILL.md") -PathType Leaf)) {
            throw "Missing skill in $name at $revision"
        }
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $bundle))
        Copy-Item -LiteralPath (Join-Path $commitRoot "skills/$name") -Destination $bundle -Recurse
        Copy-Item -LiteralPath (Join-Path $commitRoot 'LICENSE') -Destination $bundle
        if (Test-Path -LiteralPath (Join-Path $commitRoot 'licenses') -PathType Container) {
            Copy-Item -LiteralPath (Join-Path $commitRoot 'licenses') -Destination $bundle -Recurse
        }
        $marker = @{ repository = "https://github.com/oigorbrazil/$name.git"; commit = $revision } | ConvertTo-Json -Compress
        [IO.File]::WriteAllText((Join-Path $bundle '.coding-opus-component.json'), $marker, $utf8)
    }

    [void][IO.Directory]::CreateDirectory($output)
    [string[]] $compileArgs = @('/Qp', "/DStageDir=$stage", "/DOpusVersion=$version", "/O$output")
    if ($nativeEditor) { $compileArgs += '/DNativeEditor=1' }
    $compileArgs += (Join-Path $PSScriptRoot 'CodingOpusSetup.iss')
    & $compiler @compileArgs
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup could not build the installer.' }
    Get-Item -LiteralPath (Join-Path $output 'Opus-Agent-Setup-x64.exe') | Select-Object FullName,Length
} finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stage).Path
    if ([IO.Path]::GetDirectoryName($resolvedStage) -ieq $tempRoot -and
        [IO.Path]::GetFileName($resolvedStage) -match '^coding-opus-setup-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
