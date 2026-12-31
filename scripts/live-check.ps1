# Live acceptance check: launches the real packaged EXE in an isolated data directory and
# drives its controls through native window messages (no keyboard/mouse output is generated).
param([string]$ProjectRoot = (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing;
public static class LiveAcceptance {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    public static IntPtr Find(uint target, string contains) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid == target && IsWindowVisible(h)) { var t = new StringBuilder(512); GetWindowText(h, t, 512); if (t.Length > 0 && t.ToString().Contains(contains)) { found = h; return false; } } return true; }, IntPtr.Zero);
        return found;
    }
    public static List<KeyValuePair<IntPtr, RECT>> Kids(IntPtr parent) {
        var rows = new List<KeyValuePair<IntPtr, RECT>>();
        EnumChildWindows(parent, (h, l) => { RECT r; GetWindowRect(h, out r); rows.Add(new KeyValuePair<IntPtr, RECT>(h, r)); return true; }, IntPtr.Zero);
        return rows;
    }
    public static string Describe(IntPtr parent) {
        RECT pr; GetWindowRect(parent, out pr);
        var sb = new StringBuilder();
        sb.AppendLine("window rect=" + pr.L + "," + pr.T + " " + (pr.R - pr.L) + "x" + (pr.B - pr.T));
        int n = 0;
        EnumChildWindows(parent, (h, l) => {
            RECT r; GetWindowRect(h, out r);
            if (r.R - r.L >= 200 && r.B - r.T >= 80) {
                sb.AppendLine(" child#" + (n++) + " " + (r.R - r.L) + "x" + (r.B - r.T) + " @" + (r.L - pr.L) + "," + (r.T - pr.T));
            } else n++;
            return true;
        }, IntPtr.Zero);
        return sb.ToString();
    }
    public static string Tops(uint target) {
        var sb = new StringBuilder();
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid == target && IsWindowVisible(h)) {
                RECT r; GetWindowRect(h, out r);
                var t = new StringBuilder(256); GetWindowText(h, t, 256);
                sb.AppendLine(" top hwnd=" + h + " '" + t + "' " + (r.R - r.L) + "x" + (r.B - r.T));
            }
            return true;
        }, IntPtr.Zero);
        return sb.ToString();
    }
    public static string Cap(IntPtr h, string path) {
        RECT r; GetWindowRect(h, out r); int w = r.R - r.L, ht = r.B - r.T;
        using (var b = new Bitmap(w, ht)) { using (var g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 0); g.ReleaseHdc(dc); b.Save(path); } }
        return w + "x" + ht;
    }
    public static void Click(IntPtr h, int x, int y) {
        IntPtr lp = (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
        PostMessage(h, 0x0200, IntPtr.Zero, lp); System.Threading.Thread.Sleep(30);
        PostMessage(h, 0x0201, (IntPtr)1, lp); System.Threading.Thread.Sleep(110);
        PostMessage(h, 0x0202, IntPtr.Zero, lp);
    }
    public static RECT GetRect(IntPtr h) { RECT r; GetWindowRect(h, out r); return r; }
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    public static void ClickSync(IntPtr h, int x, int y) {
        IntPtr lp = (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
        SendMessage(h, 0x0200, IntPtr.Zero, lp); System.Threading.Thread.Sleep(40);
        SendMessage(h, 0x0201, (IntPtr)1, lp); System.Threading.Thread.Sleep(150);
        SendMessage(h, 0x0202, IntPtr.Zero, lp);
    }
    public static void PressEnter(IntPtr h) {
        PostMessage(h, 0x0100, (IntPtr)0x0D, IntPtr.Zero); System.Threading.Thread.Sleep(60);
        PostMessage(h, 0x0101, (IntPtr)0x0D, IntPtr.Zero);
    }
    public static bool IsAlive(IntPtr h) { IntPtr res; return SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 2, 700, out res) != IntPtr.Zero; }
}
'@
$root = $ProjectRoot
$exe = Join-Path $root 'dist\PulsePad\PulsePad.exe'
$out = Join-Path $root 'build\live-acceptance'
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Path $out | Out-Null
$app = Start-Process -FilePath $exe -ArgumentList @('--data', $out) -PassThru
$fail = 0
function Check([bool]$ok, [string]$name, [string]$detail = '') {
    if (-not $ok) { $script:fail++ }
    Write-Output (($(if ($ok) { '[PASS] ' } else { '[FAIL] ' })) + $name + $(if ($detail) { ' :: ' + $detail } else { '' }))
}
function Read-Active {
    $j = Get-Content (Join-Path $out 'data\profiles.json') -Raw -Encoding utf8 | ConvertFrom-Json
    return $j.Profiles | Where-Object { $_.Id -eq $j.Settings.ActiveProfileId }
}
try {
    Start-Sleep -Milliseconds 2400
    $app.Refresh()
    $main = [LiveAcceptance]::Find([uint32]$app.Id, 'PulsePad')
    Check ($main -ne [IntPtr]::Zero) 'live packaged window is visible' "hwnd=$main"
    $ws = [math]::Round($app.WorkingSet64 / 1MB, 2); $pr = [math]::Round($app.PrivateMemorySize64 / 1MB, 2)
    Write-Output ("idle: working_set={0} MB private={1} MB threads={2} handles={3}" -f $ws, $pr, $app.Threads.Count, $app.HandleCount)
    $kids = [LiveAcceptance]::Kids($main)
    function Find-Kid([int]$w, [int]$h) { return ($kids | Where-Object { $r = $_.Value; ($r.R - $r.L) -eq $w -and ($r.B - $r.T) -eq $h } | Select-Object -First 1).Key }
    # On a 1024x768 hosted CI desktop Windows clamps the main window, so the mapping body's
    # exact 1080x358 child handle does not exist. The mapping list is the lowest large child
    # inside the right-hand page host (the pad card sits above it and the scroll bar is narrow).
    $body = Find-Kid 1080 358
    if ($null -eq $body -or $body -eq [IntPtr]::Zero) {
        $body = ($kids | Where-Object {
            $r = $_.Value; $w = $r.R - $r.L; $h = $r.B - $r.T
            $w -ge 600 -and $h -ge 150 -and $h -le 500
        } | Sort-Object { $_.Value.T } -Descending | Select-Object -First 1).Key
    }
    $body = [IntPtr]$body
    Check ($null -ne $body -and $body -ne [IntPtr]::Zero) 'mapping list surface is present'
    if ($null -eq $body -or $body -eq [IntPtr]::Zero) {
        Write-Output ('DIAG tops:' + [Environment]::NewLine + [LiveAcceptance]::Tops([uint32]$app.Id))
        Write-Output ('DIAG main:' + [Environment]::NewLine + [LiveAcceptance]::Describe($main))
        [void][LiveAcceptance]::Cap($main, (Join-Path $out '00-main-diag.png'))
        throw 'Could not locate the mapping list surface.'
    }
    $bodyRect = ($kids | Where-Object { $_.Key -eq $body } | Select-Object -First 1).Value
    $bodyW = $bodyRect.R - $bodyRect.L
    $shiftTabX = [int]($bodyW * 230 / 1080)
    $manageX = [int]($bodyW * 994 / 1080)

    # Switch to Shift tab: the empty-state hint should be visible, then open the manager.
    [LiveAcceptance]::Click($body, $shiftTabX, 20); Start-Sleep -Milliseconds 450
    [void][LiveAcceptance]::Cap($main, (Join-Path $out '01-shift-empty.png'))
    [LiveAcceptance]::Click($body, $manageX, 20); Start-Sleep -Milliseconds 650
    $dlg = [LiveAcceptance]::Find([uint32]$app.Id, 'Shift 激活键')
    Check ($dlg -ne [IntPtr]::Zero) 'clicking “+ 添加激活键…” opens the Shift manager'
    if ($dlg -ne [IntPtr]::Zero) {
        $dk = [LiveAcceptance]::Kids($dlg)
        $grid = ($dk | Where-Object { $r = $_.Value; ($r.R - $r.L) -eq 624 -and ($r.B - $r.T) -eq 392 } | Select-Object -First 1).Key
        $save = ($dk | Where-Object { $r = $_.Value; ($r.R - $r.L) -eq 100 -and ($r.B - $r.T) -eq 40 } | Select-Object -First 1).Key
        [LiveAcceptance]::Click($grid, 266, 66); Start-Sleep -Milliseconds 420
        [void][LiveAcceptance]::Cap($dlg, (Join-Path $out '02-shift-picked-lb.png'))
        [LiveAcceptance]::ClickSync($save, 50, 20); Start-Sleep -Milliseconds 900
        # Synthetic PostMessage clicks can occasionally be coalesced while the dialog is busy
        # painting; retry the same Save click once before treating the dialog as stuck.
        if ([LiveAcceptance]::IsAlive($dlg)) {
            [LiveAcceptance]::ClickSync($save, 50, 20); Start-Sleep -Milliseconds 900
        }
        # On a headless runner the dialog may not be foreground, so WinForms mouse capture can be
        # unavailable and a synthetic mouse-up never raises Click. Enter invokes AcceptButton directly.
        if ([LiveAcceptance]::IsAlive($dlg)) {
            [LiveAcceptance]::PressEnter($save); Start-Sleep -Milliseconds 900
        }
        Check (-not [LiveAcceptance]::IsAlive($dlg)) 'saving closes the Shift manager'
        Check ([LiveAcceptance]::IsAlive($main)) 'main window remains responsive after saving'
        $a = Read-Active
        Check ((@($a.ShiftActivators) -join ',') -eq '4') 'LB is persisted as the active Shift activator (Source 4)' ((@($a.ShiftActivators) -join ','))
        Check (@($a.Mappings | Where-Object { $_.Source -eq 4 }).Count -eq 0) 'LB has no ordinary output while acting as activator'
        [void][LiveAcceptance]::Cap($main, (Join-Path $out '03-after-pick.png'))
        # Reopen: manager must reflect the saved state; toggle LB off and save.
        [LiveAcceptance]::Click($body, $manageX, 20); Start-Sleep -Milliseconds 650
        $dlg2 = [LiveAcceptance]::Find([uint32]$app.Id, '激活键')
        Check ($dlg2 -ne [IntPtr]::Zero) 'manager reopens for further edits'
        if ($dlg2 -ne [IntPtr]::Zero) {
            $dk2 = [LiveAcceptance]::Kids($dlg2)
            [void][LiveAcceptance]::Cap($dlg2, (Join-Path $out '04-reopened-manager.png'))
            $g2 = ($dk2 | Where-Object { $r = $_.Value; ($r.R - $r.L) -eq 624 -and ($r.B - $r.T) -eq 392 } | Select-Object -First 1).Key
            $s2 = ($dk2 | Where-Object { $r = $_.Value; ($r.R - $r.L) -eq 100 -and ($r.B - $r.T) -eq 40 } | Select-Object -First 1).Key
            [LiveAcceptance]::Click($g2, 266, 66); Start-Sleep -Milliseconds 300
            [LiveAcceptance]::ClickSync($s2, 50, 20); Start-Sleep -Milliseconds 900
            if ([LiveAcceptance]::IsAlive($dlg2)) {
                [LiveAcceptance]::ClickSync($s2, 50, 20); Start-Sleep -Milliseconds 900
            }
            if ([LiveAcceptance]::IsAlive($dlg2)) {
                [LiveAcceptance]::PressEnter($s2); Start-Sleep -Milliseconds 900
            }
            $a = Read-Active
            Check (@($a.ShiftActivators).Count -eq 0) 'deselecting LB and saving removes the activator' ((@($a.ShiftActivators) -join ','))
            [void][LiveAcceptance]::Cap($main, (Join-Path $out '05-after-removal.png'))
        }
    }
}
finally {
    if ($app -and -not $app.HasExited) { $app.Kill() }
}
Write-Output ("LIVE_ACCEPTANCE " + $(if ($fail -eq 0) { 'OK' } else { 'FAILED' }) + " failures=$fail")
exit $fail
