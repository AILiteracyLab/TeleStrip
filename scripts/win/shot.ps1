# Captures ONLY the top-centre band of the primary screen (where the strip lives), not the whole desktop.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class TsDpi { [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v); }
"@
[TsDpi]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null   # per-monitor v2: real pixels
$root = Join-Path $env:USERPROFILE 'telestrip'
$dev = "$root\.dev"
$name = (Get-Content "$dev\shot-name.txt" -Raw).Trim()
$s = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$w = [Math]::Min($s.Width, [int]($s.Width * 0.6)); $h = [Math]::Min($s.Height, [int]($s.Height * 0.22))
$x = $s.X + [int](($s.Width - $w) / 2); $y = $s.Y
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($x, $y, 0, 0, $bmp.Size)
$bmp.Save("$dev\$name.png", [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"screen=$($s.Width)x$($s.Height) crop=$w x $h at $x,$y" | Set-Content "$dev\$name.txt"
