# Moliyaviy Ko‘makchi — product specification

## Mahsulot yo'nalishi
Windows 10/11 uchun mahalliy, bir foydalanuvchili shaxsiy moliya boshqaruvi. Interfeys o'zbek (lotin), valyuta UZS. UI: zamonaviy dashboard va Dark Slate ranglar.

## Dizayn tokenlari
- Deep Navy: `#0B1F3A`
- Midnight Blue: `#102C46`
- Background: `#071525`
- Sidebar: `#0B1F33`
- Surface: `#10283F`
- Elevated surface: `#163149`
- Emerald: `#00C987`
- Bright Green: `#00D68F`
- Gold accent: `#F5C451`
- Primary text: `#F4F8FC`
- Secondary text: `#A7B6C8`
- Danger: `#F16D78`

## Modullar
1. Dashboard: sof mablag‘, joriy oy daromadi, joriy oy xarajati, tejash darajasi, so‘nggi kirim/xarajat operatsiyalari, jamg‘arma maqsadlari va budjet progressi.
2. Xarajatlar: qo'shish, tahrirlash, tasdiqlab o'chirish, sana/kategoriya/hisob/to'lov turi/izoh, global qidiruv.
3. Hisoblar: foydalanuvchi istagancha hisob/karta qo'shishi, turini tanlashi (Naqd pul, Bank kartasi, Bank o'tkazmasi, Elektron hamyon), boshlang'ich balans, pul qo'shish, nomlash, yashirish/faollashtirish va ledger tarixi.
4. Kategoriyalar: yaratish, nom/rang/ikonka tahriri, arxivlash/yashirish. Tarixiy xarajatlar saqlanadi.
5. Budjetlar: umumiy va kategoriya bo'yicha oyiga limit, o'zgaruvchan ogohlantirish chegarasi; limitdan oshgan xarajatga ruxsat beriladi va ogohlantiriladi.
6. Olingan/berilgan qarzlar: qarshi tomon, sana, hisob, qarz tranche'lari, tranche shartlarini meros olish yoki yangi shart belgilash, yillik/bir martalik foiz yoki foizsiz usul, foiz hisoblash, qarz tanlash orqali qisman/to'liq qaytarish. To'lov avval foizga, keyin asosiy qarzga yo'naltiriladi.
7. Bank kreditlari/mikroqarzlar: principal, APR, muddat, annuitet yoki differensial jadval, oylik to'lov, muddatidan oldin to'liq/qisman to'lash, muddatni qisqartirish yoki oylik to'lovni kamaytirish.
8. Eslatmalar: takroriy xarajatlar faqat eslatma, avtomatik xarajat yozilmaydi; 3 kun oldin va kuni xabar; alohida vaqt; kredit/qarz eslatmasi bog'langan entity bilan yangilanadi.
9. Hisobotlar: kun/hafta/oy/yil filtrlari, xarajatlar jadvali, Excel ish kitobi va chop etish orqali PDF. Diagrammalar faqat xarajatlar bo'limida ko'rsatiladi; hisob balansi, shaxsiy qarz va kredit qoldig'i uchun diagramma chizilmaydi.
10. Audit: xarajat, hisob, kategoriya, budjet, qarz va kreditdagi muhim o'zgarishlar tarixi.
11. Xavfsizlik: 4 raqamli PIN, PBKDF2, 5 xato urinishdan so'ng vaqtinchalik blok; SQLite va zaxiralarga AES-256-GCM; DPAPI; recovery package + recovery code.
12. Zaxira: Documents\MyFinance Backup ichida kunlik va ilovadan to'liq chiqishdan oldingi backup, 30 nusxani saqlash, tanlangan zaxiradan tiklash va tiklashdan oldingi zaxira.
13. Windows integratsiyasi: Windows startup, X tugmasi orqali System Tray'ga yashirish, tray menyusidan to'liq chiqish, Task Scheduler orqali bir daqiqada reminder check.

