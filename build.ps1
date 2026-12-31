param(
    [switch]$RunTests,
    [switch]$Clean,
    [switch]$NoZip
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$build = Join-Path $root 'build'
$dist = Join-Path $root 'dist\PulsePad'
$compile = Join-Path $root 'scripts\compile.ps1'
if ($Clean) {
    foreach ($target in @($build, (Join-Path $root 'dist'))) {
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
    }
}
foreach ($dir in @($build, $dist, (Join-Path $dist 'assets'))) {
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
}
$app = Join-Path $build 'PulsePad.exe'
& $compile -Target app
if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed (see build\compiler.log).' }
Copy-Item -LiteralPath $app -Destination (Join-Path $dist 'PulsePad.exe') -Force
Copy-Item -LiteralPath (Join-Path $root 'assets\pulsepad.ico') -Destination (Join-Path $dist 'assets\pulsepad.ico') -Force
if (Test-Path -LiteralPath (Join-Path $root 'docs\使用说明.md')) {
    Copy-Item -LiteralPath (Join-Path $root 'docs\使用说明.md') -Destination (Join-Path $dist '使用说明.md') -Force
}
Write-Host ('Built: ' + $app + ' (' + (Get-Item -LiteralPath $app).Length + ' bytes)')
if (-not (Test-Path (Join-Path $dist 'data'))) { New-Item -ItemType Directory -Path (Join-Path $dist 'data') | Out-Null }
$keep = Join-Path $dist 'data\.gitkeep'
if (-not (Test-Path $keep)) { [System.IO.File]::WriteAllText($keep, '', (New-Object System.Text.UTF8Encoding($false))) }
if (-not $NoZip) {
    $zip = Join-Path (Join-Path $root 'dist') 'PulsePad-1.0.0-win-x64.zip'
    if (Test-Path $zip) { Remove-Item -LiteralPath $zip -Force }
    # dist\PulsePad contains only public payload entries; runtime data lives in its ignored data\ folder.
    # Never include local profile JSON or logs in the archive.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $staging = Join-Path $build 'release-payload'
    if (Test-Path $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $staging 'assets'),(Join-Path $staging 'data') -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $dist 'PulsePad.exe') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $dist '使用说明.md') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $dist 'assets\pulsepad.ico') -Destination (Join-Path $staging 'assets') -Force
    [System.IO.File]::WriteAllText((Join-Path $staging 'data\.gitkeep'), '', (New-Object System.Text.UTF8Encoding($false)))
    [System.IO.Compression.ZipFile]::CreateFromDirectory($staging, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Write-Host ('Packaged: ' + $zip)
}
if ($RunTests) {
    & $compile -Target tests
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & (Join-Path $build 'PulsePad.Tests.exe') (Join-Path $build 'test-results.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Engine verification failed.' }
    & $compile -Target ui
    if ($LASTEXITCODE -ne 0) { throw 'UI test compilation failed.' }
    $uiDir = Join-Path $build 'ui-smoke'
    if (Test-Path -LiteralPath $uiDir) { Remove-Item -LiteralPath $uiDir -Recurse -Force }
    $ui = Start-Process -FilePath (Join-Path $build 'PulsePad.UiSmoke.exe') -ArgumentList @($uiDir) -PassThru
    if (-not $ui.WaitForExit(30000)) { try { $ui.Kill() } catch {}; throw 'UI verification timed out.' }
    if ($ui.ExitCode -ne 0) {
        $uiLog = Join-Path $uiDir 'ui-smoke.txt'
        if (Test-Path -LiteralPath $uiLog) {
            Write-Host '----- UI smoke failures -----'
            Get-Content -LiteralPath $uiLog -Encoding UTF8 | Where-Object { $_ -match '^\[FAIL\]|^\[ERROR\]|^UI_SMOKE|^window=' } | ForEach-Object { Write-Host $_ }
            Write-Host '----- end UI smoke failures -----'
        }
        throw 'UI verification failed (see build\ui-smoke\ui-smoke.txt).'
    }
    Write-Host 'UI verification passed.'
}
