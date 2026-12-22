$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
dotnet build .\MyFinance.csproj -c Debug
if ($LASTEXITCODE -ne 0) { throw "Build muvaffaqiyatsiz tugadi." }
$exe = Join-Path (Get-Location) "bin\Debug\net10.0-windows\MyFinance.exe"
if (-not (Test-Path $exe)) { throw "Build tugadi, lekin EXE topilmadi: $exe" }
Write-Host "Build muvaffaqiyatli. EXE: $exe" -ForegroundColor Green
