$ws = New-Object -ComObject WScript.Shell
$desktop = [Environment]::GetFolderPath('Desktop')
$shortcutPath = Join-Path $desktop "AutoCAD 2025 - Master CAD Suite.lnk"
$acadPath = "C:\Program Files\Autodesk\AutoCAD 2026\acad.exe"
$solutionDir = $PSScriptRoot
$scriptPath = Join-Path $solutionDir "LoadAllPlugins_2026.scr"

$sc = $ws.CreateShortcut($shortcutPath)
$sc.TargetPath = $acadPath
$sc.Arguments = "/b `"$scriptPath`""
$sc.WorkingDirectory = $solutionDir
$sc.IconLocation = "$acadPath, 0"
$sc.Description = "Khởi chạy AutoCAD 2025 với bộ 3 Plugin & Ribbon Bar"
$sc.Save()

Write-Host "Desktop shortcut created successfully at: $shortcutPath"
