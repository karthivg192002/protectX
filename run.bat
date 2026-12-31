
@echo off
title ProtectX - Application Launcher

echo ========================================
echo        Starting ProtectX Application
echo ========================================

:: Start Frontend
start "ProtectX Frontend" cmd /k "cd /d E:\poc\protectX\frontend && npm start"

:: Start Backend
start "ProtectX Backend" cmd /k "cd /d E:\poc\protectX\backend\src\protectZ.api && dotnet run"

echo.
echo Frontend and Backend startup commands executed.
echo ========================================

exit
