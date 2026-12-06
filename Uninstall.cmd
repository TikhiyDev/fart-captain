@echo off
title FartCaptain - Uninstall
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall.ps1" %*
if errorlevel 1 (
  echo.
  echo Uninstall failed. Read the message above before retrying.
)
echo.
pause
