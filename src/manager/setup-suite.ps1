param(
    [ValidateSet('Install', 'Uninstall', 'ToggleStartup')]
    [string]$Action = 'Install',
    [switch]$StartupOn,
    [switch]$KeepConfig,
    [switch]$RemoveApk,
    [switch]$StartAfterInstall
)

$ErrorActionPreference = 'Stop'

$Root       = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$AgentExe   = Join-Path $Root 'src\agent\PhoneBoxAgent.exe'
$HubExe     = Join-Path $Root 'src\hub\PhoneBoxHub.exe'
$LhmExe     = Join-Path $Root 'libre\LibreHardwareMonitor.exe'
$ManagerExe = Join-Path $Root 'PhoneBoxRazer.exe'
$IconFile   = Join-Path $Root 'src\manager\app.ico'
$DocxFile   = Join-Path $Root 'docs\Huong_Dan_PhoneBox_Razer.docx'
$UninstCmd  = Join-Path $Root 'uninstall.cmd'
$ApkFile    = Join-Path $Root 'apk\PhoneBoxRazer-A21s.apk'

$StartMenuRoot = [Environment]::GetFolderPath('Programs')
$StartupDir    = [Environment]::GetFolderPath('Startup')
$DesktopDir    = [Environment]::GetFolderPath('Desktop')
$MenuFolder    = Join-Path $StartMenuRoot 'PhoneBox Razer'
$RegPath       = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PhoneBoxRazer'

function Make-Shortcut($lnkPath, $target, $args, $workDir, $icon, $winStyle = 1, $desc = '') {
    $shell = New-Object -ComObject WScript.Shell
    $sc = $shell.CreateShortcut($lnkPath)
    $sc.TargetPath = $target
    if ($args) { $sc.Arguments = $args }
    if ($workDir) { $sc.WorkingDirectory = $workDir }
    if ($icon -and (Test-Path $icon)) { $sc.IconLocation = "$icon,0" }
    $sc.WindowStyle = $winStyle
    if ($desc) { $sc.Description = $desc }
    $sc.Save()
}

