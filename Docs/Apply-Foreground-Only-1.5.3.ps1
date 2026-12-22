$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $projectRoot "bin\Debug\net10.0-windows\MyFinance.exe"
if (-not (Test-Path $exe)) {
    throw "MyFinance.exe topilmadi. Avval Docs\Build-1.5.3.ps1 ni bajaring."
}

$running = Get-Process -Name "MyFinance" -ErrorAction SilentlyContinue
if ($running) {
    throw "Moliyaviy Ko'makchi hozir ishlayapti. Avval oynani yoping, keyin ushbu skriptni qayta bajaring."
}

Write-Host "Eski avtomatik ishga tushish yozuvlarini olib tashlash..." -ForegroundColor Cyan
$runPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
foreach ($name in @("MyFinance", "Moliyaviy Ko‘makchi")) {
    Remove-ItemProperty -Path $runPath -Name $name -ErrorAction SilentlyContinue
}

Write-Host "Fon eslatma vazifasini olib tashlash..." -ForegroundColor Cyan
$task = Get-ScheduledTask -TaskName "MyFinanceReminder" -ErrorAction SilentlyContinue
if ($null -ne $task) {
    Unregister-ScheduledTask -TaskName "MyFinanceReminder" -Confirm:$false
}

# Reuse the existing 1.5.2 VBS launcher when available. It keeps the same
# MYFINANCE_DATA_ROOT / MYFINANCE_BACKUP_ROOT paths, so the current test data is preserved.
$launcher = Get-ChildItem $projectRoot -Filter "Start-Moliyaviy-Komakchi-*.vbs" -File -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

$desktop = [Environment]::GetFolderPath("Desktop")
$shortcutPath = Join-Path $desktop "Moliyaviy Ko‘makchi.lnk"
$ws = New-Object -ComObject WScript.Shell
$link = $ws.CreateShortcut($shortcutPath)
if ($launcher) {
    $link.TargetPath = Join-Path $env:WINDIR "System32\wscript.exe"
    $link.Arguments = "`"$($launcher.FullName)`""
    $link.Description = "Moliyaviy Ko‘makchi 1.5.3 — mavjud ma'lumotlar profili"
} else {
    $link.TargetPath = $exe
    $link.Arguments = ""
    $link.Description = "Moliyaviy Ko‘makchi 1.5.3 — faqat ochilganda ishlaydi"
}
$link.WorkingDirectory = $projectRoot
$link.IconLocation = "$exe,0"
$link.Save()

Write-Host "Tayyor: ilova Windows bilan avtomatik ochilmaydi va X tugmasi bilan to'liq yopiladi." -ForegroundColor Green
Write-Host "MyFinanceReminder Task Scheduler vazifasi olib tashlandi."
Write-Host "Desktop yorlig'i: $shortcutPath"
if ($launcher) {
    Write-Host "Mavjud ma'lumotlar profili saqlandi: $($launcher.FullName)"
} else {
    Write-Host "VBS launcher topilmadi; standart MyFinance profilidan foydalaniladi."
}
Write-Host "Ma'lumotlar bazasi, PIN, shifrlash kaliti va zaxiralar o'zgartirilmadi."
