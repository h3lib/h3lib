# Watch a test run from a free camera, in a window on the first desktop, where the owner is. The mod csharp\freecam draws it. Dot-source it, then:
#   Start-Freecam <ModData folder> [-Installed]     puts the mod in (not with -Installed) and opens the window
#   Stop-Freecam <ModData folder>                   closes the window and takes out the mod and its files. Before the mods are compared.
# The window talks to the mod only, through files in ModData: the game doesn't get your keys or mouse.
param([string]$FreecamFolder, [string]$FreecamId, [int]$FreecamOwner)

function Start-Freecam([string]$ModData, [switch]$Installed) {
    # A test must never fail because of its camera.
    try {
        $mod = "$PSScriptRoot\..\csharp\freecam"
        if (-not $Installed) {
            if (-not (Test-Path "$mod\build\libtestfreecam.so")) { Write-Host 'no free camera: build csharp\freecam first'; return }
            New-Item -ItemType Directory -Force "$ModData\Mods\testfreecam" | Out-Null
            Copy-Item "$mod\build\libtestfreecam.so", "$mod\mod.json" "$ModData\Mods\testfreecam\" -Force
            Copy-Item "$mod\build\libtestfreecam.so" "$ModData\Modloader\early_mods\" -Force
        }
        $id = [guid]::NewGuid().ToString()
        [IO.File]::WriteAllText("$PSScriptRoot\..\test-backup\freecam.txt", $id)
        Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\freecam.ps1`"", '-FreecamFolder', "`"$ModData`"", '-FreecamId', $id, '-FreecamOwner', $PID
        Write-Host 'free camera on'
    } catch { Write-Host "no free camera: $($_.Exception.Message)" }
}
function Stop-Freecam([string]$ModData) {
    [IO.File]::WriteAllText("$PSScriptRoot\..\test-backup\freecam.txt", 'none')
    Start-Sleep -Milliseconds 700   # it looks every 50 ms, and mustn't write its file again after this
    $sl2 = Join-Path $ModData '..\..\..\files\h3mp2_sl2\early_mods\libtestfreecam.so'
    foreach ($f in "$ModData\Mods\testfreecam", "$ModData\Modloader\early_mods\libtestfreecam.so", $sl2) { if (Test-Path $f) { Remove-Item $f -Recurse -Force } }
    Remove-Item "$ModData\testfreecam-*" -Force -ErrorAction SilentlyContinue
}

if (-not $FreecamFolder) { return }

. "$PSScriptRoot\quiet-window.ps1"
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

public class CameraForm : Form
{
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    protected override bool ShowWithoutActivation { get { return true; } }

    readonly string folder;
    readonly HashSet<Keys> down = new HashSet<Keys>();
    Image picture;
    int last, count, resets;
    float yaw, pitch, speed = 3;
    bool follow = true;   // until someone flies
    Point dragged;
    DateTime came = DateTime.MinValue;
    public int Pictures;

    public CameraForm(string folder)
    {
        this.folder = folder;
        Text = "H3VR2 test: free camera";
        DoubleBuffered = true;
        KeyPreview = true;
        ShowIcon = false;
        TopMost = true;   // the simulator's window is as big as the screen
        BackColor = Color.FromArgb(24, 24, 24);
        ForeColor = Color.FromArgb(235, 235, 235);
        Font = new Font("Segoe UI", 9);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (down.Add(e.KeyCode))
        {
            if (e.KeyCode == Keys.F) follow = !follow;
            if (e.KeyCode == Keys.R) resets++;
            if ("WASDQE".Contains(e.KeyCode.ToString())) follow = false;
        }
        e.Handled = true;
        Invalidate();
    }
    protected override void OnKeyUp(KeyEventArgs e) { down.Remove(e.KeyCode); }
    protected override void OnDeactivate(EventArgs e) { down.Clear(); base.OnDeactivate(e); }
    protected override void OnMouseDown(MouseEventArgs e) { dragged = e.Location; Activate(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.None) return;
        yaw += (e.X - dragged.X) * 90f / ClientSize.Width;
        pitch += (e.Y - dragged.Y) * 90f / ClientSize.Width;
        dragged = e.Location;
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        speed = Math.Max(0.3f, Math.Min(40, speed * (e.Delta > 0 ? 1.25f : 0.8f)));
        Invalidate();
    }

    float Axis(Keys plus, Keys minus) { return (down.Contains(plus) ? 1 : 0) - (down.Contains(minus) ? 1 : 0); }

