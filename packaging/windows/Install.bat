@echo off
rem Double-click to install Melvor Mods. Runs install.ps1 (nothing to type, no admin rights needed).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
