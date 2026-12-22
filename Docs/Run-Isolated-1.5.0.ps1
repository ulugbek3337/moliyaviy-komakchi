$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$projectRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $projectRoot 'bin\Debug\net10.0-windows\MyFinance.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "MyFinance.exe topilmadi. Avval Docs\Build-1.5.0.ps1 skriptini bajaring: $exe"
}

$dataRoot = Join-Path $env:LOCALAPPDATA 'MoliyaviyKomakchi-1.5.0-TestData'
$backupRoot = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'MoliyaviyKomakchi-1.5.0-TestBackup'
New-Item -ItemType Directory -Path $dataRoot -Force | Out-Null
New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null

# These variables are inherited by this app process only. They do not change
# Windows registry startup or the user's existing MyFinanceReminder task.
$env:MYFINANCE_DATA_ROOT = $dataRoot
$env:MYFINANCE_BACKUP_ROOT = $backupRoot
try {
    Write-Host 'Izolyatsiyalangan sinov muhiti:' -ForegroundColor Cyan
    Write-Host "Ma'lumotlar: $dataRoot"
    Write-Host "Zaxiralar:   $backupRoot"
    Write-Host 'Asosiy MyFinance ma’lumotlari, startup registry va MyFinanceReminder vazifasi o‘zgartirilmaydi.' -ForegroundColor Green
    Start-Process -FilePath $exe -WorkingDirectory $projectRoot
}
finally {
    Remove-Item Env:MYFINANCE_DATA_ROOT -ErrorAction SilentlyContinue
    Remove-Item Env:MYFINANCE_BACKUP_ROOT -ErrorAction SilentlyContinue
}
