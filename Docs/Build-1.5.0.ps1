$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $projectRoot 'MyFinance.csproj'

if (-not (Test-Path -LiteralPath $projectFile -PathType Leaf)) {
    throw "MyFinance.csproj topilmadi: $projectFile"
}

$sdks = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0) { throw '.NET SDK ro‘yxatini olish muvaffaqiyatsiz tugadi.' }
if (-not ($sdks -match '^10\.')) {
    throw '.NET 10 SDK topilmadi. .NET 10 SDK ni o‘rnating va qayta urinib ko‘ring.'
}

Push-Location $projectRoot
try {
    Write-Host '1/2: NuGet paketlarini tiklash...' -ForegroundColor Cyan
    & dotnet restore $projectFile
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore xato kodi: $LASTEXITCODE" }

    Write-Host '2/2: Debug build...' -ForegroundColor Cyan
    & dotnet build $projectFile -c Debug --no-restore
    if ($LASTEXITCODE -ne 0) { throw "dotnet build xato kodi: $LASTEXITCODE" }

    $exe = Join-Path $projectRoot 'bin\Debug\net10.0-windows\MyFinance.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw "Build muvaffaqiyatli tugadi, ammo WinExe apphost topilmadi: $exe"
    }

    Write-Host "Build muvaffaqiyatli. EXE: $exe" -ForegroundColor Green
    Write-Host 'Sinov uchun Docs\Run-Isolated-1.5.0.ps1 skriptini ishga tushiring.' -ForegroundColor Yellow
}
finally {
    Pop-Location
}
