@echo off
chcp 65001 >nul
cd /d "%~dp0"
if not exist bridge\.venv\Scripts\python.exe (
  echo Rode testar.cmd primeiro: ele cria o ambiente do bridge.
  pause
  exit /b 1
)
echo Bridge iniciando em http://127.0.0.1:8765 - deixe esta janela aberta.
echo Logs em bridge\logs\bridge.log
bridge\.venv\Scripts\python.exe bridge\claude_bridge.py
pause
