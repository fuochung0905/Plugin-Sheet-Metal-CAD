@echo off
setlocal
cd /d "%~dp0"
title Build MasterCADSuite_Setup.exe (Release)

echo [1/3] Build Release bundle (Acad2025_Release)...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0BuildReleaseBundle.ps1"
if errorlevel 1 (
    echo [LOI] BuildReleaseBundle.ps1 that bai. Hay dong AutoCAD 2025 neu dang mo.
    pause
    exit /b 1
)

echo [2/3] Dong goi MasterCADSuite.bundle.zip vao Setup...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path '%~dp0dist\MasterCADSuite.bundle\*' -DestinationPath '%~dp0Installer\MasterCADSetup\Assets\MasterCADSuite.bundle.zip' -Force"
if errorlevel 1 (
    echo [LOI] Nen bundle that bai.
    pause
    exit /b 1
)

echo [3/3] Publish MasterCADSuite_Setup.exe...
dotnet publish "%~dp0Installer\MasterCADSetup\MasterCADSetup.csproj" -c Release -r win-x64 --no-self-contained -o "%~dp0dist\SetupExe" -nologo -v:minimal
if errorlevel 1 (
    echo [LOI] Publish Setup.exe that bai.
    pause
    exit /b 1
)

copy /Y "%~dp0dist\SetupExe\MasterCADSuite_Setup.exe" "%~dp0dist\MasterCADSuite_Setup.exe" >nul
if exist "%~dp0WebPortal\public\downloads" (
    copy /Y "%~dp0dist\SetupExe\MasterCADSuite_Setup.exe" "%~dp0WebPortal\public\downloads\MasterCADSuite_Setup.exe" >nul
)

echo.
echo [OK] Da build xong file .exe tai:
echo      %~dp0dist\MasterCADSuite_Setup.exe
echo.
pause
endlocal
