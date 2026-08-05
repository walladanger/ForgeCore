@echo off
title LLM Control Center
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-ForgeCore-Stack.ps1"
pause
