@echo off
chcp 65001 > nul
echo Đang tạo biểu tượng Desktop Shortcut cho AutoCAD 2025...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0CreateDesktopShortcut.ps1"
echo.
echo ========================================================
echo ĐÃ TẠO THÀNH CÔNG SHORTCUT NGOÀI MÀN HÌNH CHÍNH (DESKTOP)!
echo Tên: 'AutoCAD 2025 - Master CAD Suite.lnk'
echo ========================================================
pause
