param(
    [string]$Username = "",
    [int]$Days = 0,
    [switch]$Lifetime
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Username)) {
    $Username = Read-Host "Nhap ten tai khoan cap cho ban be (vd: minh)"
}

$norm = ($Username.Trim().ToUpperInvariant() -replace '[^A-Z0-9]', '')
if ([string]::IsNullOrWhiteSpace($norm)) {
    throw "Ten tai khoan khong hop le."
}

if ($Lifetime) {
    $expiryToken = "LIFETIME"
    $hsdText = "Vinh vien"
}
elseif ($Days -gt 0) {
    $dt = (Get-Date).ToUniversalTime().AddDays($Days)
    $expiryToken = $dt.ToString("yyyyMMdd")
    $hsdText = $dt.ToString("dd/MM/yyyy")
}
else {
    $inputDays = Read-Host "So ngay su dung (nhap so ngay, hoac Enter = Vinh vien)"
    if ([string]::IsNullOrWhiteSpace($inputDays)) {
        $expiryToken = "LIFETIME"
        $hsdText = "Vinh vien"
    }
    else {
        $d = [int]$inputDays
        $dt = (Get-Date).ToUniversalTime().AddDays($d)
        $expiryToken = $dt.ToString("yyyyMMdd")
        $hsdText = $dt.ToString("dd/MM/yyyy")
    }
}

$secret = [System.Text.Encoding]::UTF8.GetBytes("MCAD-2025-SHEETMETAL-MECH-SECRET-9F4A2C7E")
$payload = [System.Text.Encoding]::UTF8.GetBytes("$norm|$expiryToken")
$hmac = [System.Security.Cryptography.HMACSHA256]::new($secret)
$hash = $hmac.ComputeHash($payload)
$sig = ([BitConverter]::ToString($hash, 0, 4)).Replace("-", "").ToUpperInvariant()
$key = "MCAD-$norm-$expiryToken-$sig"

Write-Host ""
Write-Host "==================================================" -ForegroundColor Cyan
Write-Host "  THONG TIN TAI KHOAN CAP CHO NGUOI DUNG" -ForegroundColor Green
Write-Host "  Tai khoan   : $norm"
Write-Host "  Ma kich hoat: $key" -ForegroundColor Yellow
Write-Host "  Han su dung : $hsdText"
Write-Host "==================================================" -ForegroundColor Cyan
Write-Host ""