## Buxgalteriya qoidalari
- Oddiy xarajat: tanlangan hisob balansini kamaytiradi va xarajat hisobotiga kiradi.
- Hisobni to'ldirish: tanlangan hisob balansini oshiradi, daromad statistikasi emas.
- Olingan qarz/kredit: tanlangan hisob balansini oshiradi, daromad statistikasi emas.
- Berilgan qarz: tanlangan hisob balansini kamaytiradi, oddiy xarajat emas.
- Olingan qarzni qaytarish: tanlangan hisobdan pul ketadi; foiz qismi xarajat, principal qarz majburiyatini kamaytiradi.
- Berilgan qarz qaytishi: tanlangan hisobga pul keladi; berilgan qarz qoldig'i kamayadi, daromad deb tasniflanmaydi.
- Bank krediti to'lovi: tanlangan hisobdan pul ketadi; foiz qismi xarajat, principal qismi kredit qoldig'ini kamaytiradi.
- Sof mablag': faol hisoblar balanslari minus olingan shaxsiy qarzlar va bank kreditlari. Berilgan qarzlar (receivable) alohida ko'rsatiladi va sof mablag'ga qo'shilmaydi.
- Hisoblar orasida transfer moduli yo'q.

## Ma'lumot ko'chirish
Eski 0.2.x plain SQLite fayli aniqlansa, yangi encrypted store'ga ko'chiriladi. Eski xarajatlar tarixiy ko'rinishda saqlanadi va eski xarajatlarni bugungi hisob balansidan qayta ayirmaslik uchun `AffectsBalance=0` qilinadi. Foydalanuvchi migratsiyadan so'ng bugungi haqiqiy boshlang'ich qoldiqlarni kiritishi kerak.

## Qabul qilish cheklovlari va eslatmalar
- Windows build/runtime sinovi Windows kompyuterida bajarilishi kerak; paketni tuzgan muhitda .NET SDK bo'lmagan.
- Kredit jadvali taxminiy (bank shartnomasi birlamchi).
- Windows Reminder task foydalanuvchi sessiyasi interaktiv va logged-in bo'lganda ishlaydi; PC o'chirilgan paytda real-time popup mumkin emas.
- SQLite operatsiyalarida temp DB fayli qisqa muddat ochiq ko'rinishda `%TEMP%` da bo'lishi mumkin, so'ng o'chiriladi; secure erase kafolatlanmaydi.


## Build stabilization release 1.0.2

- Disable implicit using generation to avoid WPF/WinForms ambiguous references.
- Add explicit shared System global usings.
- Keep System.Windows.Forms references behind the local `Forms` alias.
- Fully qualify WPF alignment and orientation enumerations in PIN windows and dashboard code.
- Keep default compile items disabled and explicitly list reviewed source files to avoid duplicate model inclusion from stale source files.


## UI refresh 1.1.0

- Keep the existing Dark Slate palette and all finance workflows; this release changes presentation only.
- Reduce the main window footprint and tighten spacing, card padding, navigation and table rows.
- Stretch tab content to use the full available workspace instead of leaving unused horizontal space.
- Use consistent dark styling for text inputs, combo boxes, tables and navigation tabs.
- Add short fade/slide transitions when a section opens, a subtle first-load entrance and animated button hover feedback.
- Keep dashboard budget progress animations; no database schema, finance calculations or backup formats are changed.
- Accessibility/performance intent: transitions are short (about 0.12–0.26 seconds) and do not block user input.


## Expense analytics 1.3.0

- Add a category donut chart for actual expense records in the selected date range.
- Add a six-month monthly expense bar chart.
- Add a daily expense line chart; when the selected range exceeds 31 days, show the latest 31 days and label that window explicitly.
- Supported range filters: week, current month, three months, six months, year-to-date, all recorded history, and custom dates.
- Refresh the analytics after expense create, edit, and delete operations through the existing expense refresh flow.
- All chart values are calculated from `DatabaseService.GetExpenses`; no schema migration or new database table is required. Account top-ups, loan principal, and personal-debt transfers are not expenses. Interest records already stored as expenses remain part of expense analytics.
- Charts appear only in the Expenses section. The Reports section remains a filtered expense table with CSV/Excel/PDF export and audit history.


