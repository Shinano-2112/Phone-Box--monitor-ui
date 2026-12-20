@echo off
chcp 65001 >nul
title Go cai dat PhoneBox Razer Control Suite
echo ================================================================
echo   PHONEBOX RAZER CONTROL SUITE v2.1 - GO CAI DAT
echo ================================================================
echo.
set /p CONF="Ban co chac chan muon go cai dat PhoneBox Razer? [Y/N]: "
if /I not "%CONF%"=="Y" (
  echo Da huy go cai dat.
  timeout /t 2 /nobreak >nul
  exit /b 0
)

set /p KEEP="Giu lai file cau hinh (config.json)? [Y/N, mac dinh Y]: "
set KEEP_ARG=-KeepConfig
if /I "%KEEP%"=="N" set KEEP_ARG=

set /p RMAPK="Go luon app PhoneBox tren dien thoai A21s qua ADB? [Y/N, mac dinh N]: "
set APK_ARG=
if /I "%RMAPK%"=="Y" set APK_ARG=-RemoveApk

echo.
echo Dang dung dich vu va go cai dat...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0src\manager\setup-suite.ps1" -Action Uninstall %KEEP_ARG% %APK_ARG%
echo.
echo [OK] Da go cai dat PhoneBox Razer Control Suite.
echo      (Luu y: neu LibreHardwareMonitor van dang mo o khay he thong, ban co the thoat no thu cong.)
timeout /t 3 /nobreak >nul
