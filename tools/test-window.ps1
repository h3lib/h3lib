# A small window that says what a test run is doing: the step, what it tests, the last check, and when it's safe to play again.
# There is only one, on the second virtual desktop, where the game is too: a new run's window takes the place of the last one.
# It runs as its own process and only reads two files, so closing it does nothing to the test. It never takes the keyboard.
# Dot-source this file, then:
#   Start-TestWindow <log> <title> <about> <seconds at most> [<text in the log that ends it>]     Set-TestStatus <log> <text>     Stop-TestWindow <log> <good?> <text>
# The steps come from the game's log, from any mod that writes them like apptest:
#   [AppTest] now testing 4/17 sound: GameSound at places in the world      [AppTest] ok: ...      [AppTest] FAILED: ...
# With a good end it closes by itself after half a minute; otherwise it stays.
param([string]$WindowForLog, [string]$WindowId)

function Set-TestStatus([string]$Log, [string]$Text, [string]$Kind = 'now') {
    # A test must never fail because of its window.
    try { [IO.File]::AppendAllText("$Log.status.txt", "${Kind}: $Text`r`n") } catch { Write-Host "test window: $($_.Exception.Message)" }
}
function Start-TestWindow([string]$Log, [string]$Title, [string]$About, [int]$Limit, [string]$StopOn = '[AppTest] app test done') {
    try {
        Remove-Item "$Log.status.txt" -ErrorAction SilentlyContinue
        Set-TestStatus $Log $Title 'title'
        Set-TestStatus $Log $About 'about'
        Set-TestStatus $Log $Limit 'limit'
        Set-TestStatus $Log $StopOn 'stopon'
        Set-TestStatus $Log $PID 'owner'
        Set-TestStatus $Log (Get-Date).Ticks 'start'
        Set-TestStatus $Log 'Getting ready: installing the test mods and starting the game'
        $id = [guid]::NewGuid().ToString()
        [IO.File]::WriteAllText("$PSScriptRoot\..\test-backup\window.txt", $id)
        Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\test-window.ps1`"", '-WindowForLog', "`"$Log`"", '-WindowId', $id
    } catch { Write-Host "no test window: $($_.Exception.Message)" }
}
function Stop-TestWindow([string]$Log, [bool]$Good, [string]$Text) { Set-TestStatus $Log $Text $(if ($Good) { 'good' } else { 'bad' }) }

if (-not $WindowForLog) { return }

. "$PSScriptRoot\test-lock.ps1"
. "$PSScriptRoot\quiet-window.ps1"
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System.Runtime.InteropServices;
using System.Windows.Forms;
public class QuietForm : Form
{
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();   // or Windows stretches it, and the text is blurry
    protected override bool ShowWithoutActivation { get { return true; } }
    // Never active, and on top. Not a tool window (0x80): Windows can't move those to another desktop.
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x8; return p; } }
}
'@
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

[void][QuietForm]::SetProcessDPIAware()
$g = [Drawing.Graphics]::FromHwnd([IntPtr]::Zero); $scale = $g.DpiX / 96; $g.Dispose()