## Moliyaviy Ko‘makchi brand integration 1.4.0

- Product name and tagline: Moliyaviy Ko‘makchi — “Pul boshqaruvida aqlli yordamchi.”
- Apply deep navy / midnight blue foundations with emerald actions and positive financial values.
- Dashboard summary cards: net worth, current-month income, current-month expenses, and savings rate.
- Add income register backed by an `Incomes` table and positive account-ledger entries (`Type='Income'`). Income is not an account top-up and is included in account balances and monthly income totals.
- Add savings goals and contribution tracking. Contributions update goal progress only and explicitly do not change account balances.
- Dashboard shows recent income and expense entries, active savings goals, and current-month budget progress.
- Expense charts remain exclusively expense-based; no income/cash-flow charts are added.
- Create additive SQLite tables only (`Incomes`, `SavingsGoals`, `SavingsContributions`) using `CREATE TABLE IF NOT EXISTS`; keep existing encrypted DB, DPAPI entropy, PIN data, and backup format/paths unchanged.
- Brand SVGs, multi-resolution app icon, CSS/JSON tokens and developer handoff notes are in `Assets/Brand` and `DESIGN-SYSTEM.md`.
- Runtime theme in this version is dark navy/emerald. Light-mode tokens are documented, but a runtime theme switch is deferred.

14. Brand identity: Moliyaviy Ko‘makchi logotiplari, Windows app icon, light/dark logo exports, SVG/PNG assets, design tokens JSON/CSS va developer guideline. 1.5.0 versiyasida runtime UI dark navy/emerald edi; bu cheklov 1.5.1 da light/dark runtime switch bilan bartaraf etildi.


## Planning Preview 1.5.0 — product additions

1. Recurring income/expense plans do not post automatically; the user explicitly approves each occurrence. A linked reminder tracks the next due date.
2. Cash-flow forecasting is an estimate over 30/90/180/365 days, based on active recurring plans and current loan schedules. It must not mutate loan balances or accrue interest merely by viewing the forecast.
3. Budget pacing provides remaining daily allowance and month-end spend estimate.
4. Bank-statement CSV import is preview-first and validates every row. A stable provider transaction ID is preferred for duplicate fingerprints; without one, a row-number fallback avoids discarding legitimate identical purchases but cannot guarantee idempotency if the provider reorders rows. Reconciliation requires exactly one potential account/amount/date candidate with an exact non-empty note/description match; uncertain rows are skipped for manual review and audited. New ledger entries require explicit user confirmation.
5. Category rules affect new CSV imports only and never silently recategorize existing history.
6. CSV export includes all expense and income entries and does not alter source data.
7. Existing UZS accounting, encrypted local database, PIN/DPAPI key protection, and backup format remain the foundation.

### Explicitly deferred from 1.5.0

Split transactions, multi-currency accounting, receipt/OCR attachments, cloud/family synchronization, and AI-based insights are not implemented in this increment. They require independent schema design and privacy/security acceptance tests.


## 1.5.1 — Appearance theme update

- Runtime theme selector is available in Settings: Dark and Light.
- Theme tokens are supplied through shared mutable WPF brushes and `DynamicResource`, covering the primary window and planning dialog, controls, popups, DataGrids, PIN dialogs, dashboard cards, and charts.
- Theme preference is stored as a non-sensitive `ui-theme.txt` value (`Dark` or `Light`) under the active app-data profile; no finance database migration is required.
- The isolated test profile stores its own theme preference and does not overwrite the user's normal profile.
- The dark navy/emerald appearance remains the default when no preference file exists or the preference is invalid.
