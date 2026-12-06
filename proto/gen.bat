@echo off
rem Export proto: C# into Unity Data package + descriptor set.
setlocal

set "SCRIPT_DIR=%~dp0"
set "SERVER_ROOT=%SCRIPT_DIR%.."
if "%CLIENT_DIR%"=="" set "CLIENT_DIR=%SERVER_ROOT%\..\Client"
set "SRC_DIR=%SCRIPT_DIR%src"
set "OUT_CS_DIR=%CLIENT_DIR%\Packages\com.topdown.data\Runtime\ProtoGenerated"
set "OUT_SERVER_DIR=%SERVER_ROOT%\Generated"
set "OUT_PB_DIR=%SCRIPT_DIR%out"

where protoc >nul 2>nul
if errorlevel 1 (
  echo protoc not found. Install from https://github.com/protocolbuffers/protobuf/releases
  exit /b 1
)

if not exist "%OUT_CS_DIR%" mkdir "%OUT_CS_DIR%"
if not exist "%OUT_SERVER_DIR%" mkdir "%OUT_SERVER_DIR%"
if not exist "%OUT_PB_DIR%" mkdir "%OUT_PB_DIR%"

del /q "%OUT_CS_DIR%\*.cs" 2>nul

protoc -I "%SRC_DIR%" --csharp_out="%OUT_CS_DIR%" --descriptor_set_out="%OUT_PB_DIR%\topdown.pb" "%SRC_DIR%\*.proto"
protoc -I "%SRC_DIR%" --csharp_out="%OUT_SERVER_DIR%" "%SRC_DIR%\*.proto"
if errorlevel 1 exit /b 1

echo C# output: %OUT_CS_DIR%
echo server C#: %OUT_SERVER_DIR%
echo descriptor: %OUT_PB_DIR%\topdown.pb
