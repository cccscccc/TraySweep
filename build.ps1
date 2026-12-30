$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $scriptDir

$icoPath = Join-Path $scriptDir 'app.ico'
$exePath = Join-Path $scriptDir 'TraySweep.exe'

# Generate crisp 32x32 app.ico (PNG-in-ICO format supported by Windows Vista+)
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 64, 64
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.Clear([System.Drawing.Color]::Transparent)

# Rounded bright cyan-blue square
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 14; $x = 2; $y = 2; $w = 59; $h = 59; $d = $r * 2
$gp.AddArc($x, $y, $d, $d, 180, 90)
$gp.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
$gp.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
$gp.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
$gp.CloseFigure()

$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.Rectangle 0, 0, 64, 64),
    [System.Drawing.Color]::FromArgb(14, 165, 233),
    [System.Drawing.Color]::FromArgb(2, 132, 199),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical
)
$g.FillPath($bgBrush, $gp)

$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(125, 211, 252)), 2.5
$g.DrawPath($pen, $gp)

# Bottom memory bar decoration
$trackBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(120, 12, 74, 110))
$g.FillRectangle($trackBrush, 10, 48, 44, 6)
$fillBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(74, 222, 128))
$g.FillRectangle($fillBrush, 10, 48, 30, 6)

# Crisp white "清" character
$font = New-Object System.Drawing.Font ('Microsoft YaHei UI', 27, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Point)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$textBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
$g.DrawString([string][char]0x6E05, $font, $textBrush, (New-Object System.Drawing.RectangleF 0, -1, 64, 50), $sf)

$textBrush.Dispose()
$sf.Dispose()
$font.Dispose()
$fillBrush.Dispose()
$trackBrush.Dispose()
$g.Dispose()
$gp.Dispose()
$bgBrush.Dispose()
$pen.Dispose()

$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $ms.ToArray()
$ms.Dispose()
$bmp.Dispose()

$fs = [System.IO.File]::Open($icoPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR header (6 bytes)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]1)
# ICONDIRENTRY (16 bytes)
$bw.Write([byte]64)
$bw.Write([byte]64)
$bw.Write([byte]0)
$bw.Write([byte]0)
$bw.Write([uint16]1)
$bw.Write([uint16]32)
$bw.Write([uint32]$pngBytes.Length)
$bw.Write([uint32]22)
$bw.Write($pngBytes)
$bw.Close()
$fs.Close()

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$sources = @(
    'src\NativeMethods.cs',
    'src\AppConfig.cs',
    'src\ProcessScanner.cs',
    'src\ProcessCleaner.cs',
    'src\TrayIconGenerator.cs',
    'src\MainForm.cs',
    'src\Program.cs'
)

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/codepage:65001',
    '/utf8output',
    '/win32icon:app.ico',
    '/win32manifest:app.manifest',
    '/out:TraySweep.exe',
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:System.Web.Extensions.dll',
    '/r:System.Core.dll'
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$sizeKB = [math]::Round((Get-Item $exePath).Length / 1KB, 1)
Write-Output "Build succeeded: $exePath ($sizeKB KB)"
