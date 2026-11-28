@echo off
rem Doppio clic per compilare: la finestra resta aperta alla fine, anche in caso di errore.
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Packaging\Build-Windows.ps1"
echo.
pause
