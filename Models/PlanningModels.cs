using System.Globalization;

namespace MyFinance.Models;

public sealed class RecurringTransaction
{
    public int Id { get; set; }
    public string Kind { get; set; } = "Xarajat";
    public string Title { get; set; } = "";
    public long Amount { get; set; }
    public string CategoryOrSource { get; set; } = "Boshqa";
    public string PaymentMethod { get; set; } = "Bank kartasi";
    public int AccountId { get; set; }
    public string AccountName { get; set; } = "";
    public string FrequencyUnit { get; set; } = "Oy";
    public int FrequencyInterval { get; set; } = 1;
    public int AnchorDay { get; set; } = 1;
    public DateTime NextDueDate { get; set; }
    public DateTime? EndDate { get; set; }
    public bool IsActive { get; set; }
    public string FrequencyDisplay => FrequencyInterval == 1 ? $"Har {FrequencyUnit.ToLowerInvariant()}" : $"Har {FrequencyInterval} {FrequencyUnit.ToLowerInvariant()}";
    public string StatusDisplay => !IsActive ? "To‘xtatilgan" : NextDueDate.Date < DateTime.Today ? "Muddati o‘tgan" : NextDueDate.Date == DateTime.Today ? "Bugun" : "Rejada";
    public string AmountDisplay => Money.Format(Amount);
}

public sealed class CashflowForecastEntry
{
    public DateTime Date { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "Xarajat";
    public long Amount { get; set; }
    public long BalanceAfter { get; set; }
    public string Source { get; set; } = "";
    public string AmountDisplay => (Amount >= 0 ? "+" : "−") + Money.Format(Math.Abs(Amount));
    public string BalanceDisplay => Money.Format(BalanceAfter);
}

public sealed class CashflowForecastSummary
{
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public long StartingBalance { get; set; }
    public long ProjectedBalance { get; set; }
    public long LowestBalance { get; set; }
    public DateTime? LowestBalanceDate { get; set; }
    public List<CashflowForecastEntry> Entries { get; set; } = new();
}

public sealed class CategoryRule
{
    public int Id { get; set; }
    public string MatchText { get; set; } = "";
    public string MatchMode { get; set; } = "Tarkibida";
    public string CategoryName { get; set; } = "";
    public int Priority { get; set; }
    public bool IsActive { get; set; }
    public string StatusDisplay => IsActive ? "Faol" : "O‘chiq";
}

public sealed class BankImportRow
{
    public int RowNumber { get; set; }
    public DateTime TransactionDate { get; set; }
    public string Kind { get; set; } = "Xarajat";
    public long Amount { get; set; }
    public int AccountId { get; set; }
    public string AccountName { get; set; } = "";
    public string CategoryOrSource { get; set; } = "Boshqa";
    public string PaymentMethod { get; set; } = "Bank import";
    public string Description { get; set; } = "";
    public string ExternalReference { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public bool IsValid { get; set; }
    public bool IsDuplicate { get; set; }
    public string ValidationMessage { get; set; } = "";
    public string AmountDisplay => (Kind == "Daromad" ? "+" : "−") + Money.Format(Amount);
    public string StatusDisplay => !IsValid ? "Xato" : IsDuplicate ? "Takror" : "Importga tayyor";
}

public sealed class BankImportResult
{
    public int Added { get; set; }
    public int MatchedAndReconciled { get; set; }
    public int DuplicatesSkipped { get; set; }
    public int AmbiguousSkipped { get; set; }
    public int InvalidSkipped { get; set; }
}
