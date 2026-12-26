<#
  Offline release build, Windows 10/11 x64 and .NET Framework 4.8.
  -Test runs simulated system operations. -Render also captures the test scenarios.
#>
[CmdletBinding()]
param([string]$OutDir = '', [switch]$Test, [switch]$Render)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = $root }
$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
[void][IO.Directory]::CreateDirectory($OutDir)
$project = Join-Path $PSScriptRoot 'HyperV-Switch.csproj'
$msbuild = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe'
if (-not (Test-Path -LiteralPath $msbuild)) { throw 'Install the Windows .NET Framework 4.8 runtime (x64).' }
& (Join-Path $PSScriptRoot 'icon.ps1') -Path (Join-Path $PSScriptRoot 'app.ico')
function Invoke-SwitchBuild([string]$Configuration) {
    $originalTemp = $env:TEMP
    $originalTmp = $env:TMP
    try {
        # Framework MSBuild treats braces in a temp path as format specifiers.
        if (($env:TEMP + $env:TMP) -match '[{}]') {
            $env:TEMP = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'obj\temp')).FullName
            $env:TMP = $env:TEMP
        }
        & $msbuild $project /nologo /verbosity:minimal ("/p:Configuration=" + $Configuration)
        if ($LASTEXITCODE -ne 0) { throw "MSBuild failed in $Configuration mode ($LASTEXITCODE)." }
    } finally {
        $env:TEMP = $originalTemp
        $env:TMP = $originalTmp
    }
}
Invoke-SwitchBuild 'Release'
if ($Test -or $Render) {
    Invoke-SwitchBuild 'Test'
    $runner = Join-Path $PSScriptRoot 'bin\Test\HyperV-Switch.Tests.exe'
    $reports = Join-Path $root 'tests\output'
    if ($Test) {
        & $runner test $reports
        if ($LASTEXITCODE -ne 0) { throw 'Safety or UI checks failed.' }
    }
    if ($Render) {
        & $runner render $reports
        if ($LASTEXITCODE -ne 0) { throw 'Rendering failed.' }
    }
}
$exePath = Join-Path $OutDir 'HyperV-Switch.exe'
$cmdPath = Join-Path $OutDir 'HyperV-Switch-Single.cmd'
$release = Join-Path $PSScriptRoot 'bin\Release\HyperV-Switch.exe'
if ($exePath -ne $release) { Copy-Item -LiteralPath $release -Destination $exePath -Force }
$sha = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
$body = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'portable.ps1') -Encoding UTF8 |
    Where-Object { $_ -notmatch '^\s*#' } | ForEach-Object { $_.Trim() }) -join ' '
$body = $body.Replace('__HASH__', $sha)
if ($body.Contains('"') -or $body.Contains('%') -or $body.Length -gt 7500) { throw 'CMD command cannot be quoted safely.' }
$crlf = [string][char]13 + [char]10
$header = @(
    '@echo off',
    'setlocal DisableDelayedExpansion',
    'rem HyperV-Switch 2.3.1 Delta. Source: src\portable.ps1.',
    'rem --verify checks the embedded EXE. --status runs read-only diagnostics.',
    'set "HV_SWITCH_CMD=%~f0"',
    'set "HV_SWITCH_CHECK=0"',
    'set "HV_SWITCH_STATUS=0"',
    'if /i "%~1"=="--verify" set "HV_SWITCH_CHECK=1"',
    'if /i "%~1"=="--status" set "HV_SWITCH_STATUS=1"',
    ('"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -Command "' + $body + '"'),
    'exit /b %errorlevel%',
    '::BEGIN-EXE::'
)
$payload = [Convert]::ToBase64String([IO.File]::ReadAllBytes($exePath), [Base64FormattingOptions]::InsertLineBreaks)
[IO.File]::WriteAllText($cmdPath, (($header -join $crlf) + $crlf + $payload + $crlf), [Text.Encoding]::ASCII)
$cmdSha = (Get-FileHash -LiteralPath $cmdPath -Algorithm SHA256).Hash
$checksums = @("$sha  HyperV-Switch.exe", "$cmdSha  HyperV-Switch-Single.cmd")
[IO.File]::WriteAllLines((Join-Path $OutDir 'SHA256SUMS.txt'), $checksums, [Text.Encoding]::ASCII)
$checksums
