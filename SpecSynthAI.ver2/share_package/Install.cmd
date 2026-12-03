@echo off
rem Double-click to install SpecSynth AI.ver2 for Revit 2027 (close Revit first).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-SpecSynthAI-ver2.ps1" %*
echo.
pause
