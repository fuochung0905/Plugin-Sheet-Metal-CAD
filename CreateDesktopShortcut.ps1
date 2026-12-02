param(
    [string]$AcadVersion = "2026",
    [string]$Configuration = ""
)

# Mã registry: 2025 = R25.0, 2026 = R25.1, 2027 = R26.0
$seriesMap = @{ "2024" = "R24.3"; "2025" = "R25.0"; "2026" = "R25.1"; "2027" = "R26.0" }
$series = $seriesMap[$AcadVersion]
if (-not $Configuration) { $Configuration = "Acad$($AcadVersion)_Debug" }

$ws = New-Object -ComObject WScript.Shell
$desktop = [Environment]::GetFolderPath('Desktop')
$shortcutPath = Join-Path $desktop "AutoCAD $AcadVersion - Master CAD Suite.lnk"
$acadPath = "C:\Program Files\Autodesk\AutoCAD $AcadVersion\acad.exe"
$solutionDir = $PSScriptRoot
$scriptPath = Join-Path $solutionDir "LoadAllPlugins_$AcadVersion.scr"

if (-not (Test-Path $acadPath)) {
    Write-Host "[SKIP] Khong tim thay $acadPath" -ForegroundColor Yellow
    exit 0
}

$sc = $ws.CreateShortcut($shortcutPath)
$sc.TargetPath = $acadPath
$sc.Arguments = "/b `"$scriptPath`""
$sc.WorkingDirectory = $solutionDir
$sc.IconLocation = "$acadPath, 0"
$sc.Description = "Khởi chạy AutoCAD $AcadVersion với bộ Plugin & Ribbon Bar"
$sc.Save()

Write-Host "Desktop shortcut created successfully at: $shortcutPath"

# Tự động thêm thư mục plugin vào TRUSTEDPATHS của AutoCAD tương ứng
# để không hiện hộp thoại "Security - Unsigned Executable File -> Always Load".
$trustedEntries = @(
    (Join-Path $solutionDir "...")
    (Join-Path $solutionDir "MasterCAD\bin\x64\$Configuration")
)

$acadBase = "HKCU:\Software\Autodesk\AutoCAD\$series"
if (Test-Path $acadBase) {
    Get-ChildItem $acadBase -ErrorAction SilentlyContinue | ForEach-Object {
        $profilesRoot = Join-Path $_.PSPath "Profiles"
        if (Test-Path $profilesRoot) {
            Get-ChildItem $profilesRoot -ErrorAction SilentlyContinue | ForEach-Object {
                $varsPath = Join-Path $_.PSPath "Variables"
                if (Test-Path $varsPath) {
                    $props = Get-ItemProperty -Path $varsPath -ErrorAction SilentlyContinue
                    $current = if ($props -and $props.TRUSTEDPATHS) { [string]$props.TRUSTEDPATHS } else { "" }
                    $parts = [System.Collections.Generic.List[string]]::new()
                    foreach ($p in ($current -split ';')) {
                        $trimmed = $p.Trim()
                        if ($trimmed -and -not $parts.Contains($trimmed)) {
                            $parts.Add($trimmed)
                        }
                    }

                    $changed = $false
                    foreach ($entry in $trustedEntries) {
                        if (-not ($parts | Where-Object { $_.Equals($entry, [System.StringComparison]::OrdinalIgnoreCase) })) {
                            $parts.Add($entry)
                            $changed = $true
                        }
                    }

                    if ($changed) {
                        Set-ItemProperty -Path $varsPath -Name "TRUSTEDPATHS" -Value ($parts -join ';')
                        Write-Host "Updated TRUSTEDPATHS in $($_.PSChildName)"
                    }
                }
            }
        }
    }
}
