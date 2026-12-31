# CI helper (UTF-8 with BOM so Windows PowerShell parses Chinese literals correctly).
# Packages the public portable payload and refreshes the report copies in reports\.
param([string]$ProjectRoot = (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)))
$ErrorActionPreference = 'Stop'
$root = $ProjectRoot
$dist = Join-Path $root 'dist\PulsePad'
$dataDir = Join-Path $dist 'data'
if (-not (Test-Path $dataDir)) { New-Item -ItemType Directory -Path $dataDir -Force | Out-Null }
Get-ChildItem -LiteralPath $dataDir -Force | Where-Object { $_.Name -ne '.gitkeep' } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
$keep = Join-Path $dataDir '.gitkeep'
if (-not (Test-Path $keep)) { [System.IO.File]::WriteAllText($keep, '', (New-Object System.Text.UTF8Encoding($false))) }
$version = if ($env:GITHUB_REF -like 'refs/tags/v*') { $env:GITHUB_REF.Substring(11) } else { '1.0.0' }
$zip = Join-Path $root ("dist\PulsePad-$version-win-x64.zip")
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
# Build from the same public payload staging directory the local build uses.
$staging = Join-Path $root 'build\release-payload'
if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $staging 'assets'),(Join-Path $staging 'data') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $dist 'PulsePad.exe') -Destination $staging -Force
Copy-Item -LiteralPath (Join-Path $dist '使用说明.md') -Destination $staging -Force
Copy-Item -LiteralPath (Join-Path $dist 'assets\pulsepad.ico') -Destination (Join-Path $staging 'assets') -Force
[System.IO.File]::WriteAllText((Join-Path $staging 'data\.gitkeep'), '', (New-Object System.Text.UTF8Encoding($false)))
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($staging, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Copy-Item -LiteralPath (Join-Path $root 'build\test-results.txt') -Destination (Join-Path $root 'reports\功能测试结果.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'build\ui-smoke\ui-smoke.txt') -Destination (Join-Path $root 'reports\界面测试结果.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'build\live-acceptance.txt') -Destination (Join-Path $root 'reports\实机窗口验收.txt') -Force
Write-Output ("Packaged: " + $zip + " (" + (Get-Item -LiteralPath $zip).Length + " bytes)")
