<#
================================================================
 HyperV-Switch.ps1  -  虚拟机监控程序 (Hyper-V) 一键切换器
----------------------------------------------------------------
 为什么需要它：
   * 三角洲行动等使用 ACE 反作弊的游戏，要求 hypervisor 关闭
   * Docker Desktop (WSL2 后端) 要求 hypervisor 开启
   两者互斥，只能靠改 BCD 里的 hypervisorlaunchtype 并重启来切换。

 v1.1.0 新增：
   * 「ACE / CPU 检测」标签页：ACE 反作弊状态、CPU 虚拟化状态
   * 「更新 ACE 指引」「打开 ACE 目录」按钮
   * -Mode status 也会输出 ACE 与 CPU 虚拟化信息

 用法：
   [图形界面] 双击 HyperV-Switch.cmd（会自动请求管理员权限）
   [命令行]
     powershell -ExecutionPolicy Bypass -File HyperV-Switch.ps1 -Mode status   查看状态
     powershell -ExecutionPolicy Bypass -File HyperV-Switch.ps1 -Mode off      关闭(游戏模式)
     powershell -ExecutionPolicy Bypass -File HyperV-Switch.ps1 -Mode auto     开启(Docker模式)
     powershell -ExecutionPolicy Bypass -File HyperV-Switch.ps1 -Mode toggle   反向切换
     加 -SkipRebootConfirm 则不弹重启确认

 注意：bcdedit 的改动必须重启电脑才会真正生效。
================================================================
#>
param(
    [ValidateSet('gui','status','off','auto','toggle')]
    [string]$Mode = 'gui',

    [switch]$SkipRebootConfirm
)

$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------
# 0. 管理员权限自举
# ---------------------------------------------------------------
function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdmin) -and $Mode -ne 'status') {
    $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"{0}"' -f $PSCommandPath), '-Mode', $Mode)
    if ($SkipRebootConfirm) { $argList += '-SkipRebootConfirm' }
    try {
        Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $argList | Out-Null
    } catch {
        Write-Host '需要管理员权限，但提权被取消或失败。' -ForegroundColor Red
    }
    exit
}

# ---------------------------------------------------------------
# 1. 读写 BCD
# ---------------------------------------------------------------
function Get-HvSetting {
    # 返回值：'off' / 'auto' / ''（BCD 未显式设置，默认等同 auto）/ $null（读取失败，通常是无管理员权限）
    $raw = ''
    try {
        $raw = (& bcdedit /enum '{current}' 2>&1 | Out-String)
    } catch {
        return $null
    }
    if ($LASTEXITCODE -ne 0) { return $null }
    if ($raw -match '(?im)^\s*hypervisorlaunchtype\s+(\S+)\s*$') {
        return $Matches[1].Trim().ToLower()
    }
    return ''
}

function Set-HvSetting {
    param([ValidateSet('off','auto')][string]$Value)

    $out = (& bcdedit /set hypervisorlaunchtype $Value 2>&1 | Out-String)
    $exit = $LASTEXITCODE
    return [pscustomobject]@{
        Success = ($exit -eq 0)
        ExitCode = $exit
        Output  = $out.Trim()
        Target  = $Value
    }
}

function Get-RuntimeInfo {
    $hvPresent = $null
    try {
        $hvPresent = (Get-CimInstance -ClassName Win32_ComputerSystem -Property HypervisorPresent).HypervisorPresent
    } catch { $hvPresent = $null }

    $dockerRunning = $false
    try {
        $dockerRunning = @(Get-Process -Name 'Docker Desktop' -ErrorAction SilentlyContinue).Count -gt 0
    } catch { }

    $wslRunning = $false
    try {
        $wslRunning = @(Get-Process -Name 'vmmem', 'vmmemWSL' -ErrorAction SilentlyContinue).Count -gt 0
    } catch { }

    return [pscustomobject]@{
        HypervisorPresent = $hvPresent
        DockerRunning     = $dockerRunning
        WslVmRunning      = $wslRunning
    }
}

$StateFile = Join-Path $env:LOCALAPPDATA 'HyperV-Switch\last-state.txt'

function Save-StateNote {
    param([string]$Value, [string]$HumanName)
    try {
        $dir = Split-Path -Parent $StateFile
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $text = ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' | ' + $Value + ' | ' + $HumanName)
        # 显式写入 UTF-8 BOM，避免 PowerShell 5.1 按 ANSI 读取时中文乱码
        $enc = New-Object System.Text.UTF8Encoding($true)
        [System.IO.File]::WriteAllText($StateFile, $text, $enc)
    } catch { }
}

function Read-StateNote {
    try {
        if (Test-Path -LiteralPath $StateFile) {
            return (Get-Content -LiteralPath $StateFile -Raw).Trim()
        }
    } catch { }
    return ''
}

function Format-StateText {
    param($Setting)
    if ($null -eq $Setting) { return '无法读取（需要管理员权限）' }
    switch ($Setting) {
        'off'  { return '已关闭 (hypervisorlaunchtype = Off)' }
        'auto' { return '已开启 (hypervisorlaunchtype = Auto)' }
        ''     { return '未显式设置，默认为开启 (Auto)' }
        default { return ('未知取值: ' + $Setting) }
    }
}

# ---------------------------------------------------------------
# 2. 重启
# ---------------------------------------------------------------
function Invoke-Reboot {
    param([int]$DelaySeconds = 30)
    $msg = '虚拟化设置已修改，正在重启...'
    & shutdown.exe /r /t $DelaySeconds /c $msg | Out-Null
    return ($LASTEXITCODE -eq 0)
}

