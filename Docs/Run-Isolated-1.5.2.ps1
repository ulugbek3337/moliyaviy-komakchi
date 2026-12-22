$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $projectRoot "bin\Debug\net10.0-windows\MyFinance.exe"
if (-not (Test-Path $exe)) { throw "Avval Build-1.5.2.ps1 ni ishga tushiring." }

$dataRoot = Join-Path $env:LOCALAPPDATA "MoliyaviyKomakchi-1.5.2-TestData"
$backupRoot = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "MoliyaviyKomakchi-1.5.2-TestBackup"
New-Item -ItemType Directory -Path $dataRoot,$backupRoot -Force | Out-Null

$oldData = $env:MYFINANCE_DATA_ROOT
$oldBackup = $env:MYFINANCE_BACKUP_ROOT
try {
    $env:MYFINANCE_DATA_ROOT = $dataRoot
    $env:MYFINANCE_BACKUP_ROOT = $backupRoot
    Start-Process -FilePath $exe -WorkingDirectory $projectRoot
}
finally {
    if ($null -eq $oldData) { Remove-Item Env:MYFINANCE_DATA_ROOT -ErrorAction SilentlyContinue } else { $env:MYFINANCE_DATA_ROOT = $oldData }
    if ($null -eq $oldBackup) { Remove-Item Env:MYFINANCE_BACKUP_ROOT -ErrorAction SilentlyContinue } else { $env:MYFINANCE_BACKUP_ROOT = $oldBackup }
}
Write-Host "Izolyatsiyalangan 1.5.2 sinov profili ishga tushirildi." -ForegroundColor Green
Write-Host "Ma'lumotlar: $dataRoot"
Write-Host "Zaxiralar:   $backupRoot"
