using System.Globalization;

namespace MyFinance.Models;

public static class Money
{
    public static string Format(long amount) => $"{amount.ToString("#,0", CultureInfo.GetCultureInfo("uz-Latn-UZ"))} so'm";
}

public sealed class Expense
{
    public int Id { get; set; }
    public long Amount { get; set; }
    public string Category { get; set; } = "Boshqa";
    public string PaymentMethod { get; set; } = "Naqd pul";
    public int AccountId { get; set; }
    public string AccountName { get; set; } = "";
    public DateTime ExpenseDate { get; set; }
    public string Note { get; set; } = "";
    public bool AffectsBalance { get; set; } = true;
    public bool IsSystemGenerated { get; set; }
    public string AmountDisplay => Money.Format(Amount);
}


public sealed class Income
{
    public int Id { get; set; }
    public long Amount { get; set; }
    public string Source { get; set; } = "Ish haqi";
    public int AccountId { get; set; }
    public string AccountName { get; set; } = "";
    public DateTime IncomeDate { get; set; }
    public string Note { get; set; } = "";
    public string AmountDisplay => "+" + Money.Format(Amount);
}

public sealed class SavingsGoal
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public long TargetAmount { get; set; }
    public long SavedAmount { get; set; }
    public DateTime? TargetDate { get; set; }
    public string Icon { get; set; } = "✦";
    public string Color { get; set; } = "#00C987";
    public bool IsActive { get; set; } = true;
    public int ProgressPercent => TargetAmount <= 0 ? 0 : (int)Math.Clamp(Math.Round(SavedAmount * 100d / TargetAmount), 0, 100);
    public long RemainingAmount => Math.Max(0, TargetAmount - SavedAmount);
    public string SavedDisplay => Money.Format(SavedAmount);
    public string TargetDisplay => Money.Format(TargetAmount);
    public string RemainingDisplay => Money.Format(RemainingAmount);
}

public sealed class DashboardTransaction
{
    public DateTime Date { get; set; }
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string AccountName { get; set; } = "";
    public string Kind { get; set; } = "Xarajat";
    public long Amount { get; set; }
    public string AmountDisplay => (Kind == "Daromad" ? "+" : "−") + Money.Format(Amount);
}

public sealed class Account
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Naqd pul";
    public long OpeningBalance { get; set; }
    public long Balance { get; set; }
    public bool IsActive { get; set; }
    public string BalanceDisplay => Money.Format(Balance);
}

public sealed class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#3B82F6";
    public string Icon { get; set; } = "•";
    public bool IsActive { get; set; }
}

public sealed class Budget
{
    public int Id { get; set; }
    public string MonthKey { get; set; } = "";
    public int? CategoryId { get; set; }
    public string CategoryName { get; set; } = "Umumiy";
    public long LimitAmount { get; set; }
    public long SpentAmount { get; set; }
    public int AlertPercent { get; set; }
    public int DaysRemaining { get; set; }
    public long DailyAllowance { get; set; }
    public long ProjectedEndSpend { get; set; }
    public string PaceStatus { get; set; } = "Rejada";
    public string DailyAllowanceDisplay => Money.Format(DailyAllowance);
    public string ProjectedEndSpendDisplay => Money.Format(ProjectedEndSpend);
    public int PercentUsed => LimitAmount <= 0 ? 0 : (int)Math.Min(1000, Math.Round(SpentAmount * 100d / LimitAmount));
    public string RemainingDisplay => Money.Format(LimitAmount - SpentAmount);
}

public sealed class Debt
{
    public int Id { get; set; }
    public string Direction { get; set; } = "Olingan";
    public string Counterparty { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime StartDate { get; set; }
    public string InterestMode { get; set; } = "Foizsiz";
    public decimal AnnualRate { get; set; }
    public decimal OneTimeRate { get; set; }
    public int TermMonths { get; set; }
    public int AccountId { get; set; }
    public string AccountName { get; set; } = "";
    public long PrincipalOutstanding { get; set; }
    public long InterestOutstanding { get; set; }
    public string Notes { get; set; } = "";
    public bool IsClosed { get; set; }
    public long TotalOutstanding => PrincipalOutstanding + InterestOutstanding;
    public string OutstandingDisplay => Money.Format(TotalOutstanding);
}

public sealed class Loan
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Lender { get; set; } = "";
    public long OriginalPrincipal { get; set; }
    public long PrincipalOutstanding { get; set; }
    public long InterestOutstanding { get; set; }
    public decimal AnnualRate { get; set; }
    public int TermMonths { get; set; }
    public int RemainingMonths { get; set; }
    public string RepaymentType { get; set; } = "Annuitet";
    public DateTime StartDate { get; set; }
    public DateTime? NextPaymentDate { get; set; }
    public int AccountId { get; set; }
    public string AccountName { get; set; } = "";
    public bool IsClosed { get; set; }
    public long MonthlyPayment { get; set; }
    public long TotalOutstanding => PrincipalOutstanding + InterestOutstanding;
    public string OutstandingDisplay => Money.Format(TotalOutstanding);
    public string PrincipalDisplay => Money.Format(PrincipalOutstanding);
}

public sealed class LoanScheduleRow
{
    public int Number { get; set; }
    public DateTime DueDate { get; set; }
    public long Payment { get; set; }
    public long Interest { get; set; }
    public long Principal { get; set; }
    public long Remaining { get; set; }
}

public sealed class AuditEntry
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Details { get; set; } = "";
}

public sealed class Reminder
{
    public int Id { get; set; }
    public string Kind { get; set; } = "Xarajat";
    public string Title { get; set; } = "";
    public DateTime DueDate { get; set; }
    public string ReminderTime { get; set; } = "09:00";
    public bool IsActive { get; set; } = true;
    public DateTime? LastNotifiedDate { get; set; }
}


public sealed class AccountTransactionEntry
{
    public int Id { get; set; }
    public string AccountName { get; set; } = "";
    public string Type { get; set; } = "";
    public long Delta { get; set; }
    public DateTime TransactionDate { get; set; }
    public string Note { get; set; } = "";
    public bool IsReconciled { get; set; }
    public string ReconciliationStatus => IsReconciled ? "Bank bilan tasdiqlangan" : "Tekshirilmagan";
    public string AmountDisplay => (Delta > 0 ? "+" : "") + Money.Format(Delta);
}

public sealed class DebtPaymentEntry
{
    public int Id { get; set; }
    public string Direction { get; set; } = "";
    public string Counterparty { get; set; } = "";
    public string AccountName { get; set; } = "";
    public long Amount { get; set; }
    public long InterestPart { get; set; }
    public long PrincipalPart { get; set; }
    public DateTime PaymentDate { get; set; }
    public string Note { get; set; } = "";
    public string AmountDisplay => Money.Format(Amount);
}

public sealed class LoanPaymentEntry
{
    public int Id { get; set; }
    public string LoanName { get; set; } = "";
    public string Lender { get; set; } = "";
    public string AccountName { get; set; } = "";
    public long Amount { get; set; }
    public long InterestPart { get; set; }
    public long PrincipalPart { get; set; }
    public string PaymentType { get; set; } = "";
    public DateTime PaymentDate { get; set; }
    public string Note { get; set; } = "";
    public string AmountDisplay => Money.Format(Amount);
}