# ---------------------------------------------------------------
# 2.5  ACE 反作弊 / CPU 虚拟化 状态检测
# ---------------------------------------------------------------
function Get-AceInfo {
    $info = [pscustomobject]@{
        Installed  = $false
        Dir        = ''
        Version    = ''
        Service    = ''
        StartMode  = ''
        Drivers    = @()
        Processes  = @()
        LastUpdate = $null
    }

    $pf86 = [Environment]::GetFolderPath('ProgramFilesX86')
    if ($env:ProgramFiles) { $p = Join-Path $env:ProgramFiles 'AntiCheatExpert'; if (Test-Path -LiteralPath $p) { $info.Installed = $true; $info.Dir = $p } }
    if (-not $info.Installed -and $pf86) { $p = Join-Path $pf86 'AntiCheatExpert'; if (Test-Path -LiteralPath $p) { $info.Installed = $true; $info.Dir = $p } }
    if (-not $info.Installed) { return $info }

    try {
        $svcExe = Join-Path $info.Dir 'ACE-Service64.exe'
        if (Test-Path -LiteralPath $svcExe) { $info.Version = (Get-Item -LiteralPath $svcExe).VersionInfo.FileVersion }
    } catch { }

    try {
        $svc = Get-Service -Name 'AntiCheatExpert Service' -ErrorAction SilentlyContinue
        if ($svc) { $info.Service = [string]$svc.Status }
        # 启动方式从注册表读（比 Win32_Service 的 WMI 快 ~40 倍）
        $stVal = (Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Services\AntiCheatExpert Service' -Name Start -ErrorAction SilentlyContinue).Start
        if ($null -ne $stVal) {
            switch ([int]$stVal) {
                0 { $info.StartMode = 'Boot' }
                1 { $info.StartMode = 'System' }
                2 { $info.StartMode = 'Automatic' }
                3 { $info.StartMode = 'Manual' }
                4 { $info.StartMode = 'Disabled' }
            }
        }
    } catch { }

    try {
        # 注册表枚举 ACE-* 驱动 + sc.exe query 取状态（比 Win32_SystemDriver WMI 快很多）
        $drvNames = @(Get-ChildItem -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Services' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like 'ACE-*' } | ForEach-Object { $_.PSChildName })
        $drvList = @()
        foreach ($dn in $drvNames) {
            $stateNum = -1
            try {
                $scOut = (& sc.exe query $dn 2>&1 | Out-String)
                if ($scOut -match 'STATE\s*:\s*(\d+)') { $stateNum = [int]$Matches[1] }
            } catch { }
            $stateText = switch ($stateNum) {
                1 { 'Stopped' } 2 { 'StartPending' } 3 { 'StopPending' } 4 { 'Running' }
                5 { 'ContinuePending' } 6 { 'PausePending' } 7 { 'Paused' } default { 'Unknown' }
            }
            $drvList += [pscustomobject]@{ Name = $dn; State = $stateText }
        }
        $info.Drivers = $drvList
    } catch { }

    try {
        $info.Processes = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(ACE-|SGuard)' } | ForEach-Object { $_.ProcessName } | Sort-Object -Unique)
    } catch { }

    try {
        $newest = Get-ChildItem -LiteralPath $info.Dir -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -eq '.exe' -or $_.Extension -eq '.sys' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($newest) { $info.LastUpdate = $newest.LastWriteTime }
    } catch { }

    return $info
}

function Format-AceReport {
    param($ace)

    $nl = [Environment]::NewLine
    if (-not $ace.Installed) {
        return ('ACE 反作弊：未检测到（未安装 / 已卸载）' + $nl + '若玩三角洲行动，启动游戏时 ACE 会自动下载安装。')
    }

    $lines = @()
    $active = ($ace.Service -eq 'Running') -or ($ace.Processes.Count -gt 0)
    if ($active) { $lines += 'ACE 反作弊：正在运行' } else { $lines += 'ACE 反作弊：未运行（不玩游戏时属正常）' }

    $ver = $ace.Version
    if ([string]::IsNullOrEmpty($ver)) { $ver = '未知' }
    $lines += ('安装：' + $ace.Dir + '　·　版本 ' + $ver)

    $svcText = $ace.Service
    if ([string]::IsNullOrEmpty($svcText)) { $svcText = '未找到服务' }
    if ($ace.StartMode) { $svcText = $svcText + '（启动方式 ' + $ace.StartMode + '）' }
    $lines += ('服务 AntiCheatExpert Service：' + $svcText)

    if ($ace.Drivers.Count -gt 0) {
        $dtext = @()
        foreach ($d in $ace.Drivers) {
            $st = [string]$d.State
            if ($st -eq 'Running') { $st = '运行中' } elseif ($st -eq 'Stopped') { $st = '已停止' }
            $dtext += ($d.Name + ' ' + $st)
        }
        $lines += ('驱动：' + ($dtext -join ' · '))
    } else {
        $lines += '驱动：未检测到 ACE-* 驱动'
    }

    if ($ace.Processes.Count -gt 0) { $lines += ('进程：' + ($ace.Processes -join ', ')) } else { $lines += '进程：无 ACE / SGuard 进程' }

    if ($ace.LastUpdate) { $lines += ('组件最近更新：' + $ace.LastUpdate.ToString('yyyy-MM-dd HH:mm')) }

    return ($lines -join $nl)
}

$script:cpuVirtCache = $null
$CpuCacheFile = Join-Path $env:LOCALAPPDATA 'HyperV-Switch\cpu-virt-cache.json'

function Get-CpuVirtInfo {
    param([switch]$Refresh)

    # 会话内缓存：静态项（CPU 型号 / 虚拟化能力 / 功能状态）不会在运行中变化
    if (-not $Refresh -and $null -ne $script:cpuVirtCache) { return $script:cpuVirtCache }

    # Hypervisor 是否加载每次实时读（Win32_ComputerSystem 很快 ~25ms）
    $csNow = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction SilentlyContinue
    $hvNow = if ($csNow) { [bool]$csNow.HypervisorPresent } else { $null }

    $cpuName = $null; $vt = $null; $slat = $null; $vmmon = $null
    $features = [ordered]@{}
    foreach ($n in @('VirtualMachinePlatform', 'HypervisorPlatform', 'Microsoft-Hyper-V-All')) { $features[$n] = -1 }

    # 先读磁盘缓存（Windows 可选功能的 WMI 查询一次 ~2 秒）
    $cached = $false
    if (-not $Refresh) {
        try {
            if (Test-Path -LiteralPath $CpuCacheFile) {
                $cj = Get-Content -LiteralPath $CpuCacheFile -Raw -ErrorAction Stop | ConvertFrom-Json
                if ($cj) {
                    $cpuName = $cj.CpuName; $vt = $cj.Vt; $slat = $cj.Slat; $vmmon = $cj.VmMon
                    foreach ($n in @('VirtualMachinePlatform', 'HypervisorPlatform', 'Microsoft-Hyper-V-All')) {
                        $v = $cj.Features.$n
                        if ($null -ne $v) { $features[$n] = [int]$v }
                    }
                    # hypervisor 运行时 WMI 的 Vt/Slat 字段会报 False（不可信）。
                    # 如果缓存是在 hypervisor 运行时写的、而现在 hypervisor 没加载 → 缓存作废，重查。
                    if ($null -eq $cj.HvAtSave) { $cached = $false }
                    elseif ($cj.HvAtSave -eq $true -and -not $hvNow) { $cached = $false }
                    else { $cached = $true }
                }
            }
        } catch { $cached = $false }
    }

    if (-not $cached) {
        $cpu = Get-CimInstance -ClassName Win32_Processor -Property Name,VirtualizationFirmwareEnabled,SecondLevelAddressTranslationExtensions,VMMonitorModeExtensions -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($cpu -and $cpu.Name) { $cpuName = $cpu.Name.Trim() }
        if ($cpu) { $vt = $cpu.VirtualizationFirmwareEnabled; $slat = $cpu.SecondLevelAddressTranslationExtensions; $vmmon = $cpu.VMMonitorModeExtensions }

        # 三个 Windows 功能合并成 1 次 WMI 查询（3 次 × 2s → 1 次 ≈ 2s）
        try {
            $fts = @(Get-CimInstance -ClassName Win32_OptionalFeature -Filter "Name='VirtualMachinePlatform' OR Name='HypervisorPlatform' OR Name='Microsoft-Hyper-V-All'" -ErrorAction SilentlyContinue)
            foreach ($ft in $fts) {
                if ($features.Contains($ft.Name)) { $features[$ft.Name] = [int]$ft.InstallState }
            }
        } catch { }

        # 写入磁盘缓存（下次启动直接读，毫秒级）
        try {
            $cacheDir = Split-Path -Parent $CpuCacheFile
            if (-not (Test-Path -LiteralPath $cacheDir)) { New-Item -ItemType Directory -Path $cacheDir -Force | Out-Null }
            $saveObj = [pscustomobject]@{ Saved = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); HvAtSave = $hvNow; CpuName = $cpuName; Vt = $vt; Slat = $slat; VmMon = $vmmon; Features = $features }
            $saveObj | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $CpuCacheFile -Encoding UTF8
        } catch { }
    }

    $result = [pscustomobject]@{
        CpuName    = $(if ($cpuName) { $cpuName } else { '未知' })
        Vt         = $vt
        Slat       = $slat
        VmMon      = $vmmon
        Hypervisor = $hvNow
        Features   = $features
    }
    $script:cpuVirtCache = $result
    return $result
}

function Format-CpuReport {
    param($c, $setting)

    $nl = [Environment]::NewLine
    $lines = @()
    $lines += ('CPU：' + $c.CpuName)
    $lines += ('Hypervisor（本次开机）：' + $(if ($c.Hypervisor) { '已加载' } else { '未加载' }))
    if ($c.Hypervisor) {
        $lines += '硬件虚拟化（VT-x / AMD-V）：已启用（hypervisor 正在运行）'
        $lines += 'SLAT / VM Monitor Mode Extensions：可用（hypervisor 运行时 WMI 会回报 False，属正常）'
    } else {
        $lines += ('硬件虚拟化（VT-x / AMD-V）：' + $(if ($c.Vt) { '已启用' } else { '未启用 —— 需进 BIOS 打开' }))
        $lines += ('SLAT：' + $(if ($c.Slat) { '支持' } else { '不支持' }) + '　·　VM Monitor Mode Extensions：' + $(if ($c.VmMon) { '支持' } else { '不支持' }))
    }

    $featText = @()
    foreach ($k in $c.Features.Keys) {
        $v = $c.Features[$k]
        $label = $k
        if ($k -eq 'Microsoft-Hyper-V-All') { $label = 'Hyper-V' }
        if ($k -eq 'HypervisorPlatform') { $label = 'Windows Hypervisor Platform' }
        $st = '未知'
        if ($v -eq 1) { $st = '已启用' } elseif ($v -eq 2) { $st = '未启用' } elseif ($v -eq 3) { $st = '不存在' }
        $featText += ($label + ' ' + $st)
    }
    $lines += ('Windows 功能：' + ($featText -join ' · '))

    $bcdText = '无法读取'
    if ($null -ne $setting) { if ([string]::IsNullOrEmpty($setting)) { $bcdText = '未设置（默认 auto）' } else { $bcdText = $setting } }
    $lines += ('BCD hypervisorlaunchtype：' + $bcdText)

    if (-not $c.Hypervisor -and $c.Vt -eq $false) {
        $lines += '→ 警告：CPU 硬件虚拟化未启用，需进 BIOS 打开 VT-x / AMD-V。'
    } elseif ($setting -eq 'off') {
        if ($c.Hypervisor) { $lines += '→ BCD 已设为关闭，但还没重启（当前 hypervisor 仍在运行）。重启后进入三角洲模式。' }
        else { $lines += '→ 当前为三角洲模式：虚拟化已关闭。要用 Docker 请切回 Docker 模式并重启。' }
    } elseif (-not $c.Hypervisor) {
        $lines += '→ BCD 已设为开启，但 hypervisor 未加载 —— 若刚切换过，重启后生效。'
    } else {
        $lines += '→ 虚拟化已就绪：Docker Desktop / WSL2 可用。'
    }

    return ($lines -join $nl)
}

# ---------------------------------------------------------------
# 3. 命令行模式
# ---------------------------------------------------------------
if ($Mode -ne 'gui') {

    $current = Get-HvSetting
    $rt = Get-RuntimeInfo

    if ($Mode -eq 'status') {
        Write-Host ''
        Write-Host '========== 虚拟化状态 ==========' -ForegroundColor Cyan
        Write-Host ('  BCD 设置       : ' + (Format-StateText -Setting $current))
        Write-Host ('  本次已加载     : ' + $(if ($rt.HypervisorPresent) { '是 (hypervisor 正在运行)' } else { '否 (hypervisor 未加载)' }))
        Write-Host ('  Docker Desktop : ' + $(if ($rt.DockerRunning) { '运行中' } else { '未运行' }))
        Write-Host ('  WSL 虚拟机进程 : ' + $(if ($rt.WslVmRunning) { '存在 (vmmem)' } else { '无' }))
        Write-Host ('  管理员权限     : ' + $(if (Test-IsAdmin) { '有' } else { '无' }))
        $note = Read-StateNote
        if (-not [string]::IsNullOrEmpty($note)) { Write-Host ('  最后操作记录   : ' + $note) }
        if ($null -eq $current) {
            Write-Host '  [!] 读取 BCD 需要管理员权限，请以管理员身份运行以获取准确值' -ForegroundColor Yellow
        } elseif (($current -eq 'off' -and $rt.HypervisorPresent) -or ($current -eq 'auto' -and -not $rt.HypervisorPresent)) {
            Write-Host '  [!] 设置与实际不一致，需要重启电脑才会生效' -ForegroundColor Yellow
        }
        Write-Host ''
        Write-Host '========== ACE 反作弊 ==========' -ForegroundColor Cyan
        $aceInfo = Get-AceInfo
        ((Format-AceReport -ace $aceInfo) -split '\r?\n') | ForEach-Object { Write-Host ('  ' + $_) }
        Write-Host ''
        Write-Host '========== CPU 虚拟化 ==========' -ForegroundColor Cyan
        $cpuInfo = Get-CpuVirtInfo
        ((Format-CpuReport -c $cpuInfo -setting $current) -split '\r?\n') | ForEach-Object { Write-Host ('  ' + $_) }
        Write-Host ''
        exit 0
    }

    switch ($Mode) {
        'off'    { $target = 'off' }
        'auto'   { $target = 'auto' }
        'toggle' { if ($current -eq 'off') { $target = 'auto' } else { $target = 'off' } }
    }

    Write-Host ('正在设置 hypervisorlaunchtype = ' + $target + ' ...')
    $result = Set-HvSetting -Value $target

    if (-not $result.Success) {
        Write-Host ('设置失败 (exit ' + $result.ExitCode + ')' ) -ForegroundColor Red
        Write-Host $result.Output
        exit 1
    }

    $after = Get-HvSetting
    Save-StateNote -Value $target -HumanName $(if ($target -eq 'off') { '三角洲模式' } else { 'Docker 模式' })
    Write-Host ('设置成功，当前 BCD 值 = ' + $after) -ForegroundColor Green

    if ($target -eq 'off') {
        Write-Host '提示：重启后 Docker Desktop 将无法使用（WSL2 需要 hypervisor）。' -ForegroundColor Yellow
    } else {
        Write-Host '提示：重启后可以正常使用 Docker Desktop。' -ForegroundColor Yellow
    }

    if (-not $SkipRebootConfirm) {
        $ans = Read-Host '现在重启使设置生效吗？(y/N)'
        if ($ans -match '^(y|yes)$') {
            if (Invoke-Reboot -DelaySeconds 30) {
                Write-Host '已计划 30 秒后重启。要取消请运行: shutdown /a' -ForegroundColor Yellow
            } else {
                Write-Host '重启命令执行失败，请手动重启。' -ForegroundColor Red
            }
        } else {
            Write-Host '已跳过重启。请稍后手动重启使设置生效。'
        }
    }
    exit 0
}

# ---------------------------------------------------------------
# 4. 图形界面（自适应布局：容器排版 + 以字体行高为单位，不写死像素坐标）
# ---------------------------------------------------------------
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

# 声明 DPI 感知，避免系统对窗口做位图放大导致发虚
if (-not ('DpiHelper' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class DpiHelper {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
'@ -ErrorAction SilentlyContinue
}
try { [DpiHelper]::SetProcessDPIAware() | Out-Null } catch { }

$form = New-Object System.Windows.Forms.Form
$form.Text = '虚拟化切换器  -  三角洲 / Docker'
$form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::None
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'Sizable'
$form.MaximizeBox = $false
# ---------------------------------------------------------------
# 主题配色：浅色（原版）/ 深色 两套，由「深色主题」复选框切换
# ---------------------------------------------------------------
$script:themePalettes = @{
    light = @{
        Bg = [System.Drawing.Color]::FromArgb(248, 249, 251)
        Panel = [System.Drawing.Color]::White
        Text = [System.Drawing.Color]::FromArgb(26, 26, 26)
        Muted = [System.Drawing.Color]::DimGray
        Crimson = [System.Drawing.Color]::Firebrick
        Accent = [System.Drawing.Color]::FromArgb(196, 106, 0)
        Green = [System.Drawing.Color]::FromArgb(21, 128, 61)
        GameBg = [System.Drawing.Color]::FromArgb(255, 243, 232)
        GameFg = [System.Drawing.Color]::FromArgb(26, 26, 26)
        DockerBg = [System.Drawing.Color]::FromArgb(232, 245, 236)
        DockerFg = [System.Drawing.Color]::FromArgb(26, 26, 26)
        LogBg = [System.Drawing.Color]::White
        LogFg = [System.Drawing.Color]::FromArgb(26, 26, 26)
        TabMuted = [System.Drawing.Color]::DimGray
        BtnBg = [System.Drawing.Color]::FromArgb(240, 240, 240)
        BtnFg = [System.Drawing.Color]::FromArgb(26, 26, 26)
    }
    dark = @{
        Bg = [System.Drawing.Color]::FromArgb(30, 31, 34)
        Panel = [System.Drawing.Color]::FromArgb(44, 46, 50)
        Text = [System.Drawing.Color]::FromArgb(232, 234, 237)
        Muted = [System.Drawing.Color]::FromArgb(150, 156, 164)
        Crimson = [System.Drawing.Color]::FromArgb(255, 110, 110)
        Accent = [System.Drawing.Color]::FromArgb(240, 160, 75)
        Green = [System.Drawing.Color]::FromArgb(123, 196, 127)
        GameBg = [System.Drawing.Color]::FromArgb(74, 53, 32)
        GameFg = [System.Drawing.Color]::FromArgb(255, 214, 168)
        DockerBg = [System.Drawing.Color]::FromArgb(32, 58, 42)
        DockerFg = [System.Drawing.Color]::FromArgb(187, 233, 198)
        LogBg = [System.Drawing.Color]::FromArgb(21, 22, 24)
        LogFg = [System.Drawing.Color]::FromArgb(214, 216, 220)
        TabMuted = [System.Drawing.Color]::FromArgb(150, 156, 164)
        BtnBg = [System.Drawing.Color]::FromArgb(58, 60, 66)
        BtnFg = [System.Drawing.Color]::FromArgb(232, 234, 237)
    }
}
$script:themeMode = 'light'
$script:pal = $script:themePalettes.light

$form.BackColor = $script:pal.Bg
$form.ForeColor = $script:pal.Text

# 统一尺寸单位：u = 当前字体行高（随系统 DPI 自动变化，所有间距都按它算）
$u   = [int][Math]::Max(16, $form.Font.Height)
$pad = [int]($u * 0.8)

# 窗口尺寸取屏幕可用区域的比例，并限制在合理范围，避免超出笔记本小屏
$wa    = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$maxW  = [int]($wa.Width * 0.92)
$maxH  = [int]($wa.Height * 0.92)
$formW = [int][Math]::Min([Math]::Max([int]($u * 40), [int]($wa.Width * 0.30)), $maxW)
$formH = [int][Math]::Min([Math]::Max([int]($u * 26), [int]($wa.Height * 0.55)), $maxH)
$form.ClientSize  = New-Object System.Drawing.Size($formW, $formH)
$form.MinimumSize = New-Object System.Drawing.Size([int]($formW * 0.70), [int]($formH * 0.70))

# ---- 顶层选项卡：虚拟化切换 / ACE + CPU 检测 ----
$tabs = New-Object System.Windows.Forms.TabControl
$tabs.Dock = 'Fill'
$tabs.DrawMode = [System.Windows.Forms.TabDrawMode]::OwnerDrawFixed
$tabs.SizeMode = [System.Windows.Forms.TabSizeMode]::Fixed
$tabW = 0
foreach ($tt in @('虚拟化切换', 'ACE / CPU 检测')) {
    $mw = [System.Windows.Forms.TextRenderer]::MeasureText($tt, $tabs.Font).Width
    if ($mw -gt $tabW) { $tabW = $mw }
}
$tabs.ItemSize = New-Object System.Drawing.Size([int]($tabW + 2 * $pad), [int]($u * 1.9))

$tabMain = New-Object System.Windows.Forms.TabPage
$tabMain.Text = '虚拟化切换'
$tabMain.BackColor = $form.BackColor

$tabDiag = New-Object System.Windows.Forms.TabPage
$tabDiag.Text = 'ACE / CPU 检测'
$tabDiag.BackColor = $form.BackColor

$tabs.Controls.Add($tabMain)
$tabs.Controls.Add($tabDiag)
$form.Controls.Add($tabs)

# ---- 懒加载：切到「ACE / CPU 检测」标签时才做检测（启动时不跑 WMI，避免卡顿） ----
$script:diagLoaded = $false
$tabs.Add_SelectedIndexChanged({
    if ($tabs.SelectedIndex -eq 1 -and -not $script:diagLoaded) {
        $script:diagLoaded = $true
        $lblAceBody.Text = '正在检测 ACE 反作弊状态 …'
        $lblCpuBody.Text = '正在检测 CPU 虚拟化状态 …'
        $form.Refresh()
        $swDiag = [System.Diagnostics.Stopwatch]::StartNew()
        Update-DiagView
        $swDiag.Stop()
        Add-Log ('ACE / CPU 检测完成（' + [Math]::Round($swDiag.Elapsed.TotalSeconds, 1) + ' 秒）')
    }
})

# ---- 自绘 tab（浅色/深色都跟随调色板） ----
$tabs.Add_DrawItem({
    param($sender, $ev)
    $g = $ev.Graphics
    $idx = $ev.Index
    if ($idx -lt 0 -or $idx -ge $tabs.TabPages.Count) { return }
    $p = $script:pal
    $selected = ($tabs.SelectedIndex -eq $idx)
    $bgc = if ($selected) { $p.Panel } else { $p.Bg }
    $fgc = if ($selected) { $p.Text } else { $p.TabMuted }
    $br = New-Object System.Drawing.SolidBrush($bgc)
    $g.FillRectangle($br, $ev.Bounds)
    $br.Dispose()
    if ($selected) {
        $lineH = [Math]::Max(2, [int]($u * 0.14))
        $lb = New-Object System.Drawing.SolidBrush($p.Text)
        $g.FillRectangle($lb, $ev.Bounds.Left, $ev.Bounds.Bottom - $lineH, $ev.Bounds.Width, $lineH)
        $lb.Dispose()
    }
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $tb = New-Object System.Drawing.SolidBrush($fgc)
    $rect = New-Object System.Drawing.RectangleF($ev.Bounds.Left, $ev.Bounds.Top, $ev.Bounds.Width, ($ev.Bounds.Height - 2))
    $g.DrawString($tabs.TabPages[$idx].Text, $tabs.Font, $tb, $rect, $sf)
    $tb.Dispose()
})
$tabs.Add_SelectedIndexChanged({ $tabs.Invalidate() })

# OwnerDraw 只画 tab 本身；用同色图层盖住最后一个 tab 右侧的默认浅色条
$tabStripCover = New-Object System.Windows.Forms.Panel
$tabStripCover.BackColor = $script:pal.Bg
$tabStripCover.TabStop = $false
$form.Controls.Add($tabStripCover)
$tabStripCover.BringToFront()

function Update-TabStripCover {
    $used = $tabs.ItemSize.Width * $tabs.TabPages.Count
    $tabStripCover.Left = $tabs.Left + $used
    $tabStripCover.Top = $tabs.Top
    $tabStripCover.Height = $tabs.ItemSize.Height
    $tabStripCover.Width = [Math]::Max(0, $tabs.Width - $used)
}

# ---- 根布局：6 行，最后一行（日志）自适应占满剩余空间 ----
$root = New-Object System.Windows.Forms.TableLayoutPanel
$root.Dock = 'Fill'
$root.ColumnCount = 1
$root.RowCount = 6
$root.Padding = New-Object System.Windows.Forms.Padding($pad, $pad, $pad, $pad)
[void]$root.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 100)))
[void]$root.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::AutoSize, 0)))
[void]$root.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::AutoSize, 0)))
[void]$root.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::AutoSize, 0)))
[void]$root.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::Absolute, [int]($u * 3.2))))
[void]$root.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::AutoSize, 0)))
[void]$root.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::Percent, 100)))
$tabMain.Controls.Add($root)

