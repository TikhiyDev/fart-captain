@echo off
title FartCaptain - Update
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Update.ps1" %*
if errorlevel 1 (
  echo.
  echo Update failed. Read the message above before retrying.
)
echo.
pause
