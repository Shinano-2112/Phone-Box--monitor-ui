@echo off
chcp 65001 >nul
title Cai dat / Sua chua PhoneBox Razer Control Suite
echo ================================================================
echo   PHONEBOX RAZER CONTROL SUITE v2.1 - CAI DAT / SUA CHUA
echo ================================================================
echo.
if not exist "%~dp0src\agent\PhoneBoxAgent.exe" (
  echo [!] Chua co PhoneBoxAgent.exe - dang tu dong tai thanh phan goc...
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0src\manager\download-deps.ps1"
) else if not exist "%~dp0libre\LibreHardwareMonitor.exe" (
  echo [!] Chua co LibreHardwareMonitor.exe - dang tu dong tai thanh phan goc...
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0src\manager\download-deps.ps1"
)
if not exist "%APPDATA%\PhoneBox\config.json" (
  if exist "%~dp0config\config.template.json" (
    mkdir "%APPDATA%\PhoneBox" 2>nul
    copy /Y "%~dp0config\config.template.json" "%APPDATA%\PhoneBox\config.json" >nul
    echo [OK] Da khoi tao config.json tu mau giao dien Razer.
  )
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0src\manager\setup-suite.ps1" -Action Install -StartAfterInstall
if errorlevel 1 (
  echo.
  echo [LOI] Qua trinh cai dat gap su co.
  pause
  exit /b 1
)
echo.
echo [OK] Da cai dat shortcuts, tu khoi dong va dang ky Installed Apps.
echo      Dang mo PhoneBox Razer Control Center...
start "" "%~dp0PhoneBoxRazer.exe"
timeout /t 2 /nobreak >nul
