$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
Set-Location $projectRoot

$running = Get-Process -Name "MyFinance" -ErrorAction SilentlyContinue
if ($running) {
    throw "Moliyaviy Ko'makchi hozir ishlayapti. Avval oynani yoping, keyin buildni qayta bajaring."
}

Write-Host "Moliyaviy Ko'makchi 1.5.3 build boshlanmoqda..." -ForegroundColor Cyan
dotnet restore .\MyFinance.csproj
if ($LASTEXITCODE -ne 0) { throw "NuGet restore muvaffaqiyatsiz tugadi." }

dotnet build .\MyFinance.csproj -c Debug
if ($LASTEXITCODE -ne 0) { throw "Build muvaffaqiyatsiz tugadi." }

$exe = Join-Path $projectRoot "bin\Debug\net10.0-windows\MyFinance.exe"
if (-not (Test-Path $exe)) { throw "Build tugadi, lekin EXE topilmadi: $exe" }
Write-Host "Build muvaffaqiyatli. EXE: $exe" -ForegroundColor Green
