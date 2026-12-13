@echo off
setlocal
if exist "%~dp0dist\vix.exe" (
  "%~dp0dist\vix.exe" %*
) else (
  dotnet run --project "%~dp0Vynx.csproj" -- vix %*
)
