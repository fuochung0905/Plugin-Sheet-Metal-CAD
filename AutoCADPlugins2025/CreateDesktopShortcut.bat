@echo off
chcp 65001 > nul
echo Đang tạo biểu tượng Desktop Shortcut cho AutoCAD 2025...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ws = New-Object -ComObject WScript.Shell; $sc = $ws.CreateShortcut(\"$([Environment]::GetFolderPath('Desktop'))\AutoCAD 2025 - Master CAD Suite.lnk\"); $sc.TargetPath = 'C:\Program Files\Autodesk\AutoCAD 2025\acad.exe'; $sc.Arguments = '/b \"D:\Admin\Projects\AutoCAD\AutoCADPlugins2025\LoadAllPlugins2025.scr\"'; $sc.WorkingDirectory = 'D:\Admin\Projects\AutoCAD\AutoCADPlugins2025'; $sc.IconLocation = 'C:\Program Files\Autodesk\AutoCAD 2025\acad.exe, 0'; $sc.Description = 'Khởi chạy AutoCAD 2025 với bộ 3 Plugin & Ribbon Bar'; $sc.Save()"
echo.
echo ========================================================
echo ĐÃ TẠO THÀNH CÔNG SHORTCUT NGOÀI MÀN HÌNH CHÍNH (DESKTOP)!
echo Tên: 'AutoCAD 2025 - Master CAD Suite.lnk'
echo ========================================================
pause
