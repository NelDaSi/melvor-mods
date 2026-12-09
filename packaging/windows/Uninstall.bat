@echo off
rem Double-click to remove Melvor Mods (the game itself is never touched).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" -Uninstall
