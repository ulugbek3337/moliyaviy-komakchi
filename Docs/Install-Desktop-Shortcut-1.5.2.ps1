$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $projectRoot "bin\Debug\net10.0-windows\MyFinance.exe"
if (-not (Test-Path $exe)) { throw "MyFinance.exe topilmadi. Avval Build-1.5.2.ps1 ni bajaring." }

$launcher = Join-Path $projectRoot "Start-Moliyaviy-Komakchi-1.5.2-Test.vbs"
$vbs = @'
Set sh = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
projectRoot = "PROJECT_ROOT"
exe = projectRoot & "\bin\Debug\net10.0-windows\MyFinance.exe"
dataRoot = sh.ExpandEnvironmentStrings("%LOCALAPPDATA%") & "\MoliyaviyKomakchi-1.5.2-TestData"
backupRoot = sh.SpecialFolders("MyDocuments") & "\MoliyaviyKomakchi-1.5.2-TestBackup"
If Not fso.FileExists(exe) Then
  MsgBox "MyFinance.exe topilmadi.", 16, "Moliyaviy Ko'makchi"
  WScript.Quit 1
End If
If Not fso.FolderExists(dataRoot) Then fso.CreateFolder dataRoot
If Not fso.FolderExists(backupRoot) Then fso.CreateFolder backupRoot
Set env = sh.Environment("PROCESS")
env("MYFINANCE_DATA_ROOT") = dataRoot
env("MYFINANCE_BACKUP_ROOT") = backupRoot
sh.CurrentDirectory = projectRoot
sh.Run Chr(34) & exe & Chr(34), 0, False
'@
$vbs = $vbs.Replace("PROJECT_ROOT", $projectRoot.Replace('"','""'))
Set-Content -Path $launcher -Value $vbs -Encoding Unicode

$desktop = [Environment]::GetFolderPath("Desktop")
$shortcutPath = Join-Path $desktop "Moliyaviy Ko'makchi 1.5.2 TEST.lnk"
$ws = New-Object -ComObject WScript.Shell
$link = $ws.CreateShortcut($shortcutPath)
$link.TargetPath = Join-Path $env:WINDIR "System32\wscript.exe"
$link.Arguments = "`"$launcher`""
$link.WorkingDirectory = $projectRoot
$link.IconLocation = "$exe,0"
$link.Description = "Moliyaviy Ko'makchi 1.5.2 — isolated test"
$link.Save()
Write-Host "Desktop yorlig'i yaratildi: $shortcutPath" -ForegroundColor Green
