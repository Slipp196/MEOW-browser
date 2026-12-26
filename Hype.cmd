@echo off
if exist "%~dp0release-MEOW-v1\MEOW.exe" (
  start "" "%~dp0release-MEOW-v1\MEOW.exe"
  exit /b
)
echo Не найдена готовая сборка release-MEOW-v1. Запустите publish.ps1 для сборки.
pause
