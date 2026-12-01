param(
    [switch]$InstallLocal
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$masterProj = Join-Path $root "MasterCAD\MasterCAD.csproj"
$bundleDir = Join-Path $root "dist\MasterCADSuite.bundle"
$contentsDir = Join-Path $bundleDir "Contents"

if (Test-Path $bundleDir) {
    Remove-Item $bundleDir -Recurse -Force
}
New-Item -ItemType Directory -Path $contentsDir -Force | Out-Null
Copy-Item (Join-Path $root "PackageContents.xml") (Join-Path $bundleDir "PackageContents.xml") -Force

$targets = @(
    @{ Config = "Acad2024_Release"; Ver = "2024"; AcadDir = "C:\Program Files\Autodesk\AutoCAD 2024" },
    @{ Config = "Acad2025_Release"; Ver = "2025"; AcadDir = "C:\Program Files\Autodesk\AutoCAD 2025" },
    @{ Config = "Acad2026_Release"; Ver = "2026"; AcadDir = "C:\Program Files\Autodesk\AutoCAD 2026" }
)

$builtCount = 0
foreach ($t in $targets) {
    if (-not (Test-Path $t.AcadDir)) {
        Write-Host "[SKIP] AutoCAD $($t.Ver) SDK khong ton tai tai $($t.AcadDir)" -ForegroundColor Yellow
        continue
    }

    Write-Host "[BUILD] $($t.Config)..." -ForegroundColor Cyan
    dotnet build $masterProj -c $t.Config -p:Platform=x64
    if ($LASTEXITCODE -ne 0) {
        throw "Build that bai cho $($t.Config)"
    }

    $outSrc = Join-Path $root "MasterCAD\bin\x64\$($t.Config)"
    $outDst = Join-Path $contentsDir $t.Ver
    New-Item -ItemType Directory -Path $outDst -Force | Out-Null
    Copy-Item "$outSrc\*" $outDst -Recurse -Force -Exclude "*.pdb","*.scr"
    $builtCount++
    Write-Host "[OK] Da dong goi Contents/$($t.Ver)" -ForegroundColor Green
}

if ($builtCount -eq 0) {
    throw "Khong build duoc phien ban AutoCAD nao!"
}

Write-Host "`n[DONE] Goi .bundle da san sang tai: $bundleDir" -ForegroundColor Green

if ($InstallLocal) {
    $appPlugins = Join-Path $env:ProgramData "Autodesk\ApplicationPlugins\MasterCADSuite.bundle"
    if (Test-Path $appPlugins) { Remove-Item $appPlugins -Recurse -Force }
    Copy-Item $bundleDir $appPlugins -Recurse -Force
    Write-Host "[INSTALLED] Da cai vao $appPlugins" -ForegroundColor Green
}
