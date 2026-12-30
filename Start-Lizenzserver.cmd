@echo off
cd /d "%~dp0"
node license-service.mjs serve --data=server-data
if errorlevel 1 pause
