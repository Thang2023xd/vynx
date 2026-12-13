@echo off
setlocal EnableExtensions
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 goto no_sdk

if not exist build mkdir build
if not exist dist mkdir dist
if not exist dist\licenses mkdir dist\licenses

echo [Vynx Suite] Publishing vynx.exe...
dotnet publish Vynx.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:AssemblyName=vynx -p:ApplicationIcon="%CD%\assets\vynx.ico" -o "%CD%\build\publish-vynx"
if errorlevel 1 goto failed
copy /Y build\publish-vynx\vynx.exe dist\vynx.exe >nul
if errorlevel 1 goto failed

echo.
echo [Vynx Suite] Publishing vix.exe...
dotnet publish Vynx.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:AssemblyName=vix -p:ApplicationIcon="%CD%\assets\vix.ico" -o "%CD%\build\publish-vix"
if errorlevel 1 goto failed
copy /Y build\publish-vix\vix.exe dist\vix.exe >nul
if errorlevel 1 goto failed

echo.
echo [Vynx Suite] Copying legal notices...
copy /Y LICENSE dist\licenses\Vynx-MIT.txt >nul
copy /Y licenses\dotnet\LICENSE.txt dist\licenses\DotNet-LICENSE.txt >nul
copy /Y licenses\dotnet\ThirdPartyNotices.txt dist\licenses\DotNet-ThirdPartyNotices.txt >nul
copy /Y THIRD_PARTY_NOTICES.md dist\licenses\THIRD_PARTY_NOTICES.md >nul

echo.
echo Build complete:
echo   %CD%\dist\vynx.exe
echo   %CD%\dist\vix.exe
echo   %CD%\dist\licenses\
if not defined GITHUB_ACTIONS pause
exit /b 0

:no_sdk
echo The .NET 8 SDK is required to build the suite.
goto failed

:failed
echo.
echo Build failed. Check the error above.
if not defined GITHUB_ACTIONS pause
exit /b 1
