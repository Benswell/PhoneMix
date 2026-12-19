@echo off
setlocal
cd /d "%~dp0"
dotnet --list-sdks 2>nul | findstr /B /C:"10." >nul
if errorlevel 1 (
    echo Please install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0
    if /I not "%~1"=="--no-pause" pause
    exit /b 1
)
dotnet publish ".\src\PhoneMix.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ".\publish"
if errorlevel 1 (
    echo Build failed.
    if /I not "%~1"=="--no-pause" pause
    exit /b 1
)
echo Ready: "%CD%\publish\PhoneMix.exe"
if /I not "%~1"=="--no-pause" pause
exit /b 0
