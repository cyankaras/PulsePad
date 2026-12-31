param([string]$Target = 'app', [string]$OutFile = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $csc
$build = Join-Path $root 'build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
$refs = @('mscorlib.dll','System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll') | ForEach-Object { '/r:' + (Join-Path $framework $_) }
$core = @('Core.cs','Native.cs','Runtime.cs') | ForEach-Object { Join-Path $root "src\$_" }
$ui = @('AssemblyInfo.cs','Theme.cs','BufferedPanel.cs','MappingPage.cs','Dialogs.cs','MainForm.cs','Program.cs') | ForEach-Object { Join-Path $root "src\$_" }
if ($Target -eq 'app') {
    $sources = $core + $ui
    $kind = '/target:winexe'
    if (-not $OutFile) { $OutFile = Join-Path $build 'PulsePad.exe' }
} elseif ($Target -eq 'tests') {
    $sources = $core + @((Join-Path $root 'tests\TestRunner.cs'))
    $kind = '/target:exe'
    if (-not $OutFile) { $OutFile = Join-Path $build 'PulsePad.Tests.exe' }
} elseif ($Target -eq 'ui') {
    $sources = $core + $ui + @((Join-Path $root 'tests\UiSmoke.cs'))
    $kind = '/target:exe'
    if (-not $OutFile) { $OutFile = Join-Path $build 'PulsePad.UiSmoke.exe' }
} else { throw 'Unknown target' }
$all = @('/nologo','/optimize+','/warn:4','/utf8output','/codepage:65001','/nostdlib+','/noconfig','/nowarn:0168,0649,0414',$kind,"/out:$OutFile") + $refs + $sources
if ($Target -eq 'ui') { $all = @('/main:PulsePad.UiSmoke.UiSmoke') + $all }
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $csc
$psi.Arguments = ($all | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
$psi.UseShellExecute = $false
$psi.RedirectStandardError = $true
$psi.RedirectStandardOutput = $true
$psi.StandardErrorEncoding = [Text.Encoding]::UTF8
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$p = [System.Diagnostics.Process]::Start($psi)
$errTask = $p.StandardError.ReadToEndAsync()
$outTask = $p.StandardOutput.ReadToEndAsync()
$p.WaitForExit()
$text = $errTask.GetAwaiter().GetResult() + $outTask.GetAwaiter().GetResult()
$text | Out-File -LiteralPath (Join-Path $build 'compiler.log') -Encoding utf8
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Write-Output $text
exit $p.ExitCode
