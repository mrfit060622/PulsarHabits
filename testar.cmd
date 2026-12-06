@echo off
chcp 65001 >nul
cd /d "%~dp0"
if not exist logs-teste mkdir logs-teste
set SAIDA=logs-teste\resultado.txt
echo Teste em %DATE% %TIME% > %SAIDA%

echo.
echo == 1/3 Testes .NET (pode levar 1 minuto)...
echo == dotnet test >> %SAIDA%
dotnet test PulsarHabits.sln >> %SAIDA% 2>&1
echo DOTNET_EXIT=%ERRORLEVEL% >> %SAIDA%

echo == 2/3 Preparando o bridge (venv + dependencias)...
echo == venv do bridge >> %SAIDA%
if not exist bridge\.venv\Scripts\python.exe python -m venv bridge\.venv >> %SAIDA% 2>&1
bridge\.venv\Scripts\python.exe -m pip install -q -r bridge\requirements.txt pytest >> %SAIDA% 2>&1
echo PIP_EXIT=%ERRORLEVEL% >> %SAIDA%

echo == 3/3 Testes do bridge...
echo == pytest bridge >> %SAIDA%
bridge\.venv\Scripts\python.exe -m pytest -q bridge\tests >> %SAIDA% 2>&1
echo PYTEST_EXIT=%ERRORLEVEL% >> %SAIDA%

echo == logs do bot >> %SAIDA%
copy /y "%LOCALAPPDATA%\PulsarHabits\logs\*.log" logs-teste\ >nul 2>&1
echo FIM >> %SAIDA%

echo.
type %SAIDA%
echo.
echo Pronto. Resultado em logs-teste\resultado.txt. Agora rode iniciar-bridge.cmd.
pause