$white = [Drawing.Color]::FromArgb(235, 235, 235); $grey = [Drawing.Color]::FromArgb(160, 160, 160)
$green = [Drawing.Color]::FromArgb(120, 200, 130); $red = [Drawing.Color]::FromArgb(240, 120, 110)
$form = New-Object QuietForm
$form.FormBorderStyle = 'FixedSingle'
$form.MaximizeBox = $form.MinimizeBox = $form.ShowIcon = $false
$form.Opacity = 0   # until it is on its desktop
$form.StartPosition = 'Manual'
$form.BackColor = [Drawing.Color]::FromArgb(24, 24, 24)
$form.ClientSize = New-Object Drawing.Size ([int](400 * $scale)), ([int](256 * $scale))
$area = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
# Windows' notifications come at the bottom right.
$form.Location = New-Object Drawing.Point ($area.Right - $form.Width - 12), ($area.Top + 12)
function Add-Line([int]$Top, [int]$Height, [single]$Size, $Color, [string]$Style = 'Regular') {
    $l = New-Object Windows.Forms.Label
    $l.SetBounds(12 * $scale, $Top * $scale, 376 * $scale, $Height * $scale)
    $l.Font = [Drawing.Font]::new('Segoe UI', $Size, [Drawing.FontStyle]$Style)
    $l.ForeColor = $Color
    $l.AutoEllipsis = $true
    $l.UseMnemonic = $false
    $form.Controls.Add($l)
    $l
}
$about = Add-Line 10 18 9 $grey
$step = Add-Line 32 24 12 $white 'Bold'
$what = Add-Line 60 52 9.75 $white
$last = Add-Line 118 34 9 $grey
$count = Add-Line 158 18 9 $grey
$fail = Add-Line 178 18 9 $red
$next = Add-Line 202 18 9 $grey
$note = Add-Line 226 18 9 $white

$s = @{ logs = @($WindowForLog); looked = $null; tries = 0; offsets = @{}; rest = @{}; ok = 0; failed = 0; limit = 0; stopOn = ''; owner = 0; start = Get-Date; end = $null; good = $false; tests = $false }

# The new whole lines of a file that something else is writing, or may delete.
function Read-New([string]$Path) {
    if (-not (Test-Path $Path)) { return }
    if (-not $s.offsets.ContainsKey($Path)) { $s.offsets[$Path] = 0; $s.rest[$Path] = '' }
    $f = New-Object IO.FileStream $Path, 'Open', 'Read', 'ReadWrite, Delete'
    try {
        if ($f.Length -lt $s.offsets[$Path]) { $s.offsets[$Path] = 0; $s.rest[$Path] = '' }
        [void]$f.Seek($s.offsets[$Path], 'Begin')
        $bytes = New-Object byte[] ($f.Length - $f.Position)
        $n = $f.Read($bytes, 0, $bytes.Length)
        $s.offsets[$Path] += $n
    } finally { $f.Dispose() }
    # Latin-1 keeps every byte, so a letter cut in two by the end of the file is whole again next time.
    $lines = ($s.rest[$Path] + [Text.Encoding]::GetEncoding(28591).GetString($bytes, 0, $n)) -split "`r?`n"
    $s.rest[$Path] = $lines[-1]
    for ($i = 0; $i -lt $lines.Count - 1; $i++) { [Text.Encoding]::UTF8.GetString([Text.Encoding]::GetEncoding(28591).GetBytes($lines[$i])) }
}

function Read-Logs {
    # An older run with the same number leaves its log until the game starts.
    foreach ($log in $s.logs) {
        if (-not (Test-Path $log) -or (Get-Item $log).LastWriteTime -lt $s.start) { continue }
        foreach ($line in Read-New $log) {
            if ($s.stopOn -and $line.Contains($s.stopOn)) {
                # An exception in a test counts as failed without a line of its own.
                if ($line -match 'done, (\d+) failed') { $s.failed = [Math]::Max($s.failed, [int]$Matches[1]) }
                $s.tests = $true; $step.Text = 'Tests done'; $what.Text = 'Closing the game and putting the save back'; $last.Text = ''
            }
            if ($line -cnotmatch '\[\w+\] (now testing|ok: |FAILED: )(.*)') { continue }
            $kind, $text = $Matches[1], $Matches[2]
            if ($kind -eq 'ok: ') { $s.ok++; $last.Text = "Passed: $text" }
            elseif ($kind -eq 'FAILED: ') { $s.failed++; $fail.Text = "Failed: $text" }
            elseif ($text -match '^ (\d+)/(\d+) ([^:]+): (.*)') { $step.Text = "Step $($Matches[1]) of $($Matches[2]): $($Matches[3])"; $what.Text = "Testing: $($Matches[4])" }
        }
    }
}

