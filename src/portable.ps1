# Build merges this readable routine into the CMD. Keep statements delimited, with single-quoted strings.
$ErrorActionPreference = 'Stop';
$expected = '__HASH__';
$lines = [IO.File]::ReadAllLines($env:HV_SWITCH_CMD);
$marker = [Array]::IndexOf($lines, '::BEGIN-EXE::');
if ($marker -lt 0) { throw 'Missing HyperV-Switch executable.' };
$bytes = [Convert]::FromBase64String(($lines[($marker+1)..($lines.Length-1)] -join ''));
$hash = [Security.Cryptography.SHA256]::Create();
$locked = $null;
$temp = $null;
try {
    if ([BitConverter]::ToString($hash.ComputeHash($bytes)).Replace('-','') -cne $expected) { throw 'HyperV-Switch failed the integrity check.' };
    if ($env:HV_SWITCH_CHECK -eq '1') { Write-Output ('OK  ' + $expected); exit 0 };
    $app = Join-Path ([IO.Path]::GetDirectoryName($env:HV_SWITCH_CMD)) 'HyperV-Switch.exe';
    if ([IO.File]::Exists($app)) {
        $locked = [IO.File]::OpenRead($app);
        if ([BitConverter]::ToString($hash.ComputeHash($locked)).Replace('-','') -cne $expected) {
            $locked.Dispose(); $locked = $null;
        };
    };
    if ($null -eq $locked) {
        $name = 'HyperV-Switch-' + [Guid]::NewGuid().ToString('N') + '.exe';
        $app = Join-Path ([IO.Path]::GetTempPath()) $name;
        $f = [IO.File]::Open($app, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None);
        $temp = $app;
        try { $f.Write($bytes, 0, $bytes.Length) } finally { $f.Dispose() };
        $locked = [IO.File]::OpenRead($app);
        if ([BitConverter]::ToString($hash.ComputeHash($locked)).Replace('-','') -cne $expected) { throw 'Temporary file verification failed.' };
    };
    if ($env:HV_SWITCH_STATUS -eq '1') { & $app -Mode status | Out-Host; exit $LASTEXITCODE };
    $p = Start-Process -FilePath $app -WorkingDirectory ([Environment]::SystemDirectory) -Verb RunAs -Wait -PassThru;
    exit $p.ExitCode;
} finally {
    if ($locked) { $locked.Dispose() };
    if ($temp) { [IO.File]::Delete($temp) };
    $hash.Dispose();
}
