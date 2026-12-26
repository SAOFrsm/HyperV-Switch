<#
.SYNOPSIS
  Compatibility entry point for HyperV-Switch 2.3.1.
  -Mode status never elevates. -ReadOnly opens the dashboard without a UAC prompt.
#>
[CmdletBinding()]
param(
    [ValidateSet('gui','status','auto','off','toggle')]
    [string]$Mode = 'gui',
    [switch]$SkipRebootConfirm,
    [switch]$ReadOnly
)
$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path -Parent $PSScriptRoot) 'HyperV-Switch.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw 'Build the app with src\build.ps1 first.'
}
if ($ReadOnly -and $Mode -notin @('gui', 'status')) { throw 'ReadOnly cannot be combined with a write operation.' }

$info = New-Object System.Diagnostics.ProcessStartInfo
$info.FileName = $exe
$info.WorkingDirectory = [Environment]::SystemDirectory
$info.Arguments = '-Mode ' + $Mode
if ($SkipRebootConfirm) { $info.Arguments += ' -SkipRebootConfirm' }
if ($ReadOnly) { $info.Arguments += ' -ReadOnly' }
$info.UseShellExecute = $false
if ($Mode -eq 'gui') {
    $ui = [Diagnostics.Process]::Start($info)
    if ($null -ne $ui) { $ui.Dispose() }
    return
}
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$info.StandardOutputEncoding = [Text.Encoding]::UTF8
$info.StandardErrorEncoding = [Text.Encoding]::UTF8
$child = [Diagnostics.Process]::Start($info)
try {
    $stdout = $child.StandardOutput.ReadToEndAsync()
    $stderr = $child.StandardError.ReadToEndAsync()
    $child.WaitForExit()
    if ($stdout.Result) { Write-Output $stdout.Result.TrimEnd() }
    if ($stderr.Result) { [Console]::Error.WriteLine($stderr.Result.TrimEnd()) }
    $result = $child.ExitCode
} finally { $child.Dispose() }
exit $result