function Set-End([bool]$Good, [string]$Text) {
    Read-Logs   # the last lines often come together with the end
    $s.end = Get-Date
    $s.good = $Good -and $s.tests -and $s.failed -eq 0
    $step.Text = if ($s.good) { if ($s.ok) { 'Finished, all passed' } else { 'Finished' } } elseif ($s.failed) { "Finished, $($s.failed) failed" } elseif ($Good) { 'Ended before the tests were done' } else { 'Look at this' }
    $step.ForeColor = if ($s.good) { $green } else { $red }
    $what.Text = $Text
    $last.Text = $next.Text = ''
    $waiting = @(Get-TestQueue | Where-Object state -eq 'waiting' | ForEach-Object { $_.who })
    $note.Text = if (-not $Good) { "Don't start the game before this is sorted out." } elseif ($waiting) { "Not free yet: $($waiting[0]) tests next." } else { 'You can play again.' }
    $note.ForeColor = if ($Good -and $waiting) { $white } elseif ($Good) { $green } else { $red }
}

function Update-Window {
    if ([IO.File]::ReadAllText("$PSScriptRoot\..\test-backup\window.txt") -ne $WindowId) { $form.Close(); return }
    # Windows knows it only a moment after it is made. With one desktop it stays on that.
    if ($form.Opacity -eq 0 -and $form.Visible -and ((Move-ToSecondDesktop $PID -Always) -or ++$s.tries -ge 10)) { $form.Opacity = 1 }
    foreach ($line in Read-New "$WindowForLog.status.txt") {
        $kind, $text = $line -split ': ', 2
        switch ($kind) {
            'title' { $form.Text = $text }
            'about' { $about.Text = $text }
            'limit' { $s.limit = [int]$text }
            'stopon' { $s.stopOn = $text }
            'also' { $s.logs += $text }
            'start' { $s.start = New-Object DateTime ([long]$text) }
            'owner' { $s.owner = [int]$text }
            'now' { $step.Text = 'Please wait'; $what.Text = $text; $last.Text = '' }
            'good' { Set-End $true $text }
            'bad' { Set-End $false $text }
        }
    }
    if (-not $s.end) {
        Read-Logs
        if ($s.owner -and -not (Get-Process -Id $s.owner -ErrorAction SilentlyContinue)) {
            foreach ($line in Read-New "$WindowForLog.status.txt") { if ($line -match '^(good|bad): (.*)') { Set-End ($Matches[1] -eq 'good') $Matches[2] } }
            if (-not $s.end) { Set-End $false 'The test script was stopped, so the save, mods and settings may not be back. Ask the agent to clean up.' }
        }
        if (-not $s.looked -or ((Get-Date) - $s.looked).TotalSeconds -gt 3) {
            $s.looked = Get-Date
            $line = @(Get-TestQueue | Where-Object state -eq 'waiting' | ForEach-Object { $_.who })
            $next.Text = if ($line) { "Next: $($line -join ', ')" } else { '' }
        }
        $gone = (Get-Date) - $s.start
        $count.Text = "{0} passed, {1} failed    {2}:{3:00}, the game is stopped after {4}:{5:00}" -f $s.ok, $s.failed, [Math]::Floor($gone.TotalMinutes), $gone.Seconds, [Math]::Floor($s.limit / 60), ($s.limit % 60)
    }
    elseif ($s.good -and ((Get-Date) - $s.end).TotalSeconds -gt 30) { $form.Close() }
}

$note.Text = "Please don't start or close Venture until this says finished."
$timer = New-Object Windows.Forms.Timer
$timer.Interval = 300
$timer.add_Tick({ try { Update-Window } catch { $last.Text = "test window: $($_.Exception.Message)" } })
$timer.Start()
[Windows.Forms.Application]::Run($form)
