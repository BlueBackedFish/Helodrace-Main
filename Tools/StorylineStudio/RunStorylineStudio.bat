@echo off
chcp 65001 >nul
setlocal
set "TARGET=%~dp0server.py"

start "" "http://127.0.0.1:8770"
python "%TARGET%" %*
pause
