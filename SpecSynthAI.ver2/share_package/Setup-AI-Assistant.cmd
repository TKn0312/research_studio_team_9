@echo off
rem Double-click ONCE after Install.cmd: downloads the Python packages for the AI Spec Assistant and the Companion website.
rem About 2-4 GB and 10-20 minutes; needs internet. Revit can stay open.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-SpecSynthAI-ver2.ps1" -SetupAI %*
echo.
pause
