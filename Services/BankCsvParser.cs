using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using MyFinance.Models;

namespace MyFinance.Services;

/// <summary>
/// Parses common bank statement CSV files into a reviewable import preview.
/// Nothing is written to the database by this parser.
/// </summary>
public static class BankCsvParser
{
    public static List<BankImportRow> Parse(
        string path,
        IReadOnlyList<Account> accounts,
        IReadOnlyList<Category> categories,
        IReadOnlyList<CategoryRule> rules)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("CSV fayl topilmadi.", path);
        if (accounts.Count == 0) throw new InvalidOperationException("Avval kamida bitta faol hisob yarating.");

        var firstLine = File.ReadLines(path, Encoding.UTF8).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(firstLine)) throw new InvalidDataException("CSV fayli bo‘sh.");
        var delimiter = DetectDelimiter(firstLine);
        var result = new List<BankImportRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        using var parser = new TextFieldParser(path, Encoding.UTF8, true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(delimiter);
        if (parser.EndOfData) throw new InvalidDataException("CSV faylida sarlavha yo‘q.");
        var headers = parser.ReadFields() ?? Array.Empty<string>();
        var map = BuildMap(headers);
        if (!map.ContainsKey("date") || !map.ContainsKey("amount"))
            throw new InvalidDataException("CSV sarlavhasida Sana/Date va Summa/Amount ustunlari bo‘lishi shart.");

        var rowNumber = 1;
        while (!parser.EndOfData)
        {
            rowNumber++;
            string[] fields;
            try { fields = parser.ReadFields() ?? Array.Empty<string>(); }
            catch (MalformedLineException ex)
            {
                result.Add(new BankImportRow { RowNumber = rowNumber, IsValid = false, ValidationMessage = "CSV qatori noto‘g‘ri: " + ex.Message });
                continue;
            }
            if (fields.All(string.IsNullOrWhiteSpace)) continue;

            var row = new BankImportRow { RowNumber = rowNumber };
            try
            {
                string Field(string key) => map.TryGetValue(key, out var index) && index < fields.Length ? fields[index].Trim() : "";
                if (!TryDate(Field("date"), out var date)) throw new InvalidDataException("Sana formati noto‘g‘ri.");
                if (!TryMoney(Field("amount"), out var signedAmount) || signedAmount == 0) throw new InvalidDataException("Summa noto‘g‘ri yoki nolga teng.");
                var rawKind = Field("kind");
                var kind = ParseKind(rawKind, signedAmount);
                var amount = Math.Abs(signedAmount);
                var accountName = Field("account");
                var account = string.IsNullOrWhiteSpace(accountName)
                    ? (accounts.Count == 1 ? accounts[0] : null)
                    : accounts.FirstOrDefault(x => string.Equals(Normalize(x.Name), Normalize(accountName), StringComparison.Ordinal));
                if (account is null) throw new InvalidDataException(string.IsNullOrWhiteSpace(accountName)
                    ? "Hisob ustuni yo‘q; bir nechta hisob mavjud. CSV faylida Hisob/Account ustunini kiriting."
                    : $"'{accountName}' hisobi topilmadi yoki faol emas.");

                var description = Field("description");
                var externalReference = Field("reference");
                var category = Field("category");
                if (string.IsNullOrWhiteSpace(category))
                    category = MatchCategoryRule(description, rules) ?? (kind == "Xarajat" ? "Boshqa" : "Boshqa daromad");
                if (kind == "Xarajat" && !categories.Any(c => string.Equals(c.Name, category, StringComparison.OrdinalIgnoreCase)))
                    category = MatchCategoryRule(description, rules) ?? "Boshqa";
                var payment = Field("payment");
                if (string.IsNullOrWhiteSpace(payment)) payment = "Bank import";

                row.TransactionDate = date;
                row.Kind = kind;
                row.Amount = amount;
                row.AccountId = account.Id;
                row.AccountName = account.Name;
                row.CategoryOrSource = category;
                row.PaymentMethod = payment;
                row.Description = description;
                row.ExternalReference = externalReference;
                row.Fingerprint = CreateFingerprint(row);
                row.IsValid = true;
                row.ValidationMessage = "Tekshiruvdan o‘tdi";
                var isRepeatedInFile = !seen.Add(row.Fingerprint);
                // Without a bank-provided ID, identical date/amount/description rows may be
                // two legitimate purchases. Keep both; row number is part of the fallback
                // fingerprint so importing the same export twice is still idempotent.
                row.IsDuplicate = !string.IsNullOrWhiteSpace(row.ExternalReference) && isRepeatedInFile;
                if (row.IsDuplicate) row.ValidationMessage = "Bank operatsiya ID bo‘yicha takrorlangan qator";
                else if (string.IsNullOrWhiteSpace(row.ExternalReference))
                    row.ValidationMessage = "Tekshirildi · bank ID yo‘q, takror aniqlash fayl qatoriga bog‘liq";
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is FormatException || ex is OverflowException)
            {
                row.IsValid = false;
                row.ValidationMessage = ex.Message;
            }
            result.Add(row);
        }
        return result;
    }

    private static Dictionary<string, int> BuildMap(string[] headers)
    {
        var aliases = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["date"] = new[] { "sana", "date", "transactiondate", "operationdate", "valuedate", "дата", "датапроводки", "датаоперации" },
            ["amount"] = new[] { "summa", "amount", "sum", "transactionamount", "miqdor", "сумма", "суммаоперации", "суммапроводки" },
            ["kind"] = new[] { "turi", "type", "direction", "operationtype", "debitcredit", "тип", "типоперации", "видоперации" },
            ["account"] = new[] { "hisob", "account", "accountname", "card", "cardname", "счет", "счёт", "названиесчета", "карта" },
            ["category"] = new[] { "kategoriya", "category", "typecategory", "категория" },
            ["description"] = new[] { "izoh", "description", "note", "details", "merchant", "purpose", "описание", "комментарий", "назначениеплатежа", "назначение" },
            ["payment"] = new[] { "tolov", "payment", "paymentmethod", "channel", "способоплаты", "канал" },
            ["reference"] = new[] { "id", "bankid", "banktransactionid", "bankoperationid", "transactionid", "reference", "referenceid", "operationid", "rrn", "traceno", "номероперации", "идоперации" }
        };
        var normalized = headers.Select(NormalizeHeader).ToArray();
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in aliases)
        {
            var index = Array.FindIndex(normalized, h => pair.Value.Contains(h, StringComparer.Ordinal));
            if (index >= 0) map[pair.Key] = index;
        }
        return map;
    }

    private static string DetectDelimiter(string firstLine)
    {
        var comma = firstLine.Count(c => c == ',');
        var semicolon = firstLine.Count(c => c == ';');
        var tab = firstLine.Count(c => c == '\t');
        return tab > comma && tab > semicolon ? "\t" : semicolon > comma ? ";" : ",";
    }

    private static string NormalizeHeader(string value)
    {
        var s = Normalize(value)
            .Replace(" ", "", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal)
            .Replace("-", "", StringComparison.Ordinal)
            .Replace("'", "", StringComparison.Ordinal)
            .Replace("\"", "", StringComparison.Ordinal)
            .Replace("`", "", StringComparison.Ordinal);
        return s;
    }

    private static string Normalize(string value) => (value ?? "").Trim().ToLowerInvariant()
        .Replace("‘", "'", StringComparison.Ordinal).Replace("’", "'", StringComparison.Ordinal)
        .Replace("ʻ", "'", StringComparison.Ordinal);

    private static bool TryDate(string raw, out DateTime date)
    {
        var formats = new[] { "yyyy-MM-dd", "dd.MM.yyyy", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy/MM/dd", "dd-MM-yyyy", "yyyy-MM-dd HH:mm:ss", "dd.MM.yyyy HH:mm:ss" };
        return DateTime.TryParseExact(raw.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date)
            || DateTime.TryParse(raw, CultureInfo.GetCultureInfo("uz-Latn-UZ"), DateTimeStyles.AllowWhiteSpaces, out date)
            || DateTime.TryParse(raw, CultureInfo.GetCultureInfo("ru-RU"), DateTimeStyles.AllowWhiteSpaces, out date);
    }

    private static bool TryMoney(string raw, out long amount)
    {
        amount = 0;
        var text = raw.Trim().Replace("so'm", "", StringComparison.OrdinalIgnoreCase)
            .Replace("сум", "", StringComparison.OrdinalIgnoreCase)
            .Replace("UZS", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "", StringComparison.Ordinal)
            .Replace("\u00A0", "", StringComparison.Ordinal)
            .Replace("'", "", StringComparison.Ordinal).Replace("’", "", StringComparison.Ordinal)
            .Replace("‘", "", StringComparison.Ordinal).Replace("ʻ", "", StringComparison.Ordinal);
        var comma=text.LastIndexOf(','); var dot=text.LastIndexOf('.');
        if(comma>=0 && dot>=0)
        {
            var decimalSeparator=comma>dot?',':'.';
            var groupSeparator=decimalSeparator==','?'.':',';
            text=text.Replace(groupSeparator.ToString(),"",StringComparison.Ordinal);
            if(decimalSeparator==',') text=text.Replace(',', '.');
        }
        else if(comma>=0)
        {
            var fractionDigits=text.Length-comma-1;
            if(fractionDigits is 1 or 2) text=text.Replace(',', '.');
            else text=text.Replace(",","",StringComparison.Ordinal);
        }
        else if(dot>=0)
        {
            var fractionDigits=text.Length-dot-1;
            if(fractionDigits>2) text=text.Replace(".","",StringComparison.Ordinal);
        }
        if (decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            if (value > long.MaxValue || value < long.MinValue) return false;
            amount = (long)Math.Round(value, MidpointRounding.AwayFromZero);
            return true;
        }
        return false;
    }

    private static string ParseKind(string raw, long amount)
    {
        var value = Normalize(raw);
        if (value is "expense" or "xarajat" or "chiqim" or "debit" or "out" or "outgoing" or "расход" or "списание" or "дебет") return "Xarajat";
        if (value is "income" or "daromad" or "kirim" or "credit" or "in" or "incoming" or "доход" or "поступление" or "зачисление" or "кредит") return "Daromad";
        if (!string.IsNullOrWhiteSpace(value)) throw new InvalidDataException($"Tranzaksiya turi aniqlanmadi: {raw}");
        return amount < 0 ? "Xarajat" : "Daromad";
    }

    private static string? MatchCategoryRule(string text, IReadOnlyList<CategoryRule> rules)
    {
        var candidate = Normalize(text);
        foreach (var rule in rules.Where(x => x.IsActive).OrderByDescending(x => x.Priority).ThenBy(x => x.Id))
        {
            var match = Normalize(rule.MatchText);
            if (match.Length == 0) continue;
            var matched = rule.MatchMode switch
            {
                "Aniq" => candidate.Equals(match, StringComparison.Ordinal),
                "Boshlanishi" => candidate.StartsWith(match, StringComparison.Ordinal),
                _ => candidate.Contains(match, StringComparison.Ordinal)
            };
            if (matched) return rule.CategoryName;
        }
        return null;
    }

    public static string CreateFingerprint(BankImportRow row)
    {
        var identity = string.IsNullOrWhiteSpace(row.ExternalReference) ? Normalize(row.Description) : Normalize(row.ExternalReference);
        var parts = string.IsNullOrWhiteSpace(row.ExternalReference)
            ? new[]
            {
                row.TransactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.Kind,
                row.Amount.ToString(CultureInfo.InvariantCulture), row.AccountId.ToString(CultureInfo.InvariantCulture), identity,
                "row:" + row.RowNumber.ToString(CultureInfo.InvariantCulture)
            }
            : new[]
            {
                row.TransactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.Kind,
                row.Amount.ToString(CultureInfo.InvariantCulture), row.AccountId.ToString(CultureInfo.InvariantCulture), identity
            };
        var canonical = string.Concat(parts.Select(part => part.Length.ToString(CultureInfo.InvariantCulture) + ":" + part));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