# ---- 第 0 行：标题 ----
$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = '虚拟机监控程序 一键切换'
$lblTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 15, [System.Drawing.FontStyle]::Bold)
$lblTitle.AutoSize = $true
$lblTitle.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, [int]($u * 0.3))
$root.Controls.Add($lblTitle, 0, 0)

# ---- 第 1 行：说明文字（自动换行，随窗口宽度变化） ----
$lblSub = New-Object System.Windows.Forms.Label
$lblSub.Text = '三角洲等 ACE 反作弊游戏需要关闭；Docker Desktop (WSL2) 需要开启。两者互斥，切换后必须重启电脑才会生效。'
$lblSub.ForeColor = [System.Drawing.Color]::DimGray
$lblSub.AutoSize = $true
$lblSub.MaximumSize = New-Object System.Drawing.Size([int]($formW - 4 * $pad), 0)
$lblSub.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, $pad)
$root.Controls.Add($lblSub, 0, 1)

# ---- 第 2 行：状态面板 ----
$panel = New-Object System.Windows.Forms.Panel
$panel.Dock = 'Fill'
$panel.AutoSize = $true
$panel.BackColor = [System.Drawing.Color]::White
$panel.BorderStyle = 'FixedSingle'
$panel.Padding = New-Object System.Windows.Forms.Padding($pad)
$panel.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, $pad)
$root.Controls.Add($panel, 0, 2)

