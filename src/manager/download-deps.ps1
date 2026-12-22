$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$AgentDir = Join-Path $Root 'src\agent'
$LibreDir = Join-Path $Root 'libre'
$TmpDir = Join-Path $env:TEMP 'phonebox_razer_deps'

New-Item -ItemType Directory -Force -Path $AgentDir, $LibreDir, $TmpDir | Out-Null

# 1. PhoneBox Agent v0.12.0 (official upstream release)
$agentExe = Join-Path $AgentDir 'PhoneBoxAgent.exe'
if (-not (Test-Path $agentExe)) {
    Write-Host 'Downloading PhoneBoxAgent v0.12.0 (win-x64)...'
    $agentZip = Join-Path $TmpDir 'phonebox-agent.zip'
    $agentUrl = 'https://github.com/ersinkoc/phonebox/releases/download/v0.12.0/PhoneBoxAgent-0.12.0-win-x64.zip'
    Invoke-WebRequest -Uri $agentUrl -OutFile $agentZip -UseBasicParsing
    Expand-Archive -Path $agentZip -DestinationPath $AgentDir -Force
    Remove-Item (Join-Path $AgentDir '*.pdb'), (Join-Path $AgentDir 'config.default.linux.json'), (Join-Path $AgentDir 'config.default.macos.json'), (Join-Path $AgentDir 'web.config'), (Join-Path $AgentDir 'aspnetcorev2_inprocess.dll') -Force -ErrorAction SilentlyContinue
    Write-Host 'PhoneBoxAgent downloaded.'
}

# 2. LibreHardwareMonitor v0.9.6 (portable)
$lhmExe = Join-Path $LibreDir 'LibreHardwareMonitor.exe'
if (-not (Test-Path $lhmExe)) {
    Write-Host 'Downloading LibreHardwareMonitor v0.9.6...'
    $lhmZip = Join-Path $TmpDir 'lhm.zip'
    $lhmCfgBackup = $null
    $lhmCfg = Join-Path $LibreDir 'LibreHardwareMonitor.config'
    if (Test-Path $lhmCfg) { $lhmCfgBackup = [System.IO.File]::ReadAllText($lhmCfg) }
    $lhmUrl = 'https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip'
    Invoke-WebRequest -Uri $lhmUrl -OutFile $lhmZip -UseBasicParsing
    Expand-Archive -Path $lhmZip -DestinationPath $LibreDir -Force
    if ($lhmCfgBackup) { [System.IO.File]::WriteAllText($lhmCfg, $lhmCfgBackup) }
    Remove-Item (Join-Path $LibreDir '*.pdb'), (Join-Path $LibreDir '*.xml') -Force -ErrorAction SilentlyContinue
    foreach ($loc in @('de','es','fr','it','ja','pl','ru','sv','tr','zh-CN','zh-Hant')) {
        $lp = Join-Path $LibreDir $loc
        if (Test-Path $lp) { Remove-Item $lp -Recurse -Force -ErrorAction SilentlyContinue }
    }
    Write-Host 'LibreHardwareMonitor downloaded.'
}

Remove-Item $TmpDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'All upstream dependencies ready.'
