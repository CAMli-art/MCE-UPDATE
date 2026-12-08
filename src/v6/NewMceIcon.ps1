param([string]$OutputPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$b = New-Object System.Drawing.Bitmap 64,64
$g = [System.Drawing.Graphics]::FromImage($b)
try {
 $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
 $g.Clear([System.Drawing.Color]::FromArgb(8,41,67))
 $green = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0,158,109))
 $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
 $font = New-Object System.Drawing.Font ('Segoe UI',16,[System.Drawing.FontStyle]::Bold,[System.Drawing.GraphicsUnit]::Pixel)
 $g.FillRectangle($green,0,51,64,13)
 $g.DrawString('MCE',$font,$white,11,19)
 $icon = [System.Drawing.Icon]::FromHandle($b.GetHicon())
 $stream = [System.IO.File]::Create($OutputPath)
 try {$icon.Save($stream)} finally {$stream.Dispose();$icon.Dispose()}
 $font.Dispose();$green.Dispose();$white.Dispose()
} finally {$g.Dispose();$b.Dispose()}