$panelLayout = New-Object System.Windows.Forms.TableLayoutPanel
$panelLayout.Dock = 'Fill'
$panelLayout.AutoSize = $true
$panelLayout.ColumnCount = 1
$panelLayout.RowCount = 3
[void]$panelLayout.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 100)))
for ($i = 0; $i -lt 3; $i++) {
    [void]$panelLayout.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::AutoSize, 0)))
}
$panel.Controls.Add($panelLayout)

$lblState = New-Object System.Windows.Forms.Label
$lblState.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 11, [System.Drawing.FontStyle]::Bold)
$lblState.AutoSize = $true
$lblState.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, [int]($u * 0.4))
$panelLayout.Controls.Add($lblState, 0, 0)

$lblBcd = New-Object System.Windows.Forms.Label
$lblBcd.ForeColor = [System.Drawing.Color]::DimGray
$lblBcd.AutoSize = $true
$lblBcd.MaximumSize = New-Object System.Drawing.Size([int]($formW - 4 * $pad), 0)
$lblBcd.Margin = New-Object System.Windows.Forms.Padding(0)
$panelLayout.Controls.Add($lblBcd, 0, 1)

$lblRuntime = New-Object System.Windows.Forms.Label
$lblRuntime.ForeColor = $script:pal.Muted
$lblRuntime.AutoSize = $true
$lblRuntime.MaximumSize = New-Object System.Drawing.Size([int]($formW - 4 * $pad), 0)
$lblRuntime.Margin = New-Object System.Windows.Forms.Padding(0)
$panelLayout.Controls.Add($lblRuntime, 0, 2)

