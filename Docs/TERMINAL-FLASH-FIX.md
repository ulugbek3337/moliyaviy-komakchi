# 1.4.2 — Terminal flash fix

## Sababi

When the app was launched from PowerShell with `dotnet MyFinance.dll`, `Environment.ProcessPath` was `dotnet.exe`. The previous startup and Task Scheduler registration reused that path. The reminder task is configured to run every minute (`/SC MINUTE /MO 1`) and launched `dotnet.exe` interactively, which could briefly display a console window each time.

## Tuzatish

- Resolve the generated `MyFinance.exe` WinExe apphost beside `MyFinance.dll` when the current process is `dotnet.exe`.
- Register both Windows Run and `MyFinanceReminder` with the GUI-subsystem apphost, not `dotnet.exe`.
- If the apphost is missing or Task Scheduler registration fails, disable the stale reminder task. Reminders continue through the in-app timer while the main window is open.

## Windows verification

1. Build the project in Debug.
2. Launch the app once. On load, it updates the Run entry and scheduled task.
3. Verify the task action:

```powershell
(Get-ScheduledTask -TaskName "MyFinanceReminder").Actions | Format-List Execute, Arguments
```

`Execute` should point to `MyFinance.exe`; it should not point to `dotnet.exe`.

4. Verify the startup entry:

```powershell
Get-ItemPropertyValue -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "Moliyaviy Ko‘makchi"
```

It should also point to `MyFinance.exe`.
