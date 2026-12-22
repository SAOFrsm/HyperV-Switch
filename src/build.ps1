<#
    build.ps1 - rebuild HyperV-Switch.exe and HyperV-Switch-Single.cmd from source.

    Requirements: Windows 10/11 with .NET Framework 4.8 (csc.exe ships with the OS).

    Usage:
        powershell -ExecutionPolicy Bypass -File src\build.ps1
        powershell -ExecutionPolicy Bypass -File src\build.ps1 -OutDir C:\temp\out
#>
param([string]$OutDir = '')

$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
if ([string]::IsNullOrEmpty($OutDir)) { $OutDir = Split-Path -Parent $src }
if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

$ps1 = Join-Path $src 'HyperV-Switch.ps1'
$cs  = Join-Path $src 'launcher.cs'
$man = Join-Path $src 'app.manifest'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw ('csc.exe not found: ' + $csc) }

# ------------------------------------------------------------------
# 1) HyperV-Switch-Single.cmd  (base64-embedded copy of the ps1)
# ------------------------------------------------------------------
$CRLF = [string][char]13 + [string][char]10
$b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($ps1))
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('@echo off')
$lines.Add('setlocal')
$lines.Add('rem ============================================================')
$lines.Add('rem  HyperV-Switch single-file edition (responsive layout)')
$lines.Add('rem  Embedded PowerShell payload; safe to copy anywhere and double-click.')
$lines.Add('rem  Payload is extracted to %TEMP%\HyperV-Switch.ps1 then executed.')
$lines.Add('rem ============================================================')
$lines.Add('powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command "$s=''%~f0'';$m=''::B64::'';$l=[IO.File]::ReadAllLines($s);$i=[Array]::IndexOf($l,$m);if($i -lt 0){exit 1};$t=($l[($i+1)..($l.Length-1)] -join '''');$b=[Convert]::FromBase64String($t);$p=Join-Path $env:TEMP ''HyperV-Switch.ps1'';[IO.File]::WriteAllBytes($p,$b);Start-Process -FilePath ''powershell.exe'' -ArgumentList ''-NoProfile'',''-ExecutionPolicy'',''Bypass'',''-WindowStyle'',''Hidden'',''-File'',$p"')
$lines.Add('exit /b')
$lines.Add('::B64::')
for ($i = 0; $i -lt $b64.Length; $i += 76) {
    $len = [Math]::Min(76, $b64.Length - $i)
    $lines.Add($b64.Substring($i, $len))
}
$cmdOut = Join-Path $OutDir 'HyperV-Switch-Single.cmd'
[System.IO.File]::WriteAllText($cmdOut, ([string]::Join($CRLF, $lines) + $CRLF), (New-Object System.Text.ASCIIEncoding))
Write-Host ('Wrote ' + $cmdOut)

# ------------------------------------------------------------------
# 2) hv.ico  (drawn at build time with System.Drawing)
# ------------------------------------------------------------------
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $env:TEMP 'hv-build-icon.ico'
$sz = 256
$bmp = New-Object System.Drawing.Bitmap($sz, $sz)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$rect = New-Object System.Drawing.Rectangle(0, 0, $sz, $sz)
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(37, 99, 235), [System.Drawing.Color]::FromArgb(16, 140, 120), 45.0)
$g.FillRectangle($brush, $rect)
$font = New-Object System.Drawing.Font('Segoe UI', 112, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$sf.LineAlignment = [System.Drawing.StringAlignment]::Center
$g.DrawString('HV', $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF(0, 10, $sz, $sz)), $sf)
$g.Dispose()
$icon = [System.Drawing.Icon]::FromHandle($bmp.GetHicon())
$fs = [System.IO.File]::Create($ico)
$icon.Save($fs); $fs.Close()
$bmp.Dispose()
Write-Host ('Wrote ' + $ico)

# ------------------------------------------------------------------
# 3) HyperV-Switch.exe  (C# launcher with the ps1 as an embedded resource)
# ------------------------------------------------------------------
$exeOut = Join-Path $OutDir 'HyperV-Switch.exe'
& $csc /nologo /target:winexe ('/out:' + $exeOut) ('/win32manifest:' + $man) ('/win32icon:' + $ico) ('/resource:' + $ps1 + ',HyperV-Switch.ps1') /optimize+ /r:System.Windows.Forms.dll $cs
if ($LASTEXITCODE -ne 0) { throw ('csc failed with exit code ' + $LASTEXITCODE) }
Write-Host ('Wrote ' + $exeOut)

Write-Host ''
Write-Host 'Done.'