# ---- 第 3 行：两个大按钮（等宽，高度按行高计算） ----
$btnRow = New-Object System.Windows.Forms.TableLayoutPanel
$btnRow.Dock = 'Fill'
$btnRow.ColumnCount = 2
$btnRow.RowCount = 1
$btnRow.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, $pad)
[void]$btnRow.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 50)))
[void]$btnRow.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 50)))
[void]$btnRow.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::Percent, 100)))
$root.Controls.Add($btnRow, 0, 3)

$btnFont = New-Object System.Drawing.Font('Microsoft YaHei UI', 10)

$btnGame = New-Object System.Windows.Forms.Button
$btnGame.Text = '关闭虚拟化 → 三角洲模式'
$btnGame.Font = $btnFont
$btnGame.Dock = 'Fill'
$btnGame.BackColor = [System.Drawing.Color]::FromArgb(255, 243, 232)
$btnGame.Margin = New-Object System.Windows.Forms.Padding(0, 0, [int]($pad / 2), 0)
$btnRow.Controls.Add($btnGame, 0, 0)

$btnDocker = New-Object System.Windows.Forms.Button
$btnDocker.Text = '开启虚拟化 → Docker 模式'
$btnDocker.Font = $btnFont
$btnDocker.Dock = 'Fill'
$btnDocker.BackColor = [System.Drawing.Color]::FromArgb(232, 245, 236)
$btnDocker.Margin = New-Object System.Windows.Forms.Padding([int]($pad / 2), 0, 0, 0)
$btnRow.Controls.Add($btnDocker, 1, 0)

