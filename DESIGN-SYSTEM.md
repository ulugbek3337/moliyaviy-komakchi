# Moliyaviy Ko‘makchi — UI brand integration 1.4.0

**Tagline:** Pul boshqaruvida aqlli yordamchi.

## Implemented in the Windows app
- Brand wordmark and geometric upward-growth symbol.
- Deep navy / emerald dark-mode palette, consistent cards, borders, navigation and controls.
- Dashboard KPI cards: net worth, monthly income, monthly expenses and savings rate.
- Recent income/expense activity list.
- Savings goals with target, due date, contribution history, progress and archive state.
- Monthly budget summary: limit, spent, remaining and utilization.
- Income register; income entries are linked to an account ledger and increase its balance.
- Expense analytics remain expense-only, as requested; no income/cash-flow charts were added.

## Accounting behaviour
- A saved income entry creates a positive `AccountTransactions` row of type `Income` and is included in the account balance and month income KPI.
- Savings goal contributions only update the goal tracker. They do not move money between accounts and do not change account balances. The UI makes this explicit.
- Existing encrypted database, DPAPI key, PIN, backup location and backup format remain unchanged. New tables are created with `CREATE TABLE IF NOT EXISTS`; no existing table is dropped or rewritten.

## Design tokens
See `Assets/Brand/design-tokens.json` and `Assets/Brand/design-tokens.css`.

Logo handoff files: primary SVG/PNG for dark and light surfaces, vertical SVG/PNG, standalone symbol SVG/PNG, monochrome navy/white/emerald SVG variants, and `MoliyaviyKomakchi.ico` for Windows.

## Theme coverage
Version 1.5.1 adds a runtime dark/light theme switch. Dark mode retains the navy/emerald identity; light mode uses white surfaces, a soft-gray canvas, navy text, and an accessible emerald accent. The selected theme is persisted in a separate `ui-theme.txt` preference file under the active app-data profile; the encrypted finance database and backup format are unchanged. Theme resources are shared across the main window, planning window, PIN dialogs, charts, grids, and date controls.
