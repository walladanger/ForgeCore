@echo off
title ForgeCore Foundry v0.2.1
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-ForgeCore-Stack.ps1"
pause