# ---- 第 4 行：刷新按钮 + 上次操作 ----
$row4 = New-Object System.Windows.Forms.FlowLayoutPanel
$row4.Dock = 'Fill'
$row4.AutoSize = $true
$row4.WrapContents = $true
$row4.Margin = New-Object System.Windows.Forms.Padding(0, 0, 0, [int]($u * 0.4))
$root.Controls.Add($row4, 0, 4)

$btnRefresh = New-Object System.Windows.Forms.Button
$btnRefresh.Text = '刷新状态'
$btnRefresh.AutoSize = $true
$btnRefresh.Margin = New-Object System.Windows.Forms.Padding(0, 0, $pad, 0)
$row4.Controls.Add($btnRefresh)

$chkTheme = New-Object System.Windows.Forms.CheckBox
$chkTheme.Text = '深色主题'
$chkTheme.AutoSize = $true
$chkTheme.Margin = New-Object System.Windows.Forms.Padding(0, [int]($u * 0.5), $pad, 0)
$row4.Controls.Add($chkTheme)

$lblNote = New-Object System.Windows.Forms.Label
$lblNote.Text = ''
$lblNote.AutoSize = $true
$lblNote.ForeColor = [System.Drawing.Color]::DimGray
$lblNote.Margin = New-Object System.Windows.Forms.Padding(0, [int]($u * 0.5), 0, 0)
$row4.Controls.Add($lblNote)

# ---- 第 5 行：操作日志（占满剩余空间） ----
$txtLog = New-Object System.Windows.Forms.TextBox
$txtLog.Dock = 'Fill'
$txtLog.Multiline = $true
$txtLog.ReadOnly = $true
$txtLog.ScrollBars = 'Vertical'
$txtLog.Font = New-Object System.Drawing.Font('Consolas', 9)
$txtLog.BackColor = [System.Drawing.Color]::White
$txtLog.Margin = New-Object System.Windows.Forms.Padding(0)
$root.Controls.Add($txtLog, 0, 5)

# ---------------------------------------------------------------
# 选项卡 2：ACE 反作弊 / CPU 虚拟化 状态检测
# ---------------------------------------------------------------
$diagRoot = New-Object System.Windows.Forms.TableLayoutPanel
$diagRoot.Dock = 'Fill'
$diagRoot.ColumnCount = 1
$diagRoot.RowCount = 7
$diagRoot.Padding = New-Object System.Windows.Forms.Padding($pad)
[void]$diagRoot.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle([System.Windows.Forms.SizeType]::Percent, 100)))
for ($i = 0; $i -lt 6; $i++) { [void]$diagRoot.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::AutoSize, 0))) }
[void]$diagRoot.RowStyles.Add((New-Object System.Windows.Forms.RowStyle([System.Windows.Forms.SizeType]::Percent, 100)))
$tabDiag.Controls.Add($diagRoot)

$lblAceTitle = New-Object System.Windows.Forms.Label
$lblAceTitle.Text = 'ACE 反作弊状态'
$lblAceTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 12, [System.Drawing.FontStyle]::Bold)
$lblAceTitle.AutoSize = $true
$diagRoot.Controls.Add($lblAceTitle, 0, 0)

$lblAceBody = New-Object System.Windows.Forms.Label
$lblAceBody.AutoSize = $true
$lblAceBody.MaximumSize = New-Object System.Drawing.Size([int]($formW - 4 * $pad), 0)
$lblAceBody.Text = '（点击“刷新检测”读取）'
$diagRoot.Controls.Add($lblAceBody, 0, 1)

$diagFlow = New-Object System.Windows.Forms.FlowLayoutPanel
$diagFlow.Dock = 'Fill'
$diagFlow.AutoSize = $true
$diagFlow.WrapContents = $true
$diagFlow.Margin = New-Object System.Windows.Forms.Padding(0, [int]($u * 0.4), 0, $pad)
$diagRoot.Controls.Add($diagFlow, 0, 2)

$btnDiagRefresh = New-Object System.Windows.Forms.Button
$btnDiagRefresh.Text = '刷新检测'
$btnDiagRefresh.AutoSize = $true
$btnDiagRefresh.Margin = New-Object System.Windows.Forms.Padding(0, 0, $pad, 0)
$diagFlow.Controls.Add($btnDiagRefresh)

$btnAceGuide = New-Object System.Windows.Forms.Button
$btnAceGuide.Text = '更新 ACE 指引'
$btnAceGuide.AutoSize = $true
$btnAceGuide.Margin = New-Object System.Windows.Forms.Padding(0, 0, $pad, 0)
$diagFlow.Controls.Add($btnAceGuide)

$btnOpenAce = New-Object System.Windows.Forms.Button
$btnOpenAce.Text = '打开 ACE 目录'
$btnOpenAce.AutoSize = $true
$btnOpenAce.Margin = New-Object System.Windows.Forms.Padding(0, 0, $pad, 0)
$diagFlow.Controls.Add($btnOpenAce)

$lblCpuTitle = New-Object System.Windows.Forms.Label
$lblCpuTitle.Text = 'CPU 虚拟化状态'
$lblCpuTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 12, [System.Drawing.FontStyle]::Bold)
$lblCpuTitle.AutoSize = $true
$lblCpuTitle.Margin = New-Object System.Windows.Forms.Padding(0, $pad, 0, 0)
$diagRoot.Controls.Add($lblCpuTitle, 0, 3)

$lblCpuBody = New-Object System.Windows.Forms.Label
$lblCpuBody.AutoSize = $true
$lblCpuBody.MaximumSize = New-Object System.Drawing.Size([int]($formW - 4 * $pad), 0)
$lblCpuBody.Text = '（点击“刷新检测”读取）'
$diagRoot.Controls.Add($lblCpuBody, 0, 4)

$lblDiagHint = New-Object System.Windows.Forms.Label
$lblDiagHint.Text = '提示：ACE 只在启动游戏时工作，平时服务 / 驱动处于停止状态是正常的。'
$lblDiagHint.ForeColor = [System.Drawing.Color]::DimGray
$lblDiagHint.AutoSize = $true
$lblDiagHint.Margin = New-Object System.Windows.Forms.Padding(0, $pad, 0, 0)
$diagRoot.Controls.Add($lblDiagHint, 0, 5)

