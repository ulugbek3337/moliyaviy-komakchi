using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MyFinance.Models;
using MyFinance.Services;

namespace MyFinance;

public partial class PlanningWindow : Window
{
    private readonly DatabaseService _db;
    private List<BankImportRow> _csvRows = new();
    private string? _csvPath;
    private int? _editingRecurringId;

    public PlanningWindow(DatabaseService database)
    {
        InitializeComponent();
        _db = database;
        RecurringNextDateBox.SelectedDate = DateTime.Today;
        ForecastHorizonBox.SelectedIndex = 1;
        RefreshLookups();
        RefreshRecurring();
        RefreshRules();
        RefreshForecast_Click(this, new RoutedEventArgs());
    }

    private void RefreshLookups()
    {
        var accounts = _db.GetAccounts();
        RecurringAccountBox.ItemsSource = accounts;
        if (accounts.Count > 0) RecurringAccountBox.SelectedIndex = 0;
        var categories = _db.GetCategories();
        RuleCategoryBox.ItemsSource = categories;
        if (categories.Count > 0) RuleCategoryBox.SelectedIndex = 0;
    }

    private void RefreshRecurring() => RecurringGrid.ItemsSource = _db.GetRecurringTransactions();
    private void RefreshRules() => RulesGrid.ItemsSource = _db.GetCategoryRules();

