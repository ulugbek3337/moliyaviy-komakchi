using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Printing;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MyFinance.Models;
using MyFinance.Services;
using MyFinance.Security;
using Microsoft.VisualBasic;

namespace MyFinance;

public partial class MainWindow : Window
{
    private readonly DatabaseService _db;
    // This timer runs only inside the visible app; it stops when the main window closes.
    private readonly DispatcherTimer _reminderTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private int? _editingExpenseId;
    private int? _editingIncomeId;
    private string _search = "";
    private List<Expense> _allExpenses = new();
    private List<Debt> _allDebts = new();
    private List<Loan> _allLoans = new();

    public MainWindow(SecurityService security)
    {
        App.StartupStage = "MainWindow: XAML interfeysini yuklash";
        InitializeComponent();
        App.StartupStage = "MainWindow: ma'lumotlar bazasi obyektini yaratish";
        _db = new DatabaseService(security);
        App.StartupStage = "MainWindow: ma'lumotlar bazasini ochish va migratsiya";
        _db.Initialize();
        ExpenseChartFromBox.SelectedDate = DateTime.Today.AddDays(-6);
        ExpenseChartToBox.SelectedDate = DateTime.Today;
        ExpenseChartPeriodBox.SelectionChanged += ExpenseChartPeriod_SelectionChanged;
        if (_db.RecoveryKeyToShow is string recoveryKey)
        {
            MessageBox.Show(this,
                "Moliyaviy Ko‘makchi ma'lumotlari shifrlash bilan sozlandi.\n\nTIKLASH KALITI:\n" + recoveryKey +
                "\n\nTiklash paketi: " + _db.RecoveryPackagePath +
                "\n\nKalit va tiklash paketini bir-biridan alohida, xavfsiz joyda saqlang. Kalitni yo'qotsangiz boshqa Windows profilida ma'lumotni ochib bo'lmasligi mumkin.",
                "Moliyaviy Ko‘makchi — tiklash kaliti", MessageBoxButton.OK, MessageBoxImage.Warning);
            var saveKey = new SaveFileDialog { Title = "Tiklash kalitini xavfsiz joyga saqlash", Filter = "Matn fayli (*.txt)|*.txt", FileName = "MyFinance-Recovery-Key.txt", AddExtension = true };
            if (saveKey.ShowDialog(this) == true) _db.ExportRecoveryKey(saveKey.FileName);
        }
        ExpenseDateBox.SelectedDate = DateTime.Today;
        IncomeDateBox.SelectedDate = DateTime.Today;
        SavingsGoalDateBox.SelectedDate = DateTime.Today.AddMonths(6);
        SavingsContributionDateBox.SelectedDate = DateTime.Today;
        DepositDateBox.SelectedDate = DateTime.Today;
        DebtDateBox.SelectedDate = DateTime.Today;
        LoanDateBox.SelectedDate = DateTime.Today;
        ReminderDateBox.SelectedDate = DateTime.Today.AddDays(7);
        ReportFromBox.SelectedDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        ReportToBox.SelectedDate = DateTime.Today;
        BudgetMonthBox.Text = DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        AccountKindBox.SelectedIndex = 0;
        DebtDirectionBox.SelectedIndex = 0;
        DebtInterestModeBox.SelectedIndex = 0;
        DebtOperationTypeBox.SelectedIndex = 0;
        DebtTermsChoiceBox.SelectedIndex = 0;
        LoanTypeBox.SelectedIndex = 0;
        ExpensePaymentBox.SelectedIndex = 0;
        LoanPaymentTypeBox.SelectedIndex = 0;
        LoanStrategyBox.SelectedIndex = 0;
        ReminderKindBox.SelectedIndex = 0;
        _reminderTimer.Tick += (_, _) => CheckReminderNotifications();
        App.StartupStage = "MainWindow: dashboard va bo'limlarni yuklash";
        RefreshAll();
        App.StartupStage = "MainWindow: dastlabki zaxirani tekshirish";
        RunBackup(false);
        App.StartupStage = "MainWindow: konstruktor yakunlandi";
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Opacity = 0;
        BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        AnimateEntrance(SummaryCardsGrid, 10, 260);
        AnimateEntrance(MainTabs.SelectedContent as UIElement, 8, 240);
        // No tray icon, Windows startup registration, or scheduled background task.
        // Reminder checks are performed only while this main window is open.
        _reminderTimer.Start();
        BackupPathText.Text = $"Zaxira papkasi: {_db.BackupFolder}";
        ThemeStatusText.Text = ThemeService.IsLight ? "Kunduzgi rejim faol." : "Tungi rejim faol.";
        StatusText.Text = "Avtomatik saqlash faol. Ilova yopilganda dastur to‘liq chiqadi.";
        CheckReminderNotifications();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // X closes the app completely. All database mutations are already persisted
        // after each SQLite transaction; this adds a final encrypted save and backup.
        _reminderTimer.Stop();
        RunBackup(true);
        try
        {
            _db.Dispose();
        }
        catch (Exception ex)
        {
            e.Cancel = true;
            _reminderTimer.Start();
            MessageBox.Show(this,
                "Ma’lumotlarning yakuniy saqlanishida xatolik yuz berdi. Ilova yopilmadi.\n\n" + ex.Message,
                "Moliyaviy Ko‘makchi — saqlash xatosi",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void RestoreWindow()
    {
        Show();
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void RestoreFromActivation() => RestoreWindow();

    private void RefreshAll()
    {
        RefreshAccounts(); RefreshCategories(); RefreshBudgets(); RefreshExpenses(); RefreshIncomes(); RefreshSavingsGoals(); RefreshDebts(); RefreshLoans(); RefreshReminders();
        AuditGrid.ItemsSource = _db.GetAudit();
        UpdateDashboard(); ApplyExpenseSearch();
    }

    private void RefreshAccounts()
    {
        var allAccounts = _db.GetAccounts(includeInactive: true);
        var activeAccounts = allAccounts.Where(a => a.IsActive).ToList();
        AccountsGrid.ItemsSource = allAccounts;
        AccountHistoryGrid.ItemsSource = _db.GetAccountTransactions();
        SetComboItems(ExpenseAccountBox, activeAccounts, nameof(Account.Name));
        SetComboItems(IncomeAccountBox, activeAccounts, nameof(Account.Name));
        SetComboItems(DepositAccountBox, activeAccounts, nameof(Account.Name));
        SetComboItems(DebtAccountBox, activeAccounts, nameof(Account.Name));
        SetComboItems(DebtOperationAccountBox, activeAccounts, nameof(Account.Name));
        SetComboItems(LoanAccountBox, activeAccounts, nameof(Account.Name));
        SetComboItems(LoanPaymentAccountBox, activeAccounts, nameof(Account.Name));
        AccountsInfoText.Text = $"Faol hisoblar: {activeAccounts.Count} ta · Umumiy balans: {Money.Format(activeAccounts.Sum(a => a.Balance))} · Yashirilgan: {allAccounts.Count(a => !a.IsActive)}";
    }

    private void RefreshCategories()
    {
        var all = _db.GetCategories(true);
        CategoriesGrid.ItemsSource = all;
        SetComboItems(ExpenseCategoryBox, all.Where(c => c.IsActive).ToList(), nameof(Category.Name));
        BudgetCategoryBox.Items.Clear();
        BudgetCategoryBox.Items.Add(new ComboBoxItem { Content = "Umumiy budjet", Tag = 0 });
        foreach (var item in all.Where(c => c.IsActive)) BudgetCategoryBox.Items.Add(new ComboBoxItem { Content = item.Name, Tag = item.Id });
        if (ExpenseCategoryBox.SelectedIndex < 0 && ExpenseCategoryBox.Items.Count > 0) ExpenseCategoryBox.SelectedIndex = 0;
        if (BudgetCategoryBox.SelectedIndex < 0) BudgetCategoryBox.SelectedIndex = 0;
    }

    private void RefreshExpenses()
    {
        _allExpenses = _db.GetExpenses();
        ExpensesGrid.ItemsSource = _allExpenses;
        ApplyExpenseSearch();
        ExpenseCountText.Text = $"Jami {_allExpenses.Count} ta xarajat";
        RefreshExpenseAnalytics();
    }

    private void RefreshIncomes()
    {
        IncomeGrid.ItemsSource = _db.GetIncomes();
    }

    private void RefreshSavingsGoals()
    {
        var goals = _db.GetSavingsGoals(includeInactive: true);
        SavingsGoalsGrid.ItemsSource = goals;
        SetComboItems(SavingsGoalSelectorBox, goals.Where(g => g.IsActive).ToList(), nameof(SavingsGoal.Name));
        DashboardSavingsGoalsItems.Items.Clear();
        var activeGoals = goals.Where(g => g.IsActive).Take(4).ToList();
        DashboardSavingsEmptyText.Visibility = activeGoals.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var goal in activeGoals)
        {
            var block = new StackPanel { Margin = new Thickness(0, 0, 0, 13) };
            var header = new DockPanel { LastChildFill = true };
            var name = new TextBlock { Text = $"{goal.Icon}  {goal.Name}", Foreground = ThemeService.GetBrush("Theme.TextPrimary"), FontWeight = FontWeights.SemiBold, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            var amount = new TextBlock { Text = $"{goal.SavedDisplay} / {goal.TargetDisplay}", Foreground = ThemeService.GetBrush("Theme.Success"), FontSize = 10, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
            DockPanel.SetDock(amount, Dock.Right); header.Children.Add(amount); header.Children.Add(name);
            var bar = new ProgressBar { Height = 7, Minimum = 0, Maximum = 100, Value = 0, Background = ThemeService.GetBrush("Theme.ProgressTrack"), Foreground = ThemeService.GetBrush("Theme.Accent"), Margin = new Thickness(0, 7, 0, 4) };
            bar.BeginAnimation(ProgressBar.ValueProperty, new System.Windows.Media.Animation.DoubleAnimation(0, goal.ProgressPercent, TimeSpan.FromMilliseconds(420)) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
            var detailText = goal.TargetDate is DateTime target ? $"{goal.ProgressPercent}% · Muddat: {target:dd.MM.yyyy}" : $"{goal.ProgressPercent}% · Qoldi: {goal.RemainingDisplay}";
            var detail = new TextBlock { Text = detailText, Foreground = ThemeService.GetBrush("Theme.TextMuted"), FontSize = 9 };
            block.Children.Add(header); block.Children.Add(bar); block.Children.Add(detail);
            DashboardSavingsGoalsItems.Items.Add(block);
        }
    }

    private void RefreshBudgets()
    {
        var month = DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var budgets = _db.GetBudgets(month);
        BudgetsGrid.ItemsSource = budgets;
        if (budgets.Count == 0)
        {
            BudgetSummaryText.Text = "Bu oy uchun budjet belgilanmagan.";
            BudgetLimitSummaryText.Text = BudgetSpentSummaryText.Text = BudgetRemainingSummaryText.Text = Money.Format(0);
            BudgetPercentSummaryText.Text = "0%";
        }
        else
        {
            var overall = budgets.FirstOrDefault(b => b.CategoryId is null);
            // If a general budget exists, use it for overall totals; otherwise sum category budgets.
            var limit = overall?.LimitAmount ?? budgets.Sum(b => b.LimitAmount);
            var spent = overall?.SpentAmount ?? budgets.Sum(b => b.SpentAmount);
            var remaining = limit - spent;
            BudgetLimitSummaryText.Text = Money.Format(limit);
            BudgetSpentSummaryText.Text = Money.Format(spent);
            BudgetRemainingSummaryText.Text = Money.Format(remaining);
            BudgetPercentSummaryText.Text = $"{(limit <= 0 ? 0 : (int)Math.Round(spent * 100d / limit))}%";
            var lines = budgets.Select(b => $"{b.CategoryName}: {Money.Format(b.SpentAmount)} / {Money.Format(b.LimitAmount)} ({b.PercentUsed}%)");
            BudgetSummaryText.Text = string.Join("   ·   ", lines);
        }
        PopulateBudgetProgress(budgets);
    }

    private void PopulateBudgetProgress(IEnumerable<Budget> budgets)
    {
        BudgetProgressItems.Items.Clear();
        foreach (var budget in budgets)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 5, 0, 7) };
            var row = new DockPanel();
            row.Children.Add(new TextBlock { Text = budget.CategoryName, Foreground = ThemeService.GetBrush("Theme.TextPrimary"), FontWeight = FontWeights.SemiBold });
            var amount = new TextBlock { Text = $"{budget.PercentUsed}%", Foreground = ThemeService.GetBrush("Theme.Success"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
            DockPanel.SetDock(amount, Dock.Right); row.Children.Add(amount);
            var bar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Value = Math.Min(100, budget.PercentUsed), Background = ThemeService.GetBrush("Theme.ProgressTrack"), Foreground = budget.PercentUsed >= 100 ? ThemeService.GetBrush("Theme.Danger") : ThemeService.GetBrush("Theme.Accent"), Margin = new Thickness(0, 5, 0, 0) };
            var detail = new TextBlock { Text = $"{Money.Format(budget.SpentAmount)} / {Money.Format(budget.LimitAmount)}", Foreground = ThemeService.GetBrush("Theme.TextSecondary"), FontSize = 10, Margin = new Thickness(0, 3, 0, 0) };
            var targetValue = Math.Min(100, budget.PercentUsed);
            bar.Value = 0;
            bar.BeginAnimation(ProgressBar.ValueProperty, new System.Windows.Media.Animation.DoubleAnimation(0, targetValue, TimeSpan.FromMilliseconds(420)) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
            panel.Children.Add(row); panel.Children.Add(bar); panel.Children.Add(detail); BudgetProgressItems.Items.Add(panel);
        }
    }

    private void RefreshDebts()
    {
        _allDebts = _db.GetDebts();
        DebtsGrid.ItemsSource = _allDebts;
        DebtPaymentsGrid.ItemsSource = _db.GetDebtPayments();
        SetComboItems(DebtSelectorBox, _allDebts.Where(d => !d.IsClosed).ToList(), nameof(Debt.Counterparty));
    }

    private void RefreshLoans()
    {
        _allLoans = _db.GetLoans();
        LoansGrid.ItemsSource = _allLoans;
        LoanPaymentsGrid.ItemsSource = _db.GetLoanPayments();
        SetComboItems(LoanSelectorBox, _allLoans.Where(l => !l.IsClosed).ToList(), nameof(Loan.Name));
        if (LoansGrid.SelectedItem is Loan loan) LoanScheduleGrid.ItemsSource = _db.CalculateSchedule(loan);
    }

    private void RefreshReminders()
    {
        // Display upcoming reminders; recurring items are reminders only and never auto-create an expense.
        RemindersGrid.ItemsSource = _db.GetAllReminders();
    }

    private void UpdateDashboard()
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var accounts = _db.GetAccounts();
        var debts = _db.GetDebts(false);
        var expenses = _db.GetExpenses(monthStart, today);
        var incomes = _db.GetIncomes(monthStart, today);
        var balance = accounts.Sum(a => a.Balance);
        var borrowed = debts.Where(d => d.Direction == "Olingan").Sum(d => d.TotalOutstanding);
        var bankLiabilities = _allLoans.Where(l => !l.IsClosed).Sum(l => l.TotalOutstanding);
        var monthlyIncome = incomes.Sum(i => i.Amount);
        var monthlyExpenses = expenses.Sum(e => e.Amount);

        NetWorthText.Text = Money.Format(balance - borrowed - bankLiabilities);
        MonthlyIncomeText.Text = Money.Format(monthlyIncome);
        TotalMonthText.Text = Money.Format(monthlyExpenses);
        if (monthlyIncome > 0)
        {
            var rate = (monthlyIncome - monthlyExpenses) * 100d / monthlyIncome;
            SavingsRateText.Text = $"{rate:0.#}%";
            SavingsRateText.Foreground = rate >= 0 ? ThemeService.GetBrush("Theme.Success") : ThemeService.GetBrush("Theme.Danger");
            SavingsRateHintText.Text = rate >= 0 ? "Daromaddan saqlab qolingan ulush" : "Xarajatlar daromaddan yuqori";
        }
        else
        {
            SavingsRateText.Text = "—";
            SavingsRateHintText.Text = "Daromad kiritilsa hisoblanadi";
        }

        var recent = new List<DashboardTransaction>();
        recent.AddRange(_db.GetExpenses().Take(40).Select(e => new DashboardTransaction
        {
            Date = e.ExpenseDate, Title = string.IsNullOrWhiteSpace(e.Note) ? e.Category : e.Note,
            Category = e.Category, AccountName = e.AccountName, Kind = "Xarajat", Amount = e.Amount
        }));
        recent.AddRange(_db.GetIncomes().Take(40).Select(i => new DashboardTransaction
        {
            Date = i.IncomeDate, Title = string.IsNullOrWhiteSpace(i.Note) ? i.Source : i.Note,
            Category = i.Source, AccountName = i.AccountName, Kind = "Daromad", Amount = i.Amount
        }));
        RecentTransactionsGrid.ItemsSource = recent.OrderByDescending(x => x.Date).ThenByDescending(x => x.Kind == "Daromad").Take(8).ToList();

        DashboardGreetingText.Text = DateTime.Now.Hour < 12 ? "Xayrli tong!" : DateTime.Now.Hour < 18 ? "Xayrli kun!" : "Xayrli kech!";
        DashboardDateText.Text = DateTime.Now.ToString("dddd, dd MMMM yyyy", CultureInfo.GetCultureInfo("uz-Latn-UZ"));
    }

    private void AddExpense_Click(object sender, RoutedEventArgs e)
    {
        if (!TryAmount(ExpenseAmountBox.Text, out var amount)) { Warn("Xarajat summasini to'g'ri kiriting."); return; }
        if (ExpenseCategoryBox.SelectedItem is not Category category || ExpenseAccountBox.SelectedItem is not Account account) { Warn("Kategoriya va hisobni tanlang."); return; }
        var date = ExpenseDateBox.SelectedDate ?? DateTime.Today;
        var note = ExpenseNoteBox.Text.Trim();
        try
        {
            if (_editingExpenseId is int editId) { _db.UpdateExpense(editId, amount, category.Name, SelectedText(ExpensePaymentBox), account.Id, date, note); _editingExpenseId = null; StatusText.Text = "Xarajat yangilandi."; }
            else { _db.AddExpense(amount, category.Name, SelectedText(ExpensePaymentBox), account.Id, date, note); StatusText.Text = $"Xarajat saqlandi: {Money.Format(amount)}"; }
            ExpenseAmountBox.Clear(); ExpenseNoteBox.Clear(); ExpenseDateBox.SelectedDate = DateTime.Today; RefreshAll(); RunBackup(true); WarnBudgetIfNeeded(category.Name);
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void EditExpense_Click(object sender, RoutedEventArgs e)
    {
        if (ExpensesGrid.SelectedItem is not Expense item) { Warn("Tahrirlash uchun xarajatni tanlang."); return; }
        if (item.IsSystemGenerated) { Warn("Bu kredit yoki qarz foizi tizimi yaratgan hisob yozuvi. Uni bu bo‘limdan tahrirlab bo‘lmaydi."); return; }
        _editingExpenseId = item.Id; ExpenseAmountBox.Text = item.Amount.ToString(CultureInfo.InvariantCulture);
        var categories = ((IEnumerable<Category>)ExpenseCategoryBox.ItemsSource!).ToList();
        var selectedCategory = categories.FirstOrDefault(c => c.Name == item.Category);
        if (selectedCategory is null)
        {
            selectedCategory = ((IEnumerable<Category>)CategoriesGrid.ItemsSource!).FirstOrDefault(c => c.Name == item.Category);
            if (selectedCategory is not null) { categories.Add(selectedCategory); ExpenseCategoryBox.ItemsSource = categories; }
        }
        ExpenseCategoryBox.SelectedItem = selectedCategory;
        ExpenseAccountBox.SelectedItem = ((IEnumerable<Account>)ExpenseAccountBox.ItemsSource!).FirstOrDefault(a => a.Id == item.AccountId);
        ExpensePaymentBox.SelectedItem = ExpensePaymentBox.Items.Cast<object>().OfType<ComboBoxItem>().FirstOrDefault(x => Equals(x.Content, item.PaymentMethod));
        ExpenseDateBox.SelectedDate = item.ExpenseDate; ExpenseNoteBox.Text = item.Note; MainTabs.SelectedIndex = 3;
        StatusText.Text = "Xarajatni o'zgartirib, 'Saqlash' tugmasini bosing.";
    }

    private void DeleteExpense_Click(object sender, RoutedEventArgs e)
    {
        if (ExpensesGrid.SelectedItem is not Expense item) { Warn("O'chirish uchun xarajatni tanlang."); return; }
        if (MessageBox.Show($"{Money.Format(item.Amount)} xarajatini o'chirishni tasdiqlaysizmi? Tarixga yozuv qoldiriladi.", "Tasdiqlash", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { _db.DeleteExpense(item.Id); RefreshAll(); RunBackup(true); StatusText.Text = "Xarajat o'chirildi; audit tarixida saqlandi."; } catch (Exception ex) { Error(ex.Message); }
    }

    private void AddIncome_Click(object sender, RoutedEventArgs e)
    {
        if (!TryAmount(IncomeAmountBox.Text, out var amount)) { Warn("Daromad summasini to‘g‘ri kiriting."); return; }
        if (IncomeAccountBox.SelectedItem is not Account account) { Warn("Daromad tushadigan hisobni tanlang."); return; }
        try
        {
            var date = IncomeDateBox.SelectedDate ?? DateTime.Today;
            if (_editingIncomeId is int editId)
            {
                _db.UpdateIncome(editId, amount, IncomeSourceBox.Text, account.Id, date, IncomeNoteBox.Text);
                _editingIncomeId = null; StatusText.Text = "Daromad yozuvi yangilandi.";
            }
            else
            {
                _db.AddIncome(amount, IncomeSourceBox.Text, account.Id, date, IncomeNoteBox.Text);
                StatusText.Text = $"Daromad saqlandi: {Money.Format(amount)}";
            }
            IncomeAmountBox.Clear(); IncomeNoteBox.Clear(); IncomeDateBox.SelectedDate = DateTime.Today;
            RefreshAll(); RunBackup(true);
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void EditIncome_Click(object sender, RoutedEventArgs e)
    {
        if (IncomeGrid.SelectedItem is not Income item) { Warn("Tahrirlash uchun daromad yozuvini tanlang."); return; }
        _editingIncomeId = item.Id; IncomeSourceBox.Text = item.Source; IncomeAmountBox.Text = item.Amount.ToString(CultureInfo.InvariantCulture);
        IncomeAccountBox.SelectedValue = item.AccountId; IncomeDateBox.SelectedDate = item.IncomeDate; IncomeNoteBox.Text = item.Note;
        StatusText.Text = "Daromadni tahrirlang va saqlang.";
    }

    private void DeleteIncome_Click(object sender, RoutedEventArgs e)
    {
        if (IncomeGrid.SelectedItem is not Income item) { Warn("O‘chirish uchun daromad yozuvini tanlang."); return; }
        if (MessageBox.Show($"{Money.Format(item.Amount)} daromad yozuvini o‘chirishni tasdiqlaysizmi?", "Daromadni o‘chirish", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { _db.DeleteIncome(item.Id); RefreshAll(); RunBackup(true); StatusText.Text = "Daromad yozuvi o‘chirildi."; }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void AddSavingsGoal_Click(object sender, RoutedEventArgs e)
    {
        if (!TryAmount(SavingsGoalTargetBox.Text, out var target)) { Warn("Jamg‘arma maqsad summasini to‘g‘ri kiriting."); return; }
        try
        {
            _db.AddSavingsGoal(SavingsGoalNameBox.Text, target, SavingsGoalDateBox.SelectedDate, SavingsGoalIconBox.Text, "#00C987");
            SavingsGoalNameBox.Clear(); SavingsGoalTargetBox.Clear(); SavingsGoalIconBox.Text = "✦";
            RefreshSavingsGoals(); UpdateDashboard(); RunBackup(true); StatusText.Text = "Jamg‘arma maqsadi yaratildi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void AddSavingsContribution_Click(object sender, RoutedEventArgs e)
    {
        if (SavingsGoalSelectorBox.SelectedItem is not SavingsGoal goal || !TryAmount(SavingsContributionAmountBox.Text, out var amount))
        { Warn("Jamg‘arma maqsadi va summasini tanlang."); return; }
        try
        {
            _db.AddSavingsContribution(goal.Id, amount, SavingsContributionDateBox.SelectedDate ?? DateTime.Today, SavingsContributionNoteBox.Text);
            SavingsContributionAmountBox.Clear(); SavingsContributionNoteBox.Clear();
            RefreshSavingsGoals(); UpdateDashboard(); RunBackup(true); StatusText.Text = "Jamg‘arma progressi yangilandi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ToggleSavingsGoal_Click(object sender, RoutedEventArgs e)
    {
        if (SavingsGoalsGrid.SelectedItem is not SavingsGoal goal) { Warn("Faollashtirish yoki arxivlash uchun maqsadni tanlang."); return; }
        try
        {
            _db.SetSavingsGoalActive(goal.Id, !goal.IsActive); RefreshSavingsGoals(); UpdateDashboard(); RunBackup(true);
            StatusText.Text = goal.IsActive ? "Jamg‘arma maqsadi arxivlandi." : "Jamg‘arma maqsadi faollashtirildi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void AddAccount_Click(object sender, RoutedEventArgs e)
    {
        if (!TryAmount(AccountOpeningBox.Text, out var opening, allowZero: true)) { Warn("Boshlang'ich balansni tekshiring."); return; }
        try { _db.AddAccount(AccountNameBox.Text, SelectedText(AccountKindBox), opening); AccountNameBox.Clear(); AccountOpeningBox.Text = "0"; RefreshAll(); RunBackup(true); } catch (Exception ex) { Error(ex.Message); }
    }

    private void EditAccount_Click(object sender, RoutedEventArgs e)
    {
        if (AccountsGrid.SelectedItem is not Account account) { Warn("Tahrirlash uchun hisobni tanlang."); return; }
        var name = Interaction.InputBox("Hisobning yangi nomi:", "Hisob nomini o'zgartirish", account.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        try { _db.RenameAccount(account.Id, name); RefreshAll(); RunBackup(true); StatusText.Text = "Hisob nomi yangilandi."; }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ToggleAccount_Click(object sender, RoutedEventArgs e)
    {
        if (AccountsGrid.SelectedItem is not Account account) { Warn("Yashirish yoki faollashtirish uchun hisobni tanlang."); return; }
        var action = account.IsActive ? "yashirish" : "faollashtirish";
        if (MessageBox.Show($"'{account.Name}' hisobini {action}ni tasdiqlaysizmi? Tarixiy operatsiyalar saqlanadi.", "Hisob holati", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { _db.SetAccountActive(account.Id, !account.IsActive); RefreshAll(); RunBackup(true); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void AddMoney_Click(object sender, RoutedEventArgs e)
    {
        if (DepositAccountBox.SelectedItem is not Account account || !TryAmount(DepositAmountBox.Text, out var amount)) { Warn("Hisob va to'ldirish summasini kiriting."); return; }
        try { _db.AddMoneyToAccount(account.Id, amount, DepositDateBox.SelectedDate ?? DateTime.Today, "Hisobga qo'shilgan mablag'"); DepositAmountBox.Clear(); RefreshAll(); RunBackup(true); StatusText.Text = $"{account.Name} hisobiga {Money.Format(amount)} qo'shildi."; } catch (Exception ex) { Error(ex.Message); }
    }

    private void AddCategory_Click(object sender, RoutedEventArgs e)
    {
        try { _db.AddCategory(CategoryNameBox.Text, CategoryColorBox.Text.Trim(), CategoryIconBox.Text.Trim()); CategoryNameBox.Clear(); RefreshAll(); RunBackup(true); } catch (Exception ex) { Error(ex.Message); }
    }

    private void ToggleCategory_Click(object sender, RoutedEventArgs e)
    {
        if (CategoriesGrid.SelectedItem is not Category category) { Warn("Kategoriya tanlang."); return; }
        try { _db.UpdateCategory(category.Id, category.Name, category.Color, category.Icon, !category.IsActive); RefreshAll(); RunBackup(true); } catch (Exception ex) { Error(ex.Message); }
    }

    private void EditCategory_Click(object sender, RoutedEventArgs e)
    {
        if (CategoriesGrid.SelectedItem is not Category category) { Warn("Tahrirlash uchun kategoriya tanlang."); return; }
        var name = Interaction.InputBox("Kategoriya nomi:", "Kategoriyani tahrirlash", category.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        var color = Interaction.InputBox("Rang (#RRGGBB):", "Kategoriyani tahrirlash", category.Color);
        if (string.IsNullOrWhiteSpace(color)) return;
        var icon = Interaction.InputBox("Belgi yoki emoji:", "Kategoriyani tahrirlash", category.Icon);
        if (string.IsNullOrWhiteSpace(icon)) icon = category.Icon;
        try { _db.UpdateCategory(category.Id, name, color, icon, category.IsActive); RefreshAll(); RunBackup(true); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void SaveBudget_Click(object sender, RoutedEventArgs e)
    {
        if (!TryAmount(BudgetLimitBox.Text, out var limit) || !int.TryParse(BudgetAlertBox.Text, out var alert)) { Warn("Budjet summasi va ogohlantirish foizini tekshiring."); return; }
        var categoryId = (BudgetCategoryBox.SelectedItem as ComboBoxItem)?.Tag is int id && id > 0 ? id : (int?)null;
        try { _db.SaveBudget(BudgetMonthBox.Text.Trim(), categoryId, limit, alert); RefreshBudgets(); UpdateDashboard(); RunBackup(true); StatusText.Text = "Budjet saqlandi."; } catch (Exception ex) { Error(ex.Message); }
    }

    private void AddDebt_Click(object sender, RoutedEventArgs e)
    {
        if (DebtAccountBox.SelectedItem is not Account account || !TryAmount(DebtAmountBox.Text, out var amount) || !TryDecimal(DebtAnnualRateBox.Text, out var annual) || !TryDecimal(DebtOneTimeRateBox.Text, out var once) || !int.TryParse(DebtTermBox.Text, out var term)) { Warn("Qarz ma'lumotlari yoki summa noto'g'ri."); return; }
        try { _db.AddDebt(SelectedText(DebtDirectionBox), DebtPersonBox.Text, DebtTitleBox.Text, amount, DebtDateBox.SelectedDate ?? DateTime.Today, account.Id, SelectedText(DebtInterestModeBox), annual, once, term, DebtNotesBox.Text, ParseReminderTime(DebtReminderTimeBox.Text)); DebtAmountBox.Clear(); DebtPersonBox.Clear(); DebtTitleBox.Clear(); RefreshAll(); RunBackup(true); } catch (Exception ex) { Error(ex.Message); }
    }

    private void DebtOperation_Click(object sender, RoutedEventArgs e)
    {
        if (DebtSelectorBox.SelectedItem is not Debt debt || !TryAmount(DebtOperationAmountBox.Text, out var amount)) { Warn("Faol qarz va summani tanlang."); return; }
        try
        {
            if (DebtOperationAccountBox.SelectedItem is not Account operationAccount) { Warn("Operatsiya uchun hisob tanlang."); return; }
            if (SelectedText(DebtOperationTypeBox) == "Qo'shimcha summa")
            {
                var inherit = SelectedText(DebtTermsChoiceBox) == "Avvalgi shartlar";
                _db.AddDebtTranche(debt.Id, operationAccount.Id, amount, DateTime.Today, inherit, SelectedText(DebtInterestModeBox), ParseDecimal(DebtAnnualRateBox.Text), ParseDecimal(DebtOneTimeRateBox.Text), ParseInt(DebtTermBox.Text), "Qo'shimcha qarz", ParseReminderTime(DebtReminderTimeBox.Text));
            }
            else _db.RecordDebtPayment(debt.Id, operationAccount.Id, amount, DateTime.Today, "Qarz to'lovi / qaytarish");
            DebtOperationAmountBox.Clear(); RefreshAll(); RunBackup(true);
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void AddLoan_Click(object sender, RoutedEventArgs e)
    {
        if (LoanAccountBox.SelectedItem is not Account account || !TryAmount(LoanPrincipalBox.Text, out var amount) || !TryDecimal(LoanRateBox.Text, out var rate) || !int.TryParse(LoanTermBox.Text, out var term)) { Warn("Kredit summasi, foizi, muddati va hisobini tekshiring."); return; }
        try { _db.AddLoan(LoanNameBox.Text, LoanLenderBox.Text, amount, rate, term, SelectedText(LoanTypeBox), LoanDateBox.SelectedDate ?? DateTime.Today, account.Id, ParseReminderTime(LoanReminderTimeBox.Text)); LoanPrincipalBox.Clear(); RefreshAll(); RunBackup(true); StatusText.Text = "Kredit qo'shildi. Hisobga kelib tushgan summa balansga qo'shildi."; } catch (Exception ex) { Error(ex.Message); }
    }

    private void LoanPayment_Click(object sender, RoutedEventArgs e)
    {
        if (LoanSelectorBox.SelectedItem is not Loan loan || LoanPaymentAccountBox.SelectedItem is not Account paymentAccount || !TryAmount(LoanPaymentAmountBox.Text, out var amount)) { Warn("Kredit, to'lov hisobi va summani tanlang."); return; }
        try { _db.RecordLoanPayment(loan.Id, paymentAccount.Id, amount, DateTime.Today, SelectedText(LoanPaymentTypeBox), SelectedText(LoanStrategyBox), "Kredit to'lovi"); LoanPaymentAmountBox.Clear(); RefreshAll(); RunBackup(true); } catch (Exception ex) { Error(ex.Message); }
    }

    private void LoansGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LoansGrid.SelectedItem is Loan loan) LoanScheduleGrid.ItemsSource = _db.CalculateSchedule(loan);
    }

    private void AddReminder_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ReminderTitleBox.Text) || ReminderDateBox.SelectedDate is not DateTime date || !TimeSpan.TryParseExact(ReminderTimeBox.Text, @"hh\:mm", CultureInfo.InvariantCulture, out var time)) { Warn("Eslatma nomi, sanasi yoki vaqtini tekshiring (HH:mm)."); return; }
        try
        {
            _db.AddReminder(SelectedText(ReminderKindBox), ReminderTitleBox.Text.Trim(), date, time);
            ReminderTitleBox.Clear(); RefreshReminders(); RunBackup(true);
            StatusText.Text = "Eslatma saqlandi. Bildirishnomalar faqat ilova ochiq paytda ishlaydi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void EditReminder_Click(object sender, RoutedEventArgs e)
    {
        if (RemindersGrid.SelectedItem is not Reminder reminder) { Warn("Tahrirlash uchun eslatmani tanlang."); return; }
        var title = Interaction.InputBox("Eslatma nomi:", "Eslatmani tahrirlash", reminder.Title);
        if (string.IsNullOrWhiteSpace(title)) return;
        var dateText = Interaction.InputBox("Sana (kk.oo.yyyy):", "Eslatmani tahrirlash", reminder.DueDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
        if (!DateTime.TryParseExact(dateText.Trim(), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dueDate)) { Warn("Sana dd.MM.yyyy formatida bo‘lsin."); return; }
        var time = Interaction.InputBox("Vaqt (HH:mm):", "Eslatmani tahrirlash", reminder.ReminderTime);
        try { _db.UpdateReminder(reminder.Id, title, dueDate, ParseReminderTime(time)); RefreshReminders(); RunBackup(true); StatusText.Text = "Eslatma yangilandi."; }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ToggleReminder_Click(object sender, RoutedEventArgs e)
    {
        if (RemindersGrid.SelectedItem is not Reminder reminder) { Warn("Eslatma tanlang."); return; }
        try { _db.SetReminderActive(reminder.Id, !reminder.IsActive); RefreshReminders(); RunBackup(true); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void CheckReminderNotifications()
    {
        try
        {
            var now = DateTime.Now;
            foreach (var item in _db.GetDueReminders(now))
            {
                var daysBefore = (item.DueDate.Date - now.Date).Days;
                if (daysBefore > 0 && daysBefore != 3) continue;
                if (item.LastNotifiedDate?.Date == now.Date) continue;
                if (!TimeSpan.TryParse(item.ReminderTime, out var time) || now.TimeOfDay < time) continue;

                var message = daysBefore == 3 ? "3 kun qoldi" : daysBefore == 0 ? "bugun" : $"{Math.Abs(daysBefore)} kun kechikdi";
                // Mark first so a modal dialog or dispatcher re-entry cannot show duplicates.
                _db.MarkReminderNotified(item.Id, now.Date);
                MessageBox.Show(this,
                    $"{item.Title} — {message}. Xarajat avtomatik yozilmaydi.",
                    "Moliyaviy Ko‘makchi eslatmasi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception ex) { StatusText.Text = "Eslatma tekshiruvi: " + ex.Message; }
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var from = ReportFromBox.SelectedDate; var to = ReportToBox.SelectedDate;
        var expenses = _db.GetExpenses(from, to);
        var dialog = new SaveFileDialog { Title = "Hisobotni Excel ochadigan CSV sifatida saqlash", Filter = "CSV (*.csv)|*.csv", FileName = $"MyFinance_{DateTime.Today:yyyyMMdd}.csv", AddExtension = true, DefaultExt = ".csv" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var lines = new List<string> { "Sana,Kategoriya,Hisob,To'lov turi,Izoh,Summa_UZS" };
            foreach (var x in expenses) lines.Add(string.Join(",", Csv(x.ExpenseDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)), Csv(x.Category), Csv(x.AccountName), Csv(x.PaymentMethod), Csv(x.Note), x.Amount.ToString(CultureInfo.InvariantCulture)));
            File.WriteAllText(dialog.FileName, string.Join(Environment.NewLine, lines), new UTF8Encoding(true));
            StatusText.Text = "CSV/Excel uchun hisobot saqlandi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ExportExcel_Click(object sender, RoutedEventArgs e)
    {
        var from = ReportFromBox.SelectedDate;
        var to = ReportToBox.SelectedDate;
        var expenses = _db.GetExpenses(from, to);
        var accounts = _db.GetAccounts(true);
        var debts = _db.GetDebts(false);
        var loans = _db.GetLoans();
        var budgets = _db.GetBudgets(DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        var dialog = new SaveFileDialog
        {
            Title = "Moliyaviy Ko‘makchi hisobotini Excel formatida saqlash",
            Filter = "Excel fayli (*.xlsx)|*.xlsx",
            FileName = $"MyFinance_{DateTime.Today:yyyyMMdd}.xlsx",
            DefaultExt = ".xlsx",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var sheets = new List<(string Name, List<string[]> Rows)>
            {
                ("Xarajatlar", new List<string[]> { new[] { "Sana", "Kategoriya", "Hisob", "To'lov turi", "Izoh", "Summa UZS" } }
                    .Concat(expenses.Select(x => new[] { x.ExpenseDate.ToString("dd.MM.yyyy"), x.Category, x.AccountName, x.PaymentMethod, x.Note, x.Amount.ToString(CultureInfo.InvariantCulture) })).ToList()),
                ("Hisoblar", new List<string[]> { new[] { "Hisob", "Turi", "Boshlang'ich balans", "Joriy balans" } }
                    .Concat(accounts.Select(x => new[] { x.Name, x.Kind, x.OpeningBalance.ToString(CultureInfo.InvariantCulture), x.Balance.ToString(CultureInfo.InvariantCulture) })).ToList()),
                ("Qarzlar", new List<string[]> { new[] { "Yo'nalish", "Kim", "Nomi", "Asosiy qoldiq", "Foiz qoldig'i", "Jami qoldiq", "Holat" } }
                    .Concat(debts.Select(x => new[] { x.Direction, x.Counterparty, x.Title, x.PrincipalOutstanding.ToString(CultureInfo.InvariantCulture), x.InterestOutstanding.ToString(CultureInfo.InvariantCulture), x.TotalOutstanding.ToString(CultureInfo.InvariantCulture), x.IsClosed ? "Yopilgan" : "Faol" })).ToList()),
                ("Kreditlar", new List<string[]> { new[] { "Kredit", "Tashkilot", "Asosiy qoldiq", "Foiz qoldig'i", "Yillik foiz", "Qolgan oy", "Usul" } }
                    .Concat(loans.Select(x => new[] { x.Name, x.Lender, x.PrincipalOutstanding.ToString(CultureInfo.InvariantCulture), x.InterestOutstanding.ToString(CultureInfo.InvariantCulture), x.AnnualRate.ToString(CultureInfo.InvariantCulture), x.RemainingMonths.ToString(CultureInfo.InvariantCulture), x.RepaymentType })).ToList()),
                ("Budjetlar", new List<string[]> { new[] { "Oy", "Kategoriya", "Limit", "Sarflandi", "Foiz" } }
                    .Concat(budgets.Select(x => new[] { x.MonthKey, x.CategoryName, x.LimitAmount.ToString(CultureInfo.InvariantCulture), x.SpentAmount.ToString(CultureInfo.InvariantCulture), x.PercentUsed.ToString(CultureInfo.InvariantCulture) })).ToList()),
                ("Hisob harakati", new List<string[]> { new[] { "Sana", "Hisob", "Operatsiya", "O'zgarish UZS", "Izoh" } }
                    .Concat(_db.GetAccountTransactions().Select(x => new[] { x.TransactionDate.ToString("dd.MM.yyyy"), x.AccountName, x.Type, x.Delta.ToString(CultureInfo.InvariantCulture), x.Note })).ToList()),
                ("Qarz to'lovlari", new List<string[]> { new[] { "Sana", "Yo'nalish", "Kim", "Hisob", "Jami", "Foiz", "Asosiy qarz", "Izoh" } }
                    .Concat(_db.GetDebtPayments().Select(x => new[] { x.PaymentDate.ToString("dd.MM.yyyy"), x.Direction, x.Counterparty, x.AccountName, x.Amount.ToString(CultureInfo.InvariantCulture), x.InterestPart.ToString(CultureInfo.InvariantCulture), x.PrincipalPart.ToString(CultureInfo.InvariantCulture), x.Note })).ToList()),
                ("Kredit to'lovlari", new List<string[]> { new[] { "Sana", "Kredit", "Tashkilot", "Hisob", "Jami", "Foiz", "Asosiy qarz", "Turi", "Izoh" } }
                    .Concat(_db.GetLoanPayments().Select(x => new[] { x.PaymentDate.ToString("dd.MM.yyyy"), x.LoanName, x.Lender, x.AccountName, x.Amount.ToString(CultureInfo.InvariantCulture), x.InterestPart.ToString(CultureInfo.InvariantCulture), x.PrincipalPart.ToString(CultureInfo.InvariantCulture), x.PaymentType, x.Note })).ToList())
            };
            WriteExcelWorkbook(dialog.FileName, sheets);
            StatusText.Text = $"Excel hisoboti {sheets.Count} ta varaq bilan saqlandi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private static void WriteExcelWorkbook(string filePath, IReadOnlyList<(string Name, List<string[]> Rows)> sheets)
    {
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace packageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace content = "http://schemas.openxmlformats.org/package/2006/content-types";
        using var archive = ZipFile.Open(filePath, ZipArchiveMode.Create);

        var contentTypes = new XElement(content + "Types",
            new XElement(content + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(content + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            new XElement(content + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")));
        var rootRels = new XElement(packageRel + "Relationships",
            new XElement(packageRel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"), new XAttribute("Target", "xl/workbook.xml")));
        var workbookSheets = new XElement(main + "sheets");
        var workbookRels = new XElement(packageRel + "Relationships");

        for (var index = 0; index < sheets.Count; index++)
        {
            var sheetNo = index + 1;
            contentTypes.Add(new XElement(content + "Override", new XAttribute("PartName", $"/xl/worksheets/sheet{sheetNo}.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
            workbookSheets.Add(new XElement(main + "sheet", new XAttribute("name", sheets[index].Name), new XAttribute("sheetId", sheetNo), new XAttribute(rel + "id", $"rId{sheetNo}")));
            workbookRels.Add(new XElement(packageRel + "Relationship", new XAttribute("Id", $"rId{sheetNo}"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"), new XAttribute("Target", $"worksheets/sheet{sheetNo}.xml")));

            var rows = new XElement(main + "sheetData");
            for (var rowIndex = 0; rowIndex < sheets[index].Rows.Count; rowIndex++)
            {
                var row = new XElement(main + "row", new XAttribute("r", rowIndex + 1));
                for (var colIndex = 0; colIndex < sheets[index].Rows[rowIndex].Length; colIndex++)
                {
                    var value = sheets[index].Rows[rowIndex][colIndex] ?? "";
                    var cellRef = ExcelColumnName(colIndex + 1) + (rowIndex + 1).ToString(CultureInfo.InvariantCulture);
                    if (rowIndex > 0 && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                        row.Add(new XElement(main + "c", new XAttribute("r", cellRef), new XElement(main + "v", number.ToString(CultureInfo.InvariantCulture))));
                    else
                        row.Add(new XElement(main + "c", new XAttribute("r", cellRef), new XAttribute("t", "inlineStr"), new XElement(main + "is", new XElement(main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), value))));
                }
                rows.Add(row);
            }
            var worksheet = new XDocument(new XElement(main + "worksheet", new XElement(main + "sheetFormatPr", new XAttribute("defaultRowHeight", "18")), rows));
            WriteXmlEntry(archive, $"xl/worksheets/sheet{sheetNo}.xml", worksheet);
        }

        WriteXmlEntry(archive, "[Content_Types].xml", new XDocument(contentTypes));
        WriteXmlEntry(archive, "_rels/.rels", new XDocument(rootRels));
        WriteXmlEntry(archive, "xl/workbook.xml", new XDocument(new XElement(main + "workbook", new XAttribute(XNamespace.Xmlns + "r", rel), workbookSheets)));
        WriteXmlEntry(archive, "xl/_rels/workbook.xml.rels", new XDocument(workbookRels));
    }

    private static string ExcelColumnName(int number)
    {
        var name = "";
        while (number > 0) { number--; name = (char)('A' + number % 26) + name; number /= 26; }
        return name;
    }

    private static void WriteXmlEntry(ZipArchive archive, string name, XDocument document)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        document.Save(stream);
    }

    private void ReportToday_Click(object sender, RoutedEventArgs e)
    {
        ReportFromBox.SelectedDate = DateTime.Today; ReportToBox.SelectedDate = DateTime.Today; GenerateReport_Click(sender, e);
    }

    private void ReportWeek_Click(object sender, RoutedEventArgs e)
    {
        var today = DateTime.Today; var start = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        ReportFromBox.SelectedDate = start; ReportToBox.SelectedDate = start.AddDays(6); GenerateReport_Click(sender, e);
    }

    private void ReportMonth_Click(object sender, RoutedEventArgs e)
    {
        var today = DateTime.Today; ReportFromBox.SelectedDate = new DateTime(today.Year, today.Month, 1); ReportToBox.SelectedDate = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month)); GenerateReport_Click(sender, e);
    }

    private void ReportYear_Click(object sender, RoutedEventArgs e)
    {
        var today = DateTime.Today; ReportFromBox.SelectedDate = new DateTime(today.Year, 1, 1); ReportToBox.SelectedDate = new DateTime(today.Year, 12, 31); GenerateReport_Click(sender, e);
    }

    private static readonly string[] ExpenseChartColors =
    {
        "#00C987", "#34D399", "#FBBF24", "#F472B6", "#A78BFA", "#FB923C", "#2DD4BF", "#94A3B8"
    };

    private void ExpenseChartPeriod_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var isCustom = ExpenseChartPeriodBox.SelectedItem is ComboBoxItem item &&
                       string.Equals(item.Content?.ToString(), "Maxsus", StringComparison.Ordinal);
        ExpenseCustomRangePanel.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        if (_db is not null && IsInitialized) RefreshExpenseAnalytics();
    }

    private void RefreshExpenseAnalytics_Click(object sender, RoutedEventArgs e)
    {
        if (IsCustomExpenseChartRange() &&
            ExpenseChartFromBox.SelectedDate is DateTime from &&
            ExpenseChartToBox.SelectedDate is DateTime to && from > to)
        {
            Warn("Boshlanish sanasi tugash sanasidan keyin bo'lmasin.");
            return;
        }

        RefreshExpenseAnalytics();
        StatusText.Text = "Xarajat diagrammalari yangilandi.";
    }

    private bool IsCustomExpenseChartRange() =>
        ExpenseChartPeriodBox.SelectedItem is ComboBoxItem item &&
        string.Equals(item.Content?.ToString(), "Maxsus", StringComparison.Ordinal);

    private (DateTime From, DateTime To) GetExpenseChartRange()
    {
        var today = DateTime.Today;
        var selected = (ExpenseChartPeriodBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Oy";
        return selected switch
        {
            "Hafta" => (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), today),
            "3 oy" => (new DateTime(today.Year, today.Month, 1).AddMonths(-2), today),
            "6 oy" => (new DateTime(today.Year, today.Month, 1).AddMonths(-5), today),
            "Yil" => (new DateTime(today.Year, 1, 1), today),
            "Barcha vaqt" => (_allExpenses.Count == 0 ? today : _allExpenses.Min(x => x.ExpenseDate.Date), today),
            "Maxsus" => (ExpenseChartFromBox.SelectedDate?.Date ?? new DateTime(today.Year, today.Month, 1),
                         ExpenseChartToBox.SelectedDate?.Date ?? today),
            _ => (new DateTime(today.Year, today.Month, 1), today)
        };
    }

    private void RefreshExpenseAnalytics()
    {
        if (_db is null || ExpenseCategoryChartPanel is null) return;
        var (from, to) = GetExpenseChartRange();
        if (from > to)
        {
            ShowChartMessage(ExpenseCategoryChartPanel, "Davr sanalarini tekshiring.");
            ShowChartMessage(ExpenseMonthlyChartPanel, "Davr sanalarini tekshiring.");
            ShowChartMessage(ExpenseDailyChartPanel, "Davr sanalarini tekshiring.");
            return;
        }

        ExpenseCategoryChartSubtitle.Text = $"{from:dd.MM.yyyy} — {to:dd.MM.yyyy}";
        var selectedExpenses = _db.GetExpenses(from, to);
        RenderExpenseCategoryDonut(selectedExpenses);
        RenderExpenseMonthlyBars();
        RenderExpenseDailyLine(selectedExpenses, from, to);
    }

    private static void ShowChartMessage(Panel target, string message)
    {
        target.Children.Clear();
        target.Children.Add(new TextBlock
        {
            Text = message,
            Foreground = ThemeService.GetBrush("Theme.TextSecondary"),
            FontSize = 11,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(8)
        });
    }

    private void RenderExpenseCategoryDonut(IReadOnlyCollection<Expense> expenses)
    {
        ExpenseCategoryChartPanel.Children.Clear();
        var groups = expenses
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Category) ? "Kategoriyasiz" : x.Category)
            .Select(g => (Name: g.Key, Amount: g.Sum(x => x.Amount)))
            .OrderByDescending(x => x.Amount)
            .ToList();

        var total = groups.Sum(x => x.Amount);
        if (total <= 0)
        {
            ShowChartMessage(ExpenseCategoryChartPanel, "Tanlangan davrda xarajat yo'q.");
            return;
        }

        if (groups.Count > 7)
        {
            var rest = groups.Skip(6).Sum(x => x.Amount);
            groups = groups.Take(6).Append(("Boshqa", rest)).ToList();
        }

        var layout = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        const double size = 158;
        const double radius = 76;
        var donut = new Grid
        {
            Width = size,
            Height = size,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var canvas = new Canvas { Width = size, Height = size };
        var center = new Point(size / 2, size / 2);
        var angle = -90d;
        for (var i = 0; i < groups.Count; i++)
        {
            var sweep = groups[i].Amount / (double)total * 360d;
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ExpenseChartColors[i % ExpenseChartColors.Length])!);
            if (sweep >= 359.99)
            {
                canvas.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = radius * 2,
                    Height = radius * 2,
                    Fill = brush,
                    Stroke = ThemeService.GetBrush("Theme.ChartGrid"),
                    StrokeThickness = 2
                });
                Canvas.SetLeft(canvas.Children[^1], center.X - radius);
                Canvas.SetTop(canvas.Children[^1], center.Y - radius);
            }
            else
            {
                var start = PointOnCircle(center, radius, angle);
                var end = PointOnCircle(center, radius, angle + sweep);
                var figure = new PathFigure { StartPoint = center, IsClosed = true };
                figure.Segments.Add(new LineSegment(start, true));
                figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true));
                figure.Segments.Add(new LineSegment(center, true));
                var geometry = new PathGeometry();
                geometry.Figures.Add(figure);
                canvas.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = geometry,
                    Fill = brush,
                    Stroke = ThemeService.GetBrush("Theme.ChartGrid"),
                    StrokeThickness = 2
                });
            }
            angle += sweep;
        }
        donut.Children.Add(canvas);
        donut.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 91,
            Height = 91,
            Fill = ThemeService.GetBrush("Theme.ChartGrid"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        donut.Children.Add(new StackPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "JAMI", Foreground = ThemeService.GetBrush("Theme.TextSecondary"), FontSize = 9, HorizontalAlignment = System.Windows.HorizontalAlignment.Center },
                new TextBlock { Text = FormatCompactMoney(total), Foreground = ThemeService.GetBrush("Theme.TextPrimary"), FontSize = 12, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 88 },
                new TextBlock { Text = "so'm", Foreground = ThemeService.GetBrush("Theme.TextSecondary"), FontSize = 8, HorizontalAlignment = System.Windows.HorizontalAlignment.Center }
            }
        });
        donut.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(260)));
        Grid.SetColumn(donut, 0);
        layout.Children.Add(donut);

        var legend = new StackPanel { Margin = new Thickness(6, 6, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < groups.Count; i++)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ExpenseChartColors[i % ExpenseChartColors.Length])!),
                VerticalAlignment = VerticalAlignment.Center
            });
            var labels = new StackPanel { Margin = new Thickness(4, 0, 0, 0) };
            labels.Children.Add(new TextBlock { Text = groups[i].Name, Foreground = ThemeService.GetBrush("Theme.TextPrimary"), FontSize = 9, TextTrimming = TextTrimming.CharacterEllipsis });
            labels.Children.Add(new TextBlock { Text = $"{Money.Format(groups[i].Amount)} · {groups[i].Amount * 100d / total:0.#}%", Foreground = ThemeService.GetBrush("Theme.TextSecondary"), FontSize = 8, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(labels, 1);
            row.Children.Add(labels);
            legend.Children.Add(row);
        }
        Grid.SetColumn(legend, 1);
        layout.Children.Add(legend);
        ExpenseCategoryChartPanel.Children.Add(layout);
    }

    private static Point PointOnCircle(Point center, double radius, double angleDegrees)
    {
        var angle = angleDegrees * Math.PI / 180d;
        return new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
    }

    private void RenderExpenseMonthlyBars()
    {
        ExpenseMonthlyChartPanel.Children.Clear();
        var today = DateTime.Today;
        var firstMonth = new DateTime(today.Year, today.Month, 1).AddMonths(-5);
        var lastMonth = new DateTime(today.Year, today.Month, 1);
        var expenses = _db.GetExpenses(firstMonth, today);
        var grouped = expenses.GroupBy(x => new DateTime(x.ExpenseDate.Year, x.ExpenseDate.Month, 1))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        var values = Enumerable.Range(0, 6)
            .Select(i => firstMonth.AddMonths(i))
            .Select(date => (Date: date, Amount: grouped.TryGetValue(date, out var amount) ? amount : 0L))
            .ToList();
        if (values.All(x => x.Amount <= 0))
        {
            ShowChartMessage(ExpenseMonthlyChartPanel, "So'nggi 6 oyda xarajat yo'q.");
            return;
        }

        var maximum = Math.Max(1L, values.Max(x => x.Amount));
        var chart = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var item in values)
        {
            var column = new Grid { Margin = new Thickness(2, 0, 2, 0) };
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            column.Children.Add(new TextBlock
            {
                Text = FormatCompactMoney(item.Amount),
                Foreground = ThemeService.GetBrush("Theme.Success"),
                FontSize = 8,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            var barHost = new Grid { VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(0, 3, 0, 5) };
            var bar = new Border
            {
                Width = 24,
                Height = Math.Max(2, item.Amount / (double)maximum * 124),
                MaxHeight = 124,
                Background = ThemeService.GetBrush("Theme.Accent"),
                CornerRadius = new CornerRadius(5, 5, 2, 2),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = item.Amount <= 0 ? 0.28 : 1
            };
            var targetHeight = bar.Height;
            bar.Height = 0;
            barHost.Children.Add(bar);
            bar.BeginAnimation(FrameworkElement.HeightProperty, new System.Windows.Media.Animation.DoubleAnimation(0, targetHeight, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            });
            Grid.SetRow(barHost, 1);
            column.Children.Add(barHost);
            var monthName = item.Date.ToString("MMM", CultureInfo.GetCultureInfo("uz-Latn-UZ"));
            column.Children.Add(new TextBlock
            {
                Text = monthName,
                Foreground = ThemeService.GetBrush("Theme.TextSecondary"),
                FontSize = 8,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(column.Children[^1], 2);
            chart.Children.Add(column);
        }
        ExpenseMonthlyChartPanel.Children.Add(chart);
    }

    private void RenderExpenseDailyLine(IReadOnlyCollection<Expense> selectedExpenses, DateTime from, DateTime to)
    {
        ExpenseDailyChartPanel.Children.Clear();
        var chartEnd = to.Date > DateTime.Today ? DateTime.Today : to.Date;
        var chartStart = from.Date;
        if ((chartEnd - chartStart).TotalDays > 30) chartStart = chartEnd.AddDays(-30);
        if (chartStart > chartEnd || selectedExpenses.Count == 0)
        {
            ExpenseDailyChartSubtitle.Text = "Tanlangan davr";
            ShowChartMessage(ExpenseDailyChartPanel, "Tanlangan davrda xarajat yo'q.");
            return;
        }

        var dailyTotals = selectedExpenses
            .Where(x => x.ExpenseDate.Date >= chartStart && x.ExpenseDate.Date <= chartEnd)
            .GroupBy(x => x.ExpenseDate.Date)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        if (dailyTotals.Count == 0)
        {
            ExpenseDailyChartSubtitle.Text = $"So'nggi davr · {chartStart:dd.MM} — {chartEnd:dd.MM}";
            ShowChartMessage(ExpenseDailyChartPanel, "Bu kunlarda xarajat qayd etilmagan.");
            return;
        }
        var dayCount = (chartEnd - chartStart).Days + 1;
        var values = Enumerable.Range(0, dayCount)
            .Select(i => chartStart.AddDays(i))
            .Select(date => (Date: date, Amount: dailyTotals.TryGetValue(date, out var amount) ? amount : 0L))
            .ToList();
        var maximum = Math.Max(1d, values.Max(x => x.Amount));
        ExpenseDailyChartSubtitle.Text = chartStart == from.Date && chartEnd == to.Date
            ? $"{chartStart:dd.MM} — {chartEnd:dd.MM}"
            : $"So'nggi {dayCount} kun · {chartStart:dd.MM} — {chartEnd:dd.MM}";

        const double width = 640;
        const double height = 190;
        const double left = 48;
        const double right = 14;
        const double top = 12;
        const double bottom = 32;
        var plotWidth = width - left - right;
        var plotHeight = height - top - bottom;
        var canvas = new Canvas { Width = width, Height = height, Background = Brushes.Transparent };
        for (var i = 0; i <= 3; i++)
        {
            var y = top + plotHeight * i / 3;
            canvas.Children.Add(new System.Windows.Shapes.Line
            {
                X1 = left,
                X2 = width - right,
                Y1 = y,
                Y2 = y,
                Stroke = ThemeService.GetBrush("Theme.ChartLine"),
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 2, 3 }
            });
            var labelValue = maximum * (3 - i) / 3;
            AddCanvasText(canvas, FormatCompactMoney((long)Math.Round(labelValue)), 1, y - 7, 42, 14, 8,
                ThemeService.GetBrush("Theme.TextSecondary"), TextAlignment.Right);
        }

        var points = new PointCollection();
        for (var i = 0; i < values.Count; i++)
        {
            var x = values.Count == 1 ? left + plotWidth / 2 : left + plotWidth * i / (values.Count - 1);
            var y = top + plotHeight - plotHeight * values[i].Amount / maximum;
            points.Add(new Point(x, y));
        }
        if (points.Count >= 2)
        {
            canvas.Children.Add(new System.Windows.Shapes.Polyline
            {
                Points = points,
                Stroke = ThemeService.GetBrush("Theme.ChartBlue"),
                StrokeThickness = 2.5,
                StrokeLineJoin = PenLineJoin.Round
            });
        }
        for (var i = 0; i < points.Count; i++)
        {
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 5,
                Height = 5,
                Fill = ThemeService.GetBrush("Theme.ChartBlueFill"),
                Stroke = ThemeService.GetBrush("Theme.Accent"),
                StrokeThickness = 1
            };
            Canvas.SetLeft(dot, points[i].X - 2.5);
            Canvas.SetTop(dot, points[i].Y - 2.5);
            canvas.Children.Add(dot);
        }

        var labelCount = Math.Min(6, values.Count);
        for (var i = 0; i < labelCount; i++)
        {
            var index = labelCount == 1 ? 0 : (int)Math.Round(i * (values.Count - 1d) / (labelCount - 1));
            var x = values.Count == 1 ? left + plotWidth / 2 : left + plotWidth * index / (values.Count - 1);
            AddCanvasText(canvas, values[index].Date.ToString("dd.MM"), x - 24, height - bottom + 7, 48, 16, 8,
                ThemeService.GetBrush("Theme.TextSecondary"), TextAlignment.Center);
        }

        var viewbox = new Viewbox { Stretch = Stretch.Uniform, HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        viewbox.Child = canvas;
        viewbox.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(260)));
        ExpenseDailyChartPanel.Children.Add(viewbox);
    }

    private static void AddCanvasText(Canvas canvas, string text, double left, double top, double width, double height, double fontSize, Brush foreground, TextAlignment alignment)
    {
        var block = new TextBlock
        {
            Text = text,
            Width = width,
            Height = height,
            FontSize = fontSize,
            Foreground = foreground,
            TextAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Canvas.SetLeft(block, left);
        Canvas.SetTop(block, top);
        canvas.Children.Add(block);
    }

    private static string FormatCompactMoney(long amount)
    {
        if (amount >= 1_000_000_000) return $"{amount / 1_000_000_000d:0.#} mlrd";
        if (amount >= 1_000_000) return $"{amount / 1_000_000d:0.#} mln";
        if (amount >= 1_000) return $"{amount / 1_000d:0.#} ming";
        return amount.ToString(CultureInfo.InvariantCulture);
    }

    private void GenerateReport_Click(object sender, RoutedEventArgs e)
    {
        if (ReportFromBox.SelectedDate is DateTime from && ReportToBox.SelectedDate is DateTime to && from > to)
        { Warn("Hisobot boshlanish sanasi tugash sanasidan keyin bo'lmasin."); return; }
        var expenses = _db.GetExpenses(ReportFromBox.SelectedDate, ReportToBox.SelectedDate);
        ReportExpensesGrid.ItemsSource = expenses;
        ReportSummaryText.Text = $"Jami {expenses.Count} ta operatsiya · {Money.Format(expenses.Sum(x => x.Amount))}";
        StatusText.Text = "Xarajatlar hisoboti yangilandi.";
    }

    private void PrintReport_Click(object sender, RoutedEventArgs e)
    {
        if (ReportFromBox.SelectedDate is DateTime from && ReportToBox.SelectedDate is DateTime to && from > to)
        { Warn("Hisobot boshlanish sanasi tugash sanasidan keyin bo'lmasin."); return; }
        var expenses = _db.GetExpenses(ReportFromBox.SelectedDate, ReportToBox.SelectedDate);
        var doc = new FlowDocument { PagePadding = new Thickness(45), ColumnWidth = double.PositiveInfinity, FontFamily = new FontFamily("Segoe UI") };
        doc.Blocks.Add(new Paragraph(new Run("Moliyaviy Ko‘makchi — Xarajatlar hisoboti")) { FontSize = 20, FontWeight = FontWeights.Bold });
        doc.Blocks.Add(new Paragraph(new Run($"Davr: {ReportFromBox.SelectedDate:dd.MM.yyyy} — {ReportToBox.SelectedDate:dd.MM.yyyy}")));
        doc.Blocks.Add(new Paragraph(new Run($"Jami xarajat: {Money.Format(expenses.Sum(x => x.Amount))}")) { FontSize = 14, FontWeight = FontWeights.Bold });
        var table = new Table(); foreach (var w in new[] { 85d, 100d, 100d, 95d, 185d, 100d }) table.Columns.Add(new TableColumn { Width = new GridLength(w) });
        var group = new TableRowGroup(); var header = new TableRow(); foreach (var t in new[] { "Sana", "Kategoriya", "Hisob", "To'lov", "Izoh", "Summa" }) header.Cells.Add(new TableCell(new Paragraph(new Run(t))) { FontWeight = FontWeights.Bold }); group.Rows.Add(header);
        foreach (var x in expenses) { var row = new TableRow(); foreach (var t in new[] { x.ExpenseDate.ToString("dd.MM.yyyy"), x.Category, x.AccountName, x.PaymentMethod, x.Note, x.Amount.ToString("N0", CultureInfo.GetCultureInfo("uz-Latn-UZ")) }) row.Cells.Add(new TableCell(new Paragraph(new Run(t)))); group.Rows.Add(row); }
        table.RowGroups.Add(group); doc.Blocks.Add(table);
        doc.Blocks.Add(new Paragraph(new Run("Kategoriyalar bo'yicha jami")) { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 6) });
        foreach (var category in expenses.GroupBy(x => x.Category).Select(g => new { Name = g.Key, Amount = g.Sum(x => x.Amount) }).OrderByDescending(x => x.Amount))
            doc.Blocks.Add(new Paragraph(new Run($"{category.Name}: {Money.Format(category.Amount)}")) { Margin = new Thickness(0, 1, 0, 1) });
        doc.Blocks.Add(new Paragraph(new Run("Hisoblar va kartalar")) { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 6) });
        var pdfAccounts = _db.GetAccounts(true);
        foreach (var account in pdfAccounts)
            doc.Blocks.Add(new Paragraph(new Run($"{account.Name} ({account.Kind}): {Money.Format(account.Balance)}")) { Margin = new Thickness(0, 1, 0, 1) });
        doc.Blocks.Add(new Paragraph(new Run($"Barcha hisoblar jami: {Money.Format(pdfAccounts.Where(x => x.IsActive).Sum(x => x.Balance))}")) { FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
        doc.Blocks.Add(new Paragraph(new Run("Joriy oy budjetlari")) { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 6) });
        foreach (var budget in _db.GetBudgets(DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture)))
            doc.Blocks.Add(new Paragraph(new Run($"{budget.CategoryName}: {Money.Format(budget.SpentAmount)} / {Money.Format(budget.LimitAmount)} ({budget.PercentUsed}%) — ogohlantirish {budget.AlertPercent}%")) { Margin = new Thickness(0, 1, 0, 1) });
        doc.Blocks.Add(new Paragraph(new Run("Olingan va berilgan qarzlar")) { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 6) });
        foreach (var debt in _db.GetDebts(false))
            doc.Blocks.Add(new Paragraph(new Run($"{debt.Direction}: {debt.Counterparty} — asosiy {Money.Format(debt.PrincipalOutstanding)}, foiz {Money.Format(debt.InterestOutstanding)}, jami {Money.Format(debt.TotalOutstanding)}")) { Margin = new Thickness(0, 1, 0, 1) });
        doc.Blocks.Add(new Paragraph(new Run("Bank kreditlari va mikroqarzlar")) { FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 6) });
        foreach (var loan in _db.GetLoans())
            doc.Blocks.Add(new Paragraph(new Run($"{loan.Name} ({loan.Lender}) — asosiy {Money.Format(loan.PrincipalOutstanding)}, foiz {Money.Format(loan.InterestOutstanding)}, keyingi to'lov {loan.NextPaymentDate:dd.MM.yyyy}")) { Margin = new Thickness(0, 1, 0, 1) });
        doc.Blocks.Add(new Paragraph(new Run("Izoh: kredit foizi va jadvali taxminiy hisob bo‘lishi mumkin. Bankning rasmiy shartnomasi ustuvor.")) { Margin = new Thickness(0, 14, 0, 0), FontStyle = FontStyles.Italic });
        var print = new System.Windows.Controls.PrintDialog(); if (print.ShowDialog() == true) print.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, "Moliyaviy Ko‘makchi hisoboti");
    }

    private void LoadAudit_Click(object sender, RoutedEventArgs e) => AuditGrid.ItemsSource = _db.GetAudit();

    private void OpenPlanning_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var window = new PlanningWindow(_db) { Owner = this };
            window.ShowDialog();
            RefreshAll();
        }
        catch (Exception ex) { Error("Rejalashtirish oynasi ochilmadi: " + ex.Message); }
    }

    private void SetDarkTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme(ThemeService.Dark);

    private void SetLightTheme_Click(object sender, RoutedEventArgs e) => ApplyTheme(ThemeService.Light);

    private void ApplyTheme(string theme)
    {
        try
        {
            var message = ThemeService.SetTheme(theme);
            ThemeStatusText.Text = message;
            // Shared mutable palette brushes update both XAML and code-generated controls immediately.
            StatusText.Text = ThemeService.IsLight ? "Kunduzgi rejim yoqildi." : "Tungi rejim yoqildi.";
        }
        catch (Exception ex)
        {
            Error("Interfeys mavzusi almashtirilmadi: " + ex.Message);
        }
    }

    private void ChangePin_Click(object sender, RoutedEventArgs e)
    {
        var pinService = ((App)System.Windows.Application.Current).PinService;
        var dialog = new PinChangeWindow(pinService) { Owner = this };
        if (dialog.ShowDialog() == true) StatusText.Text = "PIN-kod yangilandi.";
    }

    private void ExportRecoveryKey_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Tiklash kalitini eksport qilish", Filter = "Matn fayli (*.txt)|*.txt", FileName = "MyFinance-Recovery-Key.txt", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { _db.ExportRecoveryKey(dialog.FileName); MessageBox.Show("Tiklash kaliti saqlandi. Tiklash paketi ham alohida saqlanishi kerak:\n" + _db.RecoveryPackagePath, "Tayyor", MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void BackupNow_Click(object sender, RoutedEventArgs e) => RunBackup(true);
    private void OpenBackupFolder_Click(object sender, RoutedEventArgs e) { try { Process.Start(new ProcessStartInfo(_db.BackupFolder) { UseShellExecute = true }); } catch (Exception ex) { Error(ex.Message); } }

    private void ShowBackups_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Tiklash uchun shifrlangan zaxira tanlang", InitialDirectory = _db.BackupFolder, Filter = "MyFinance shifrlangan zaxirasi (*.mfbak)|*.mfbak", Multiselect = false };
        if (dialog.ShowDialog(this) != true) return;
        if (MessageBox.Show("Tanlangan zaxira hozirgi ma'lumotlar bazasini almashtiradi. Davom etishdan oldin joriy baza nusxasi olinadi. Davom etasizmi?", "Zaxiradan tiklash", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { _db.RestoreBackup(dialog.FileName); RefreshAll(); StatusText.Text = "Zaxira tiklandi. Joriy baza nusxasi ham saqlandi."; } catch (Exception ex) { Error(ex.Message); }
    }

    private void RunBackup(bool force)
    {
        try { var path = _db.EnsureDailyBackup(force); if (path is not null) StatusText.Text = "Zaxira yaratildi: " + Path.GetFileName(path); }
        catch (Exception ex) { StatusText.Text = "Zaxiralashda xatolik: " + ex.Message; }
    }

    private void GlobalSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _search = GlobalSearchBox.Text.Trim(); ApplyExpenseSearch();
        if (string.IsNullOrWhiteSpace(_search)) return;
        if (ExpensesGrid.Items.Count > 0) MainTabs.SelectedIndex = 3;
        else if (IncomeGrid.Items.Count > 0) MainTabs.SelectedIndex = 1;
        else if (AccountsGrid.Items.Count > 0 || AccountHistoryGrid.Items.Count > 0) MainTabs.SelectedIndex = 4;
        else if (CategoriesGrid.Items.Count > 0) MainTabs.SelectedIndex = 5;
        else if (BudgetsGrid.Items.Count > 0) MainTabs.SelectedIndex = 6;
        else if (SavingsGoalsGrid.Items.Count > 0) MainTabs.SelectedIndex = 2;
        else if (DebtsGrid.Items.Count > 0 || DebtPaymentsGrid.Items.Count > 0) MainTabs.SelectedIndex = 7;
        else if (LoansGrid.Items.Count > 0 || LoanPaymentsGrid.Items.Count > 0) MainTabs.SelectedIndex = 8;
        else if (RemindersGrid.Items.Count > 0) MainTabs.SelectedIndex = 9;
        else if (AuditGrid.Items.Count > 0) MainTabs.SelectedIndex = 10;
    }

    private void ApplyExpenseSearch()
    {
        foreach (var grid in new[] { ExpensesGrid, IncomeGrid, RecentTransactionsGrid, SavingsGoalsGrid, ReportExpensesGrid, AccountsGrid, CategoriesGrid, BudgetsGrid, DebtsGrid, LoansGrid, LoanScheduleGrid, RemindersGrid, AuditGrid, AccountHistoryGrid, DebtPaymentsGrid, LoanPaymentsGrid })
        {
            if (grid.ItemsSource is null) continue;
            grid.Items.Filter = item => MatchesSearch(item, _search);
        }
        ExpenseCountText.Text = $"Ko'rinayotgan: {ExpensesGrid.Items.Count} / jami {_allExpenses.Count}";
    }

    private static bool MatchesSearch(object? item, string query)
    {
        if (item is null) return false;
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (var property in item.GetType().GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
        {
            var value = property.GetValue(item)?.ToString();
            if (!string.IsNullOrEmpty(value) && value.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void WarnBudgetIfNeeded(string category)
    {
        var budgets = _db.GetBudgets(DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        foreach (var b in budgets.Where(x => x.CategoryName == "Umumiy" || x.CategoryName == category))
        {
            if (b.PercentUsed >= 100) MessageBox.Show($"{b.CategoryName} budjeti oshib ketdi: {b.PercentUsed}%.", "Budjet ogohlantirishi", MessageBoxButton.OK, MessageBoxImage.Warning);
            else if (b.PercentUsed >= b.AlertPercent) MessageBox.Show($"{b.CategoryName} budjeti {b.PercentUsed}% ishlatildi.", "Budjet ogohlantirishi", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OpenExpensesTab_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 3;
    private void NavigateToIncome_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 1;
    private void NavigateToSavings_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 2;
    private void NavigateToExpense_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 3;
    private void NavigateToBudgets_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 6;

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != MainTabs) return;

        StatusText.Text = "Bo'lim: " + (MainTabs.SelectedItem as TabItem)?.Header;
        AnimateEntrance(MainTabs.SelectedContent as UIElement, 9, 210);
    }

    private static void AnimateEntrance(UIElement? element, double verticalOffset, int durationMilliseconds)
    {
        if (element is null) return;

        var duration = TimeSpan.FromMilliseconds(durationMilliseconds);
        var easing = new System.Windows.Media.Animation.QuadraticEase
        {
            EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
        };
        var slide = new TranslateTransform(0, verticalOffset);

        element.RenderTransform = slide;
        element.Opacity = 0;
        element.BeginAnimation(UIElement.OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 1, duration)
            {
                EasingFunction = easing
            });
        slide.BeginAnimation(TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(verticalOffset, 0, duration)
            {
                EasingFunction = easing
            });
    }

    private void SetComboItems<T>(System.Windows.Controls.ComboBox box, IEnumerable<T> items, string displayMember)
    {
        // Keep the current model ID, but rebuild the display binding before assigning items.
        // This also refreshes the selection-box template used by our custom ComboBox style.
        var currentId = box.SelectedItem switch
        {
            Account a => a.Id,
            Category c => c.Id,
            Debt d => d.Id,
            Loan l => l.Id,
            SavingsGoal g => g.Id,
            _ => -1
        };
        var itemList = items.ToList();

        box.SelectedIndex = -1;
        box.ItemsSource = null;
        // Use explicit item templates so the collapsed selection and dropdown always show
        // the friendly field value rather than the model type name.
        box.DisplayMemberPath = string.Empty;
        box.ItemTemplate = (DataTemplate)FindResource(
            displayMember == nameof(Debt.Counterparty)
                ? "CounterpartyComboItemTemplate"
                : "NameComboItemTemplate");
        box.SelectedValuePath = nameof(Account.Id);
        System.Windows.Controls.TextSearch.SetTextPath(box, displayMember);
        box.ItemsSource = itemList;

        if (currentId > 0)
            box.SelectedValue = currentId;

        if (box.SelectedIndex < 0 && box.Items.Count > 0)
            box.SelectedIndex = 0;
    }

    private static string ParseReminderTime(string text)
    {
        if (!TimeSpan.TryParseExact(text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var time) || time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
            throw new ArgumentException("Eslatma vaqti HH:mm formatida bo'lsin (masalan 09:30).");
        return time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
    }

    private static bool TryAmount(string text, out long amount, bool allowZero = false)
    {
        var clean = text.Trim().Replace(" ", "", StringComparison.Ordinal).Replace("\u00A0", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal);
        return long.TryParse(clean, NumberStyles.Integer, CultureInfo.InvariantCulture, out amount) && (allowZero ? amount >= 0 : amount > 0);
    }
    private static bool TryDecimal(string text, out decimal value) => decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0;
    private static decimal ParseDecimal(string text) => TryDecimal(text, out var x) ? x : 0;
    private static int ParseInt(string text) => int.TryParse(text, out var x) ? x : 0;
    private static string SelectedText(System.Windows.Controls.ComboBox box) => box.SelectedItem is System.Windows.Controls.ComboBoxItem c
        ? Convert.ToString(c.Content, CultureInfo.InvariantCulture) ?? ""
        : Convert.ToString(box.SelectedItem, CultureInfo.InvariantCulture) ?? box.Text;
    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    private static void Warn(string message) => MessageBox.Show(message, "Moliyaviy Ko‘makchi", MessageBoxButton.OK, MessageBoxImage.Warning);
    private static void Error(string message) => MessageBox.Show(message, "Moliyaviy Ko‘makchi — xatolik", MessageBoxButton.OK, MessageBoxImage.Error);
}