function Add-Log {
    param([string]$Message)
    $stamp = Get-Date -Format 'HH:mm:ss'
    $txtLog.AppendText('[' + $stamp + '] ' + $Message + [Environment]::NewLine)
    $txtLog.SelectionStart = $txtLog.TextLength
    $txtLog.ScrollToCaret()
}

function Update-View {
    $setting = Get-HvSetting
    $rt = Get-RuntimeInfo

    if ($null -eq $setting) {
        $lblState.Text = '当前：无法读取（需要管理员权限）'
        $lblState.ForeColor = $script:pal.Crimson
    } elseif ($setting -eq 'off') {
        $lblState.Text = '当前：虚拟化已关闭（三角洲模式）'
        $lblState.ForeColor = $script:pal.Accent
    } else {
        $lblState.Text = '当前：虚拟化已开启（Docker 模式）'
        $lblState.ForeColor = $script:pal.Green
    }

    $rawText = '?'
    if ($null -ne $setting) {
        if ([string]::IsNullOrEmpty($setting)) { $rawText = '未设置（默认 auto）' } else { $rawText = $setting }
    }
    $lblBcd.Text = 'BCD: hypervisorlaunchtype = ' + $rawText

    $hvText = if ($rt.HypervisorPresent) { 'hypervisor 正在运行' } else { 'hypervisor 未加载' }
    $dkText = if ($rt.DockerRunning) { 'Docker Desktop 运行中' } else { 'Docker Desktop 未运行' }
    $lblRuntime.Text = '实际: ' + $hvText + '   |   ' + $dkText

    $mismatch = $false
    if ($null -ne $setting) {
        if ($setting -eq 'off' -and $rt.HypervisorPresent) { $mismatch = $true }
        if (($setting -eq 'auto' -or $setting -eq '') -and -not $rt.HypervisorPresent) { $mismatch = $true }
    }
    if ($mismatch) {
        $lblRuntime.Text = $lblRuntime.Text + '   ← 需重启生效'
        $lblRuntime.ForeColor = $script:pal.Accent
    } else {
        $lblRuntime.ForeColor = $script:pal.Muted
    }

    $note = Read-StateNote
    if ([string]::IsNullOrEmpty($note)) { $lblNote.Text = '' } else { $lblNote.Text = '上次操作: ' + $note }
    # 注意：这里不再调用 Update-DiagView。检测改为切到「ACE / CPU 检测」标签时才加载（懒加载），
    # 否则启动时会被多条 WMI 查询阻塞数秒。
}

function Update-DiagView {
    param([switch]$Refresh)
    try {
        $ace = Get-AceInfo
        $lblAceBody.Text = Format-AceReport -ace $ace
    } catch {
        $lblAceBody.Text = 'ACE 检测失败：' + $_.Exception.Message
    }
    try {
        $cv = Get-CpuVirtInfo -Refresh:$Refresh
        $lblCpuBody.Text = Format-CpuReport -c $cv -setting (Get-HvSetting)
    } catch {
        $lblCpuBody.Text = 'CPU 虚拟化检测失败：' + $_.Exception.Message
    }
}

function Apply-Setting {
    param([string]$Target, [string]$HumanName)

    $rt = Get-RuntimeInfo

    if ($Target -eq 'off' -and $rt.DockerRunning) {
        $warn = [System.Windows.Forms.MessageBox]::Show(
            'Docker Desktop 正在运行。关闭 hypervisor 后，重启时 Docker 将无法启动。' + [Environment]::NewLine + [Environment]::NewLine + '继续吗？',
            '确认', 'YesNo', 'Warning')
        if ($warn -ne 'Yes') { Add-Log '已取消操作。'; return }
    }

    Add-Log ('正在设置 hypervisorlaunchtype = ' + $Target + ' ...')
    $result = Set-HvSetting -Value $Target

    if (-not $result.Success) {
        Add-Log ('设置失败 (exit ' + $result.ExitCode + ')：' + $result.Output)
        [System.Windows.Forms.MessageBox]::Show('设置失败，请查看日志。', '失败', 'OK', 'Error') | Out-Null
        return
    }

    $after = Get-HvSetting
    Save-StateNote -Value $Target -HumanName $HumanName
    Add-Log ('设置成功 → ' + $HumanName + '（BCD 当前值：' + $after + '）')
    Update-View

    $ans = [System.Windows.Forms.MessageBox]::Show(
        '设置已修改，必须重启电脑才会生效。' + [Environment]::NewLine + [Environment]::NewLine + '现在重启吗？（30 秒后自动重启，可用 shutdown /a 取消）',
        '需要重启', 'YesNo', 'Question')

    if ($ans -eq 'Yes') {
        if (Invoke-Reboot -DelaySeconds 30) {
            Add-Log '已计划 30 秒后重启，执行 shutdown /a 可取消。'
        } else {
            Add-Log '重启命令执行失败，请手动重启。'
        }
    } else {
        Add-Log '已跳过重启，请稍后手动重启。'
    }
}

$btnGame.Add_Click({
    Apply-Setting -Target 'off' -HumanName '三角洲模式（关闭虚拟化）'
})

$btnDocker.Add_Click({
    Apply-Setting -Target 'auto' -HumanName 'Docker 模式（开启虚拟化）'
})

$btnRefresh.Add_Click({
    Update-View
    Add-Log '已刷新状态。'
})

$btnDiagRefresh.Add_Click({
    $script:diagLoaded = $true
    Update-DiagView -Refresh
    Add-Log '已刷新 ACE / CPU 虚拟化检测。'
})

$btnOpenAce.Add_Click({
    $ace = Get-AceInfo
    if ($ace.Installed) {
        Start-Process -FilePath 'explorer.exe' -ArgumentList ('"' + $ace.Dir + '"') | Out-Null
    } else {
        [System.Windows.Forms.MessageBox]::Show('未找到 ACE 安装目录（C:\Program Files\AntiCheatExpert）。', 'HyperV-Switch') | Out-Null
    }
})

$btnAceGuide.Add_Click({
    $msg = @(
        'ACE 由游戏启动时自动更新，没有可独立运行的更新程序。',
        '',
        '官方常用的「更新 / 修复 ACE」步骤：',
        '1. 完全退出三角洲行动和启动器',
        '2. 以管理员身份运行 C:\Program Files\AntiCheatExpert\Uninstaller.exe 卸载 ACE',
        '   （或直接删除 C:\Program Files\AntiCheatExpert 整个文件夹）',
        '3. 重启电脑',
        '4. 重新打开游戏 —— 启动时会自动下载安装最新版 ACE',
        '',
        'WeGame / Steam 客户端的「修复游戏」也可以触发 ACE 重新安装。',
        '',
        '是否打开 ACE 安装目录？'
    ) -join [Environment]::NewLine
    $r = [System.Windows.Forms.MessageBox]::Show($msg, 'ACE 更新 / 修复指引', 'YesNo', 'Information')
    if ($r -eq 'Yes') {
        $ace = Get-AceInfo
        if ($ace.Installed) { Start-Process -FilePath 'explorer.exe' -ArgumentList ('"' + $ace.Dir + '"') | Out-Null }
    }
})

