@echo off
REM ============================================================
REM  Build cau hinh AutoCAD 2026 (.NET 10) bang dotnet CLI roi mo AutoCAD 2026.
REM  VS 2022 khong target duoc net10.0 -> dung file nay thay nut Build cua VS.
REM  Tham so:  Build2026.bat            -> Debug, build + mo AutoCAD
REM            Build2026.bat release    -> Release
REM            Build2026.bat nolaunch   -> chi build, khong mo AutoCAD
REM ============================================================
setlocal
cd /d "%~dp0"

set CONFIG=Acad2026_Debug
set LAUNCH=1
for %%A in (%*) do (
    if /i "%%A"=="release"  set CONFIG=Acad2026_Release
    if /i "%%A"=="nolaunch" set LAUNCH=0
)

set ACAD=C:\Program Files\Autodesk\AutoCAD 2026\acad.exe

echo [1/2] dotnet build MasterCAD (%CONFIG%)...
dotnet build "MasterCAD\MasterCAD.csproj" -c %CONFIG% -p:Platform=x64 -nologo -v:minimal
if errorlevel 1 (
    echo.
    echo [LOI] Build that bai. Xem loi dau tien o tren.
    pause
    exit /b 1
)

if "%LAUNCH%"=="0" goto :done

if not exist "%ACAD%" (
    echo [LOI] Khong tim thay "%ACAD%"
    pause
    exit /b 1
)

echo [2/2] Mo AutoCAD 2026 va nap plugin...
start "" "%ACAD%" /nologo /b "%~dp0LoadAllPlugins_2026.scr"

:done
echo [OK] Xong.
endlocal
