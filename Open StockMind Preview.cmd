@echo off
setlocal
cd /d "%~dp0"
set "SitePreview=true"
set "PREVIEW_URL=http://localhost:5303"
set "PREVIEW_HOME=%PREVIEW_URL%/home/index.html"
curl.exe --silent --fail --max-time 2 --output NUL "%PREVIEW_HOME%"
if not errorlevel 1 (
    if /i not "%~1"=="--no-browser" start "" "%PREVIEW_HOME%"
    exit /b 0
)

dotnet build StockMind.csproj --no-restore --output bin/DesktopPreview
if errorlevel 1 (
    echo Build failed. Open the solution in Visual Studio and restore NuGet packages, then try again.
    if /i not "%~1"=="--no-browser" pause
    exit /b 1
)

if /i not "%~1"=="--no-browser" start "" /b powershell.exe -NoProfile -Command "for ($i = 0; $i -lt 40; $i++) { curl.exe --silent --fail --max-time 1 --output NUL $env:PREVIEW_HOME; if ($LASTEXITCODE -eq 0) { Start-Process $env:PREVIEW_HOME; break }; Start-Sleep -Milliseconds 250 }"
echo Preview: %PREVIEW_HOME%
echo Keep this window open while viewing the site. Press Ctrl+C to stop it.
dotnet bin\DesktopPreview\StockMind.dll --urls "%PREVIEW_URL%"
if errorlevel 1 if /i not "%~1"=="--no-browser" pause