# ---------------------------------------------------------------
# 主题切换：浅色 / 深色（记住选择；首次按系统深浅色）
# ---------------------------------------------------------------
$ThemeFile = Join-Path $env:LOCALAPPDATA 'HyperV-Switch\theme.txt'
$script:suppressThemeEvent = $false

function Set-ChromeTheme {
    param([string]$Mode)
    try {
        if (-not ('DarkChrome' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class DarkChrome {
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    [DllImport("uxtheme.dll", CharSet=CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);
    public static void DarkTitle(IntPtr h) { int v = 1; DwmSetWindowAttribute(h, 20, ref v, 4); }
    public static void ResetTitle(IntPtr h) { int v = 0; DwmSetWindowAttribute(h, 20, ref v, 4); }
    public static void DarkScroll(IntPtr h) { SetWindowTheme(h, "DarkMode_Explorer", null); }
    public static void ResetScroll(IntPtr h) { SetWindowTheme(h, null, null); }
}
'@ -ErrorAction SilentlyContinue
        }
        if ($Mode -eq 'dark') {
            [DarkChrome]::DarkTitle($form.Handle) | Out-Null
            [DarkChrome]::DarkScroll($txtLog.Handle) | Out-Null
        } else {
            [DarkChrome]::ResetTitle($form.Handle) | Out-Null
            [DarkChrome]::ResetScroll($txtLog.Handle) | Out-Null
        }
    } catch { }
}

function Set-Theme {
    param([string]$Mode)

    if ($Mode -ne 'dark') { $Mode = 'light' }
    $script:themeMode = $Mode
    $p = $script:themePalettes[$Mode]
    $script:pal = $p

    $form.BackColor = $p.Bg
    $form.ForeColor = $p.Text
    $tabMain.BackColor = $p.Bg
    $tabDiag.BackColor = $p.Bg
    $tabStripCover.BackColor = $p.Bg

    $lblSub.ForeColor = $p.Muted
    $panel.BackColor = $p.Panel
    $lblBcd.ForeColor = $p.Muted
    $lblRuntime.ForeColor = $p.Muted
    $lblNote.ForeColor = $p.Muted
    $lblDiagHint.ForeColor = $p.Muted

    $txtLog.BackColor = $p.LogBg
    $txtLog.ForeColor = $p.LogFg

    $btnGame.BackColor = $p.GameBg
    $btnGame.ForeColor = $p.GameFg
    $btnDocker.BackColor = $p.DockerBg
    $btnDocker.ForeColor = $p.DockerFg

    foreach ($b in @($btnRefresh, $btnDiagRefresh, $btnAceGuide, $btnOpenAce)) {
        $b.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
        $b.BackColor = $p.BtnBg
        $b.ForeColor = $p.BtnFg
        $b.FlatAppearance.BorderColor = $p.Muted
    }

    $chkTheme.ForeColor = $p.Text

    $script:suppressThemeEvent = $true
    $chkTheme.Checked = ($Mode -eq 'dark')
    $script:suppressThemeEvent = $false

    Set-ChromeTheme -Mode $Mode

    $tabs.Invalidate()
}

$chkTheme.Add_CheckedChanged({
    if ($script:suppressThemeEvent) { return }
    $mode = if ($chkTheme.Checked) { 'dark' } else { 'light' }
    Set-Theme -Mode $mode
    Update-View
    try { [System.IO.File]::WriteAllText($ThemeFile, $mode) } catch { }
    Add-Log ('已切换为' + $(if ($mode -eq 'dark') { '深色' } else { '浅色' }) + '主题')
})

# 窗口缩放时重新计算换行宽度，保证文字始终完整可见
$form.Add_Resize({
    Update-TabStripCover
    $wAvail = [int][Math]::Max(160, $form.ClientSize.Width - 4 * $pad)
    $sz = New-Object System.Drawing.Size($wAvail, 0)
    $lblSub.MaximumSize = $sz
    $lblBcd.MaximumSize = $sz
    $lblRuntime.MaximumSize = $sz
    $lblAceBody.MaximumSize = $sz
    $lblCpuBody.MaximumSize = $sz
})

$form.Add_Shown({
    # 主题：优先上次选择，没有记录则跟随系统深浅色
    $tmode = ''
    try { if (Test-Path -LiteralPath $ThemeFile) { $tmode = (Get-Content -LiteralPath $ThemeFile -Raw).Trim() } } catch { }
    if ($tmode -ne 'dark' -and $tmode -ne 'light') {
        $tmode = 'light'
        try {
            $persTh = Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -ErrorAction SilentlyContinue
            if ($persTh -and $null -ne $persTh.AppsUseLightTheme -and [int]$persTh.AppsUseLightTheme -eq 0) { $tmode = 'dark' }
        } catch { }
    }
    Set-Theme -Mode $tmode
    Update-TabStripCover

    Add-Log '工具已启动（管理员权限）。'
    $s = Get-HvSetting
    $shown = '(未设置/默认 auto)'
    if (-not [string]::IsNullOrEmpty($s)) { $shown = $s }
    Add-Log ('当前 BCD: hypervisorlaunchtype = ' + $shown)
    Update-View
})

# 隐藏背后的控制台窗口，让 GUI 看起来像一个独立程序
try {
    if (-not ('ConsoleHider' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class ConsoleHider {
    [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
'@ -ErrorAction SilentlyContinue
    }
    $hWnd = [ConsoleHider]::GetConsoleWindow()
    if ($hWnd -ne [IntPtr]::Zero) { [ConsoleHider]::ShowWindow($hWnd, 0) | Out-Null }
} catch { }

# ---- 全局未处理异常记录：写到 %LOCALAPPDATA%\HyperV-Switch\error.log（含堆栈） ----
try {
    [System.Windows.Forms.Application]::SetUnhandledExceptionMode([System.Windows.Forms.UnhandledExceptionMode]::CatchException)
    [System.Windows.Forms.Application]::add_ThreadException({
        param($snd, $e)
        $errLog = Join-Path $env:LOCALAPPDATA 'HyperV-Switch\error.log'
        try {
            $dir = Split-Path -Parent $errLog
            if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
            $entry = ('[' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '] ' + $e.Exception.ToString() + [Environment]::NewLine)
            [System.IO.File]::AppendAllText($errLog, $entry, (New-Object System.Text.UTF8Encoding($true)))
        } catch { }
        try {
            [System.Windows.Forms.MessageBox]::Show(
                ('出现内部错误：' + $e.Exception.Message + [Environment]::NewLine + [Environment]::NewLine +
                 '详细信息已写入：' + $errLog + [Environment]::NewLine + '请把这个文件发给开发者。'),
                'HyperV-Switch 错误', 'OK', 'Error') | Out-Null
        } catch { }
    })
} catch { }

[void]$form.ShowDialog()