    // While it is minimised it says nothing, and the mod stops drawing.
    public void Say()
    {
        if (WindowState == FormWindowState.Minimized) return;
        float s = speed * (down.Contains(Keys.ShiftKey) ? 4 : 1);
        string text = string.Format(CultureInfo.InvariantCulture, "{0} {1:0.###} {2:0.###} {3:0.###} {4:0.###} {5:0.###} {6} {7} ;",
            ++count, Axis(Keys.D, Keys.A) * s, Axis(Keys.E, Keys.Q) * s, Axis(Keys.W, Keys.S) * s, yaw, pitch, follow ? 1 : 0, resets);
        try
        {
            using (var f = new FileStream(Path.Combine(folder, "testfreecam-in.txt"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] b = Encoding.ASCII.GetBytes(text);
                f.Write(b, 0, b.Length);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // The newest whole picture.
    public void Look()
    {
        byte[] best = null;
        int newest = last;
        for (int i = 0; i < 4; i++)
        {
            try
            {
                byte[] b;
                using (var f = new FileStream(Path.Combine(folder, "testfreecam-" + i + ".jpg"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (f.Length < 100) continue;
                    b = new byte[f.Length];
                    if (f.Read(b, 0, b.Length) != b.Length) continue;
                }
                if (Encoding.ASCII.GetString(b, b.Length - 4, 4) != "CAM!") continue;
                int n = BitConverter.ToInt32(b, b.Length - 8);
                if (n > newest) { newest = n; best = b; }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (best == null)
        {
            if (picture != null && (DateTime.Now - came).TotalSeconds > 2) Invalidate();
            return;
        }
        Image made;
        try { using (var m = new MemoryStream(best, 0, best.Length - 8)) using (var i = Image.FromStream(m)) made = new Bitmap(i); }
        catch (ArgumentException) { return; }
        if (picture != null) picture.Dispose();
        picture = made;
        last = newest;
        came = DateTime.Now;
        Pictures++;
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int bar = Font.Height + 10;
        var room = new Rectangle(0, 0, ClientSize.Width, Math.Max(1, ClientSize.Height - bar));
        if (picture != null)
        {
            float k = Math.Min(room.Width / (float)picture.Width, room.Height / (float)picture.Height);
            float w = picture.Width * k, h = picture.Height * k;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(picture, (room.Width - w) / 2, (room.Height - h) / 2, w, h);
        }
        string wait = picture == null ? "Waiting for the game. The picture comes when the player is in it." : (DateTime.Now - came).TotalSeconds > 2 ? "No new picture: the game is loading or busy." : null;
        if (wait != null)
        {
            SizeF size = g.MeasureString(wait, Font);
            using (var dark = new SolidBrush(BackColor)) g.FillRectangle(dark, 8, 8, size.Width + 8, size.Height + 6);
            using (var b = new SolidBrush(ForeColor)) g.DrawString(wait, Font, b, 12, 11);
        }
        string help = string.Format(CultureInfo.InvariantCulture, "Click first. WASD fly, Q/E down/up, drag to look, wheel speed ({0:0.#} m/s), Shift faster, F follow ({1}), R to the player", speed, follow ? "on" : "off");
        using (var grey = new SolidBrush(Color.FromArgb(160, 160, 160))) g.DrawString(help, Font, grey, 8, room.Bottom + 5);
    }
}
'@
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[void][CameraForm]::SetProcessDPIAware()
$g = [Drawing.Graphics]::FromHwnd([IntPtr]::Zero); $scale = $g.DpiX / 96; $g.Dispose()
$form = New-Object CameraForm $FreecamFolder
$form.StartPosition = 'Manual'
$form.ClientSize = New-Object Drawing.Size ([int](854 * $scale)), ([int](506 * $scale))
$area = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$form.Location = New-Object Drawing.Point ($area.Right - $form.Width - 12), ($area.Bottom - $form.Height - 12)   # below the test window
$form.Opacity = 0   # until it is on its desktop
$s = @{ tries = 0 }
$timer = New-Object Windows.Forms.Timer
$timer.Interval = 50
$timer.add_Tick({
    try {
        if ([IO.File]::ReadAllText("$PSScriptRoot\..\test-backup\freecam.txt") -ne $FreecamId -or -not (Get-Process -Id $FreecamOwner -ErrorAction SilentlyContinue)) { $timer.Stop(); $form.Close(); return }
        if ($form.Opacity -eq 0 -and ((Move-ToSecondDesktop $PID -Desktop 1) -or ++$s.tries -ge 40)) { $form.Opacity = 1 }
        $form.Say()
        $form.Look()
    } catch { }   # a file that is just being written; the next look is soon
})
$timer.Start()
[Windows.Forms.Application]::Run($form)