    private void SaveRecurring_Click(object sender, RoutedEventArgs e)
    {
        if (!TryAmount(RecurringAmountBox.Text, out var amount) || amount <= 0)
        { Warn("Takroriy reja summasini to‘g‘ri kiriting."); return; }
        if (RecurringAccountBox.SelectedItem is not Account account)
        { Warn("Faol hisobni tanlang."); return; }
        if (!int.TryParse(RecurringIntervalBox.Text.Trim(), out var interval) || interval < 1 || interval > 365)
        { Warn("Takrorlanish soni 1 dan 365 gacha bo‘lishi kerak."); return; }
        var title = RecurringTitleBox.Text.Trim();
        var category = RecurringCategoryBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(category))
        { Warn("Reja nomi va kategoriya/manbasini kiriting."); return; }
        var kind = SelectedContent(RecurringKindBox);
        var unit = SelectedContent(RecurringFrequencyBox);
        var payment = SelectedContent(RecurringPaymentBox);
        var nextDate = RecurringNextDateBox.SelectedDate ?? DateTime.Today;
        try
        {
            if (_editingRecurringId is int id)
            {
                _db.UpdateRecurringTransaction(id, kind, title, amount, category, payment, account.Id, unit, interval, nextDate, RecurringEndDateBox.SelectedDate);
                PlanningStatusText.Text = "Takroriy reja yangilandi.";
            }
            else
            {
                _db.AddRecurringTransaction(kind, title, amount, category, payment, account.Id, unit, interval, nextDate, RecurringEndDateBox.SelectedDate);
                PlanningStatusText.Text = "Takroriy reja yaratildi.";
            }
            ClearRecurringForm(); RefreshRecurring(); RefreshForecast_Click(this, new RoutedEventArgs());
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void EditRecurring_Click(object sender, RoutedEventArgs e)
    {
        if (RecurringGrid.SelectedItem is not RecurringTransaction item)
        { Warn("Tahrirlash uchun rejani tanlang."); return; }
        _editingRecurringId = item.Id;
        RecurringKindBox.SelectedIndex = item.Kind == "Daromad" ? 1 : 0;
        RecurringTitleBox.Text = item.Title;
        RecurringAmountBox.Text = item.Amount.ToString(CultureInfo.InvariantCulture);
        RecurringCategoryBox.Text = item.CategoryOrSource;
        RecurringAccountBox.SelectedValue = item.AccountId;
        RecurringPaymentBox.SelectedIndex = Math.Max(0, Enumerable.Range(0, RecurringPaymentBox.Items.Count)
            .FirstOrDefault(i => SelectedContentAt(RecurringPaymentBox, i) == item.PaymentMethod));
        RecurringFrequencyBox.SelectedIndex = item.FrequencyUnit switch { "Kun" => 0, "Hafta" => 1, "Oy" => 2, "Yil" => 3, _ => 2 };
        RecurringIntervalBox.Text = item.FrequencyInterval.ToString(CultureInfo.InvariantCulture);
        RecurringNextDateBox.SelectedDate = item.NextDueDate;
        RecurringEndDateBox.SelectedDate = item.EndDate;
        SaveRecurringButton.Content = "O‘zgarishni saqlash";
        PlanningStatusText.Text = "Reja tahrirlash rejimida. Saqlashdan oldin qiymatlarni tekshiring.";
    }

    private void ToggleRecurring_Click(object sender, RoutedEventArgs e)
    {
        if (RecurringGrid.SelectedItem is not RecurringTransaction item)
        { Warn("Faolligini o‘zgartirish uchun rejani tanlang."); return; }
        try { _db.SetRecurringTransactionActive(item.Id, !item.IsActive); RefreshRecurring(); RefreshForecast_Click(this, new RoutedEventArgs()); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void PostRecurring_Click(object sender, RoutedEventArgs e)
    {
        if (RecurringGrid.SelectedItem is not RecurringTransaction item)
        { Warn("Tasdiqlash uchun rejani tanlang."); return; }
        if (item.NextDueDate.Date > DateTime.Today)
        { Warn($"To‘lov sanasi hali kelmagan: {item.NextDueDate:dd.MM.yyyy}."); return; }
        var answer = MessageBox.Show(this,
            $"Quyidagi yozuvni moliyaviy hisobingizga kiritasizmi?\n\n{item.Title}\n{item.Kind}\n{Money.Format(item.Amount)}\nHisob: {item.AccountName}\nSana: {item.NextDueDate:dd.MM.yyyy}\n\nTasdiqlangandan keyin hisob balansi o‘zgaradi.",
            "Takroriy to‘lovni tasdiqlash", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            PlanningStatusText.Text = _db.PostRecurringTransaction(item.Id);
            RefreshRecurring(); RefreshForecast_Click(this, new RoutedEventArgs());
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ClearRecurring_Click(object sender, RoutedEventArgs e) => ClearRecurringForm();

    private void ClearRecurringForm()
    {
        _editingRecurringId = null;
        RecurringKindBox.SelectedIndex = 0; RecurringTitleBox.Clear(); RecurringAmountBox.Clear(); RecurringCategoryBox.Clear();
        RecurringPaymentBox.SelectedIndex = 0; RecurringFrequencyBox.SelectedIndex = 2; RecurringIntervalBox.Text = "1";
        RecurringNextDateBox.SelectedDate = DateTime.Today; RecurringEndDateBox.SelectedDate = null;
        if (RecurringAccountBox.Items.Count > 0) RecurringAccountBox.SelectedIndex = 0;
        SaveRecurringButton.Content = "Rejani saqlash";
    }

    private void RefreshForecast_Click(object sender, RoutedEventArgs e)
    {
        var days = ForecastHorizonBox.SelectedItem is ComboBoxItem item && int.TryParse(Convert.ToString(item.Tag, CultureInfo.InvariantCulture), out var parsed) ? parsed : 90;
        try
        {
            var forecast = _db.GetCashflowForecast(days);
            ForecastStartText.Text = Money.Format(forecast.StartingBalance);
            ForecastEndText.Text = Money.Format(forecast.ProjectedBalance);
            ForecastLowestText.Text = Money.Format(forecast.LowestBalance);
            ForecastLowestDateText.Text = forecast.LowestBalanceDate?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "—";
            ForecastEndText.Foreground = forecast.ProjectedBalance < 0 ? ThemeService.GetBrush("Theme.Danger") : ThemeService.GetBrush("Theme.Success");
            ForecastLowestText.Foreground = forecast.LowestBalance < 0 ? ThemeService.GetBrush("Theme.Danger") : ThemeService.GetBrush("Theme.TextPrimary");
            ForecastGrid.ItemsSource = forecast.Entries;
            ForecastNoteText.Text = forecast.Entries.Count == 0
                ? "Tanlangan davrda rejalashtirilgan to‘lov yoki kredit jadvali topilmadi. To‘liq prognoz uchun takroriy rejalarni kiriting."
                : forecast.LowestBalance < 0
                    ? "Diqqat: prognoz davrida umumiy balans manfiy bo‘lishi mumkin. Rejalarni tekshiring yoki xarajatlarni qayta rejalashtiring."
                    : $"{forecast.FromDate:dd.MM.yyyy} — {forecast.ToDate:dd.MM.yyyy}. Prognoz takroriy rejalar va kredit jadvaliga asoslangan; kutilmagan xarajatlar kiritilmagan.";
            PlanningStatusText.Text = "Pul oqimi prognozi yangilandi.";
        }
        catch (Exception ex) { Error("Prognoz hisoblanmadi: " + ex.Message); }
    }

    private void ChooseCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Bank CSV ko‘chirmasini tanlang", Filter = "CSV fayllar (*.csv)|*.csv|Barcha fayllar (*.*)|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _csvPath = dialog.FileName;
            _csvRows = BankCsvParser.Parse(_csvPath, _db.GetAccounts(), _db.GetCategories(), _db.GetCategoryRules());
            CsvPathText.Text = Path.GetFileName(_csvPath);
            CsvPreviewGrid.ItemsSource = _csvRows;
            var valid = _csvRows.Count(x => x.IsValid && !x.IsDuplicate);
            var invalid = _csvRows.Count(x => !x.IsValid);
            var duplicate = _csvRows.Count(x => x.IsDuplicate);
            var rowsWithoutBankId = _csvRows.Count(x => x.IsValid && string.IsNullOrWhiteSpace(x.ExternalReference));
            CsvSummaryText.Text = $"Jami: {_csvRows.Count} · Importga tayyor: {valid} · Xato: {invalid} · Bank ID takrori: {duplicate}. Importdan oldin qatorlarni ko‘rib chiqing."
                + (rowsWithoutBankId > 0 ? $" {rowsWithoutBankId} qatorida bank operatsiya ID yo‘q; qayta importni aynan shu fayl tartibida bajaring." : "");
            PlanningStatusText.Text = "CSV preview tayyor. Hali hech qanday moliyaviy yozuv saqlanmadi.";
        }
        catch (Exception ex) { Error("CSV o‘qilmadi: " + ex.Message); }
    }

    private void ImportCsv_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_csvPath) || _csvRows.Count == 0)
        { Warn("Avval CSV faylni tanlab, preview oling."); return; }
        var ready = _csvRows.Count(x => x.IsValid && !x.IsDuplicate);
        if (ready == 0) { Warn("Importga tayyor qator yo‘q. Xatolarni tekshiring."); return; }
        var answer = MessageBox.Show(this,
            $"{ready} ta qator import qilinadi. Yagona mosligi topilgan mavjud yozuvlar bank bilan tasdiqlanadi; bir nechta mos yozuv topilsa, dublikat yaratmaslik uchun qator o'tkaziladi. Yangi yozuvlar tegishli hisob balansiga ta'sir qiladi.\n\nDavom etasizmi?",
            "Bank importini tasdiqlash", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            var result = _db.ImportBankTransactions(_csvRows, _csvPath);
            CsvSummaryText.Text = $"Import tugadi. Yangi yozuv: {result.Added} · Moslandi/tasdiqlandi: {result.MatchedAndReconciled} · Takror: {result.DuplicatesSkipped} · Noaniq moslik sabab o'tkazildi: {result.AmbiguousSkipped} · Noto‘g‘ri qator: {result.InvalidSkipped}.";
            PlanningStatusText.Text = "Bank CSV import muvaffaqiyatli yakunlandi.";
            // Preserve the preview, but mark that this file has already been processed.
            CsvPreviewGrid.ItemsSource = null; CsvPreviewGrid.ItemsSource = _csvRows;
        }
        catch (Exception ex) { Error("Import bajarilmadi. O‘zgarishlar tranzaksiya doirasida bekor qilindi: " + ex.Message); }
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Tranzaksiyalarni CSV formatida eksport qilish",
            Filter = "CSV fayl (*.csv)|*.csv",
            FileName = $"Moliyaviy-Komakchi-tranzaksiyalar-{DateTime.Today:yyyy-MM-dd}.csv",
            AddExtension = true,
            DefaultExt = ".csv",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _db.ExportTransactionsCsv(dialog.FileName);
            PlanningStatusText.Text = "Tranzaksiyalar CSV fayliga eksport qilindi.";
            MessageBox.Show(this, "Eksport yakunlandi. CSV fayli Excel dasturida ochilishi mumkin.", "CSV eksport", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Error("CSV eksport bajarilmadi: " + ex.Message); }
    }

