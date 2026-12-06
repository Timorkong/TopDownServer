@echo off
setlocal

set "SCRIPT_DIR=%~dp0"
for %%I in ("%SCRIPT_DIR%..\..") do set "SERVER_ROOT=%%~fI"
if "%CLIENT_DIR%"=="" set "CLIENT_DIR=%SERVER_ROOT%\..\Client"
set "LUBAN_DLL=%SCRIPT_DIR%Tools\Luban\Luban.dll"
set "CONF_ROOT=%SCRIPT_DIR%"
set "SERVER_CODE=%SERVER_ROOT%\Generated\Config"
set "SERVER_DATA=%SERVER_ROOT%\Config\Json"
set "TMP_DIR=%TEMP%\topdown-luban"

if not exist "%LUBAN_DLL%" (
  echo Luban.dll not found: %LUBAN_DLL%
  exit /b 1
)

if exist "%TMP_DIR%" rmdir /s /q "%TMP_DIR%"
mkdir "%TMP_DIR%\code" "%TMP_DIR%\data"

python "%CONF_ROOT%generate_tables.py"
if errorlevel 1 exit /b %errorlevel%

dotnet "%LUBAN_DLL%" ^
  -t client ^
  -c cs-simple-json ^
  -d json ^
  --conf "%CONF_ROOT%luban.conf" ^
  -x outputCodeDir="%TMP_DIR%\code" ^
  -x outputDataDir="%TMP_DIR%\data" ^
  -x pathValidator.rootDir="%CLIENT_DIR%" ^
  %*

if not exist "%SERVER_CODE%" mkdir "%SERVER_CODE%"
if not exist "%SERVER_DATA%" mkdir "%SERVER_DATA%"
del /q "%SERVER_CODE%\*.cs" 2>nul
copy /y "%TMP_DIR%\code\*.cs" "%SERVER_CODE%" >nul
copy /y "%TMP_DIR%\data\*.json" "%SERVER_DATA%" >nul

if exist "%CLIENT_DIR%" (
  set "CLIENT_CODE=%CLIENT_DIR%\Packages\com.topdown.data\Runtime\Generated"
  set "CLIENT_DATA=%CLIENT_DIR%\Assets\Data\Table"
  if not exist "%CLIENT_CODE%" mkdir "%CLIENT_CODE%"
  if not exist "%CLIENT_DATA%" mkdir "%CLIENT_DATA%"
  del /q "%CLIENT_CODE%\*.cs" 2>nul
  copy /y "%TMP_DIR%\code\*.cs" "%CLIENT_CODE%" >nul
  copy /y "%TMP_DIR%\data\*.json" "%CLIENT_DATA%" >nul
  echo client output: %CLIENT_CODE%
)

echo server output: %SERVER_CODE%
endlocal
