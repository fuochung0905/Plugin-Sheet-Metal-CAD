@echo off
setlocal
title Cai dat Master CAD Suite (AutoCAD 2025)
echo ============================================================
echo   CAI DAT MASTER CAD SUITE & TAO SHORTCUT DESKTOP
echo ============================================================
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$ErrorActionPreference='Stop';" ^
  "$here = '%~dp0'.TrimEnd('\');" ^
  "$src = Join-Path $here 'MasterCADSuite.bundle';" ^
  "if (-not (Test-Path $src)) { throw 'Khong tim thay thu muc MasterCADSuite.bundle'; }" ^
  "$destRoot = Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins';" ^
  "$dest = Join-Path $destRoot 'MasterCADSuite.bundle';" ^
  "New-Item -ItemType Directory -Path $destRoot -Force | Out-Null;" ^
  "if (Test-Path $dest) { Remove-Item $dest -Recurse -Force; }" ^
  "Copy-Item $src $dest -Recurse -Force;" ^
  "Write-Host '[1/3] Da cai plugin vao:' $dest -ForegroundColor Green;" ^
  "$trusted = Join-Path $dest 'Contents\2025';" ^
  "$acadBase = 'HKCU:\Software\Autodesk\AutoCAD\R25.0';" ^
  "if (Test-Path $acadBase) {" ^
  "  Get-ChildItem $acadBase -ErrorAction SilentlyContinue | ForEach-Object {" ^
  "    $pr = Join-Path $_.PSPath 'Profiles';" ^
  "    if (Test-Path $pr) { Get-ChildItem $pr -ErrorAction SilentlyContinue | ForEach-Object {" ^
  "      $vp = Join-Path $_.PSPath 'Variables';" ^
  "      if (Test-Path $vp) {" ^
  "        $cur = [string](Get-ItemProperty -Path $vp -ErrorAction SilentlyContinue).TRUSTEDPATHS;" ^
  "        $parts = @($cur -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ });" ^
  "        if ($parts -notcontains $trusted) {" ^
  "          $newVal = (($parts + $trusted) -join ';') + ';';" ^
  "          Set-ItemProperty -Path $vp -Name 'TRUSTEDPATHS' -Value $newVal;" ^
  "        }" ^
  "      }" ^
  "    }}" ^
  "  };" ^
  "  Write-Host '[2/3] Da them TRUSTEDPATHS cho AutoCAD 2025' -ForegroundColor Green;" ^
  "}" ^
  "$acadExe = 'C:\Program Files\Autodesk\AutoCAD 2025\acad.exe';" ^
  "if (Test-Path $acadExe) {" ^
  "  $ws = New-Object -ComObject WScript.Shell;" ^
  "  $lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AutoCAD 2025 - Master CAD Suite.lnk';" ^
  "  $sc = $ws.CreateShortcut($lnk);" ^
  "  $sc.TargetPath = $acadExe;" ^
  "  $sc.Arguments = '/nologo';" ^
  "  $sc.IconLocation = \"$acadExe, 0\";" ^
  "  $sc.Description = 'AutoCAD 2025 - Master CAD Suite';" ^
  "  $sc.Save();" ^
  "  Write-Host '[3/3] Da tao Shortcut ngoai Desktop:' $lnk -ForegroundColor Green;" ^
  "} else {" ^
  "  Write-Host '[!] Khong tim thay AutoCAD 2025 tai' $acadExe -ForegroundColor Yellow;" ^
  "}"

if errorlevel 1 (
    echo.
    echo [LOI] Cai dat that bai.
    pause
    exit /b 1
)

echo.
echo [HOAN TAT] Hay mo shortcut "AutoCAD 2025 - Master CAD Suite" ngoai Desktop!
pause