    private void ClearCsv_Click(object sender, RoutedEventArgs e)
    {
        _csvPath = null; _csvRows.Clear(); CsvPreviewGrid.ItemsSource = null;
        CsvPathText.Text = "Hali fayl tanlanmagan"; CsvSummaryText.Text = "Preview tozalandi. Bazadagi yozuvlar o‘zgarmadi.";
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        if (RuleCategoryBox.SelectedItem is not Category category)
        { Warn("Kategoriya tanlang."); return; }
        if (!int.TryParse(RulePriorityBox.Text.Trim(), out var priority))
        { Warn("Ustuvorlik sonini kiriting."); return; }
        try
        {
            _db.AddCategoryRule(RuleMatchBox.Text, SelectedContent(RuleModeBox), category.Id, priority);
            RuleMatchBox.Clear(); RulePriorityBox.Text = "100"; RefreshRules();
            PlanningStatusText.Text = "Kategoriya qoidasi saqlandi. U keyingi CSV importlarda ishlaydi.";
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ToggleRule_Click(object sender, RoutedEventArgs e)
    {
        if (RulesGrid.SelectedItem is not CategoryRule rule)
        { Warn("Faolligini o‘zgartirish uchun qoidani tanlang."); return; }
        try { _db.SetCategoryRuleActive(rule.Id, !rule.IsActive); RefreshRules(); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static string SelectedContent(ComboBox box) => box.SelectedItem is ComboBoxItem item ? Convert.ToString(item.Content, CultureInfo.InvariantCulture) ?? "" : "";
    private static string SelectedContentAt(ComboBox box, int index) => box.Items[index] is ComboBoxItem item ? Convert.ToString(item.Content, CultureInfo.InvariantCulture) ?? "" : "";

    private static bool TryAmount(string text, out long amount)
    {
        var normalized = (text ?? "").Trim().Replace(" ", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal).Replace("‘", "", StringComparison.Ordinal);
        return long.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out amount) && amount > 0;
    }

    private static void Warn(string message) => MessageBox.Show(message, "Moliyaviy Ko‘makchi", MessageBoxButton.OK, MessageBoxImage.Warning);
    private static void Error(string message) => MessageBox.Show(message, "Moliyaviy Ko‘makchi — xatolik", MessageBoxButton.OK, MessageBoxImage.Error);
}
