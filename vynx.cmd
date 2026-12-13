@echo off
setlocal
if exist "%~dp0dist\vynx.exe" (
  "%~dp0dist\vynx.exe" %*
) else (
  dotnet run --project "%~dp0Vynx.csproj" -- %*
)
