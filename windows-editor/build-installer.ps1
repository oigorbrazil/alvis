param(
    [string] $InnoCompiler = 'ISCC.exe',
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '../dist/windows')
)

$ErrorActionPreference = 'Stop'
$started = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
& (Join-Path $repo 'native-desktop/build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Native desktop build failed.' }
$nativePackage = Join-Path $repo 'skills/coding/assets/native-editor.zip'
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
}
$versionLine = Select-String -LiteralPath (Join-Path $repo 'skills/coding/SKILL.md') -Pattern '^\s+version:\s+"?([0-9.]+)'
if (-not $versionLine) { throw 'Could not read the Alvis version.' }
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
    [IO.File]::WriteAllText($pythonPath, "python313.zip`n.`n..\coding\scripts`npc-libs`n", $utf8)
    # Pinned wheels for the embedded x64 interpreter. Keep their license files and metadata.
    $wheels = @{
        '60/a6/8b149b2c3f2e11aaa1618ef64500b45f50f22c57a977a4dff1aff1f91042/cffi-2.1.1-cp313-cp313-win_amd64.whl' = '1AA5645C30469B09530C4EBCA77EBF8F17618293C58F8549CB1A543A50236E7D'
        '18/83/bf4889a36372945397435ab22b9129de03c8c3c6ae5f511fdb160e97797f/cryptography-51.0.1-cp311-abi3-win_amd64.whl' = '4CFF43C6FDE29ACF0466ADCA952A9BE5832E08FC4486D2E2BC500578B15C4854'
        'b6/ae/315bbeee126a769cbde43cf4908acb4b40408d8bf8bbf334dd7368d8dadf/pycparser-3.12-py3-none-any.whl' = 'A076F3F489B39B43ED13563A1DAFE42447445BEC2E294154EC5C57FCDDA4C85E'
        '1b/6c/c65773d6cab416a64d191d6ee8a8b1c68a09970ea6909d16965d26bfed1e/websockets-15.0.1-cp313-cp313-win_amd64.whl' = 'E09473F095A819042ECB2AB9465AEE615BD9C2028E4EF7D933600A8401C79561'
    }
    foreach ($wheel in $wheels.Keys) {
        $file = Join-Path $inputs ([IO.Path]::GetFileName($wheel))
        Get-Download "https://files.pythonhosted.org/packages/$wheel" $file
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $wheels[$wheel]) { throw "Wheel hash mismatch: $file" }
        [IO.Compression.ZipFile]::ExtractToDirectory($file, (Join-Path $runtime 'pc-libs'))
    }
    & (Join-Path $runtime 'python.exe') -c "import cryptography.x509, websockets.sync.client"
    if ($LASTEXITCODE -ne 0) { throw 'PC sharing libraries unavailable.' }

    & (Join-Path $runtime 'python.exe') (Join-Path $repo 'vps/build.py')
    if ($LASTEXITCODE -ne 0) { throw 'VPS package build failed.' }
    $files = & git -C $repo -c core.quotepath=false ls-files --cached --others --exclude-standard -- 'skills/coding'
    if ($LASTEXITCODE -ne 0 -or -not $files) { throw 'Could not list the Alvis payload.' }
    foreach ($file in $files) {
        if (-not (Test-Path -LiteralPath (Join-Path $repo $file) -PathType Leaf)) { continue }
        $relative = $file.Substring('skills/coding/'.Length)
        $target = Join-Path $payload ('coding/' + $relative)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath (Join-Path $repo $file) -Destination $target
    }
    [IO.File]::WriteAllText((Join-Path $payload 'coding/.coding-opus-installer'), $version, $utf8)
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $payload 'LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'installer_setup.py') -Destination $payload
    $editor = Join-Path $payload 'editor'
    [IO.Compression.ZipFile]::ExtractToDirectory($nativePackage, $editor)
    Copy-Item -LiteralPath (Join-Path $repo 'native-desktop/Alvis.ico') -Destination (Join-Path $stage 'Alvis.ico')

    foreach ($name in $releasePins.Keys) {
        $revision = $releasePins[$name]
        $repository = $name
        $archive = Join-Path $inputs "$repository-$revision.zip"
        Get-Download "https://codeload.github.com/oigorbrazil/$repository/zip/$revision" $archive
        $extract = Join-Path $stage "$name-source"
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $extract)
        # GitHub names this folder after the repository of today, which may have been renamed.
        $commitRoot = (Get-ChildItem -LiteralPath $extract -Directory | Select-Object -First 1).FullName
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
        $marker = @{ repository = "https://github.com/oigorbrazil/$repository.git"; commit = $revision } | ConvertTo-Json -Compress
        [IO.File]::WriteAllText((Join-Path $bundle '.coding-opus-component.json'), $marker, $utf8)
    }

    $built = Join-Path $stage 'built'
    [void][IO.Directory]::CreateDirectory($built)
    [string[]] $compileArgs = @('/Qp', "/DStageDir=$stage", "/DOpusVersion=$version", "/O$built")
    $compileArgs += (Join-Path $PSScriptRoot 'AlvisSetup.iss')
    & $compiler @compileArgs
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup could not build the installer.' }
    & (Join-Path $runtime 'python.exe') (Join-Path $repo 'tools/alvis_release.py') $built $output $started
    if ($LASTEXITCODE -ne 0) { throw 'Could not publish the Alvis installer.' }
    Get-Item -LiteralPath (Join-Path $output 'Alvis-Setup-x64.exe') | Select-Object FullName,Length
} finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stage).Path
    if ([IO.Path]::GetDirectoryName($resolvedStage) -ieq $tempRoot -and
        [IO.Path]::GetFileName($resolvedStage) -match '^coding-opus-setup-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
