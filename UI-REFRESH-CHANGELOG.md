# Moliyaviy Ko‘makchi 1.4.2

## Fixed
- Fixed recurring console-window flashes caused by Task Scheduler and Windows Run reusing `dotnet.exe` when the app was started as `dotnet MyFinance.dll`.
- Startup and reminder registrations now resolve and use the generated `MyFinance.exe` WinExe apphost.
- If the apphost cannot be found or task registration fails, a stale `MyFinanceReminder` task is disabled to prevent repeated console flashes. In-app reminder checks continue while the app is open.

## Preserved
- Existing WPF UI, finance logic, SQLite schema, encrypted data, PIN, backup, savings goals, budgets and expense charts are unchanged.

## Verification note
- Source-level changes reviewed and packaged. Run `dotnet build .\MyFinance.csproj -c Debug` on Windows and verify Task Scheduler/Run command paths as described in `Docs/TERMINAL-FLASH-FIX.md`.


# Moliyaviy Ko‘makchi 1.5.0 — Planning Preview (2026-12-17)

- Added recurring income/expense plans with confirmation-before-posting, end dates, pause/resume and linked reminders.
- Added 30/90/180/365-day cash-flow forecast using recurring plans and bank-loan schedules. Forecast read path does not accrue loan interest into the database.
- Added budget daily allowance, projected month-end spending and pace status.
- Added bank CSV preview/import, common Uzbek/English/Russian header aliases, validation, duplicate fingerprints, conservative unique ledger matching and audit entries.
- Added complete income/expense CSV export (UTF-8 BOM for spreadsheet compatibility).
- Added prioritized category matching rules for future CSV imports.
- Added account-ledger bank reconciliation status.
- Added only additive schema objects and a guarded `IsReconciled` column migration; backup restore re-applies migrations. Existing PIN, DPAPI, AES-GCM database and backup security code was not intentionally modified.
- Full Windows WPF build and runtime acceptance are still required; see `Docs/1.5.0-TEST.md`.
