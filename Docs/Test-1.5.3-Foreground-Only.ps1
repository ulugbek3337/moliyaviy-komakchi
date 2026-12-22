$ErrorActionPreference = "Stop"
$runPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$run = Get-ItemProperty -Path $runPath -ErrorAction SilentlyContinue

Write-Host "--- Startup registry entries ---"
foreach ($name in @("MyFinance", "Moliyaviy Ko‘makchi")) {
    $value = $run.PSObject.Properties[$name]
    if ($null -eq $value) { Write-Host "$name : ABSENT" -ForegroundColor Green }
    else { Write-Host "$name : $($value.Value)" -ForegroundColor Yellow }
}

Write-Host "`n--- Scheduled reminder task ---"
$task = Get-ScheduledTask -TaskName "MyFinanceReminder" -ErrorAction SilentlyContinue
if ($null -eq $task) { Write-Host "MyFinanceReminder : ABSENT" -ForegroundColor Green }
else { Write-Host "MyFinanceReminder : STILL PRESENT ($($task.State))" -ForegroundColor Yellow }

Write-Host "`n--- Running app processes ---"
Get-Process MyFinance -ErrorAction SilentlyContinue | Select-Object Id, ProcessName, Path