function Remove-IfExists($path) {
    if (Test-Path $path) {
        Remove-Item -Path $path -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Stop-SuiteProcesses {
    Get-Process -Name 'PhoneBoxAgent', 'PhoneBoxHub', 'lock-watch' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Get-CimInstance Win32_Process -Filter "Name='node.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like '*media-hub.mjs*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}

if ($Action -eq 'ToggleStartup') {
    $agentLnk = Join-Path $StartupDir 'PhoneBoxRazer-Agent.lnk'
    $hubLnk   = Join-Path $StartupDir 'PhoneBoxRazer-MediaHub.lnk'
    if ($StartupOn) {
        Make-Shortcut $agentLnk $AgentExe '' (Split-Path $AgentExe) $IconFile 7 'PhoneBox Agent'
        Make-Shortcut $hubLnk $HubExe '' (Split-Path $HubExe) $IconFile 7 'PhoneBox Native Media Hub & Lock Watcher'
        Write-Host 'Startup shortcuts enabled.'
    } else {
        Remove-IfExists $agentLnk
        Remove-IfExists $hubLnk
        Write-Host 'Startup shortcuts disabled.'
    }
    exit 0
}

if ($Action -eq 'Install') {
    # Remove legacy loose shortcuts
    Remove-IfExists (Join-Path $StartupDir 'PhoneBox.lnk')
    Remove-IfExists (Join-Path $StartupDir 'PhoneBoxMediaHub.lnk')
    Remove-IfExists (Join-Path $StartMenuRoot 'PhoneBox.lnk')
    Remove-IfExists (Join-Path $StartMenuRoot 'LibreHardwareMonitor.lnk')

    # Start Menu folder
    New-Item -ItemType Directory -Force -Path $MenuFolder | Out-Null
    Make-Shortcut (Join-Path $MenuFolder 'PhoneBox Razer.lnk') $ManagerExe '' $Root $IconFile 1 'PhoneBox Razer Control Center'
    Make-Shortcut (Join-Path $MenuFolder 'LibreHardwareMonitor (Cam bien PC).lnk') $LhmExe '' (Split-Path $LhmExe) $LhmExe 1 'LibreHardwareMonitor'
    if (Test-Path $DocxFile) {
        Make-Shortcut (Join-Path $MenuFolder 'Huong dan PhoneBox Razer.lnk') $DocxFile '' (Split-Path $DocxFile) '' 1 'Huong dan su dung PhoneBox Razer'
    }
    Make-Shortcut (Join-Path $MenuFolder 'Go cai dat PhoneBox Razer.lnk') $UninstCmd '' $Root $IconFile 1 'Go cai dat PhoneBox Razer'

    # Startup shortcuts
    Make-Shortcut (Join-Path $StartupDir 'PhoneBoxRazer-Agent.lnk') $AgentExe '' (Split-Path $AgentExe) $IconFile 7 'PhoneBox Agent'
    Make-Shortcut (Join-Path $StartupDir 'PhoneBoxRazer-MediaHub.lnk') $HubExe '' (Split-Path $HubExe) $IconFile 7 'PhoneBox Native Media Hub & Lock Watcher'

    # Register HKCU Uninstall entry (Windows Settings -> Installed Apps)
    $bytes = (Get-ChildItem $Root -Recurse -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
    $sizeKb = [int][math]::Ceiling(($bytes) / 1024.0)
    New-Item -Path $RegPath -Force | Out-Null
    Set-ItemProperty -Path $RegPath -Name 'DisplayName' -Value 'PhoneBox Razer Control Suite'
    Set-ItemProperty -Path $RegPath -Name 'DisplayVersion' -Value '2.1.0'
    Set-ItemProperty -Path $RegPath -Name 'Publisher' -Value 'PhoneBox Razer Custom'
    Set-ItemProperty -Path $RegPath -Name 'InstallLocation' -Value $Root
    Set-ItemProperty -Path $RegPath -Name 'DisplayIcon' -Value "$ManagerExe,0"
    Set-ItemProperty -Path $RegPath -Name 'UninstallString' -Value "cmd.exe /c `"$UninstCmd`""
    Set-ItemProperty -Path $RegPath -Name 'NoModify' -Value 1 -Type DWord
    Set-ItemProperty -Path $RegPath -Name 'NoRepair' -Value 0 -Type DWord
    Set-ItemProperty -Path $RegPath -Name 'EstimatedSize' -Value $sizeKb -Type DWord

    if ($StartAfterInstall) {
        Stop-SuiteProcesses
        Start-Sleep -Seconds 1
        Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = "`"$AgentExe`"" } | Out-Null
        Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = "`"$HubExe`"" } | Out-Null
    }

    Write-Host "INSTALL_OK ($sizeKb KB)"
    exit 0
}

if ($Action -eq 'Uninstall') {
    Stop-SuiteProcesses
    Get-Process -Name 'PhoneBoxRazer' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 1

    Remove-IfExists $MenuFolder
    Remove-IfExists (Join-Path $StartupDir 'PhoneBoxRazer-Agent.lnk')
    Remove-IfExists (Join-Path $StartupDir 'PhoneBoxRazer-MediaHub.lnk')
    Remove-IfExists (Join-Path $StartupDir 'PhoneBox.lnk')
    Remove-IfExists (Join-Path $StartupDir 'PhoneBoxMediaHub.lnk')
    Remove-IfExists (Join-Path $DesktopDir 'PhoneBox Razer.lnk')
    if (Test-Path $RegPath) { Remove-Item -Path $RegPath -Force -ErrorAction SilentlyContinue }

    if ($RemoveApk) {
        $adb = Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'
        if (-not (Test-Path $adb)) {
            $cmd = Get-Command adb -ErrorAction SilentlyContinue
            if ($cmd) { $adb = $cmd.Source } else { $adb = $null }
        }
        if ($adb) {
            try { & $adb uninstall net.oxog.phonebox.deskpanel | Out-Null } catch {}
        }
    }

    if (-not $KeepConfig) {
        Remove-IfExists (Join-Path $env:APPDATA 'PhoneBox')
    }

    # Schedule delayed removal of install directory so uninstall.cmd exits cleanly
    $cmdLine = "cmd.exe /c timeout /t 2 /nobreak >nul & rmdir /s /q `"$Root`""
    Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine } | Out-Null

    Write-Host 'UNINSTALL_OK'
    exit 0
}
