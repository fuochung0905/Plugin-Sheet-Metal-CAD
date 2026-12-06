param(
    [string]$PfxPath = "",
    [string]$PfxPassword = "",
    [switch]$SelfSigned
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$exeDist = Join-Path $root "dist\MasterCADSuite_Setup.exe"
$exeWeb = Join-Path $root "WebPortal\public\downloads\MasterCADSuite_Setup.exe"

if (-not (Test-Path $exeDist)) {
    throw "Khong tim thay $exeDist. Hay chay BuildSetupExe.bat truoc."
}

$signtool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName

if (-not $signtool) {
    throw "Khong tim thay signtool.exe trong Windows Kits."
}

if ($SelfSigned) {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
        Where-Object { $_.Subject -eq "CN=Master CAD Suite Dev" } |
        Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=Master CAD Suite Dev" -CertStoreLocation "Cert:\CurrentUser\My"
        Write-Host "[CERT] Da tao chung chi thu nghiem: CN=Master CAD Suite Dev ($($cert.Thumbprint))" -ForegroundColor Yellow
    }

    & $signtool sign /sha1 $cert.Thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $exeDist
    if ($LASTEXITCODE -ne 0) { throw "Ky so that bai." }
}
else {
    if ([string]::IsNullOrWhiteSpace($PfxPath) -or -not (Test-Path $PfxPath)) {
        throw "Vui long truyen -PfxPath <duong_dan_file.pfx> (hoac dung -SelfSigned de ky thu nghiem noi bo)."
    }

    if ([string]::IsNullOrWhiteSpace($PfxPassword)) {
        & $signtool sign /f $PfxPath /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $exeDist
    } else {
        & $signtool sign /f $PfxPath /p $PfxPassword /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $exeDist
    }
    if ($LASTEXITCODE -ne 0) { throw "Ky so that bai." }
}

if (Test-Path (Split-Path $exeWeb -Parent)) {
    Copy-Item $exeDist $exeWeb -Force
}

Write-Host "[OK] Da ky so thanh cong: $exeDist" -ForegroundColor Green
& $signtool verify /pa $exeDist
