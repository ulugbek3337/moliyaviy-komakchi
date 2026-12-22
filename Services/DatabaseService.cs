using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using MyFinance.Models;
using MyFinance.Security;
using System.Security.Cryptography;

namespace MyFinance.Services;

/// <summary>
/// Local SQLite data layer. All financial mutations use a SQLite transaction and
/// write an audit record. Amounts are stored as whole UZS integers.
/// </summary>
public sealed class DatabaseService : IDisposable
{
    private bool _disposed;
    private readonly SecurityService _security;
    private readonly string _memoryConnectionString;
    private readonly string _legacyDatabasePath;
    private SqliteConnection? _anchor;

    public string? RecoveryKeyToShow => _security.CreatedNewKey ? _security.RecoveryKey : null;
    public string RecoveryPackagePath => _security.RecoveryPackagePath;
    public void ExportRecoveryKey(string path) => _security.ExportRecoveryKey(path);

    public string AppDataFolder { get; }
    public string BackupFolder { get; }
    public string DatabasePath { get; }
    public bool IsIsolatedProfile { get; }

    public DatabaseService(SecurityService? security = null)
    {
        var storagePaths = AppStoragePaths.Resolve();
        AppDataFolder = storagePaths.AppDataFolder;
        BackupFolder = storagePaths.BackupFolder;
        IsIsolatedProfile = storagePaths.Isolated;
        var dataFolder = Path.Combine(AppDataFolder, "Data");
        DatabasePath = Path.Combine(dataFolder, "myfinance.db.enc");
        _legacyDatabasePath = Path.Combine(dataFolder, "myfinance.db");
        Directory.CreateDirectory(dataFolder);
        Directory.CreateDirectory(BackupFolder);
        _security = security ?? new SecurityService();
        _security.Initialize(AppDataFolder, BackupFolder);
        _memoryConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = "MyFinanceSessionDatabase",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            Pooling = false,
            ForeignKeys = true,
            DefaultTimeout = 10
        }.ToString();
        _anchor = new SqliteConnection(_memoryConnectionString);
        _anchor.Open();
    }

    public void Initialize()
    {
        MyFinance.App.StartupStage = "DatabaseService.Initialize: ma'lumotlar bazasini tekshirish";
        var migratedPlaintext = false;
        if (File.Exists(DatabasePath))
        {
            MyFinance.App.StartupStage = "DatabaseService.Initialize: shifrlangan bazani ochish";
            var encrypted = File.ReadAllBytes(DatabasePath);
            var plaintext = _security.Decrypt(encrypted);
            var temp = Path.Combine(Path.GetTempPath(), "myfinance-open-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                File.WriteAllBytes(temp, plaintext);
                using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = temp, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
                source.Open();
                source.BackupDatabase(_anchor!);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
                TryDelete(temp);
            }
        }
        else if (File.Exists(_legacyDatabasePath))
        {
            MyFinance.App.StartupStage = "DatabaseService.Initialize: eski bazani ko'chirish";
            using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _legacyDatabasePath, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
            source.Open();
            source.BackupDatabase(_anchor!);
            migratedPlaintext = true;
        }

        MyFinance.App.StartupStage = "DatabaseService.Initialize: jadval va indekslarni tayyorlash";
        using (var connection = OpenConnection())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA foreign_keys=ON;" + SchemaSql;
            command.ExecuteNonQuery();
            EnsureExpenseColumns(connection);
            EnsureLoanColumns(connection);
            EnsureReminderColumns(connection);
            EnsurePlanningColumns(connection);
            SeedDefaults(connection);
            MigrateOldExpensesToAccountLedger(connection);
        }

        MyFinance.App.StartupStage = "DatabaseService.Initialize: bazani shifrlab saqlash";
        PersistEncryptedDatabase();
        if (migratedPlaintext)
        {
            // Delete the legacy unencrypted file only after the encrypted copy is written successfully.
            TryDelete(_legacyDatabasePath);
            TryDelete(_legacyDatabasePath + "-wal");
            TryDelete(_legacyDatabasePath + "-shm");
        }
    }

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS Accounts (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Name TEXT NOT NULL,
            Kind TEXT NOT NULL DEFAULT 'Bank kartasi',
            OpeningBalance INTEGER NOT NULL DEFAULT 0,
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS AccountTransactions (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            Delta INTEGER NOT NULL,
            Type TEXT NOT NULL,
            ReferenceId INTEGER,
            Note TEXT NOT NULL DEFAULT '',
            TransactionDate TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            IsReconciled INTEGER NOT NULL DEFAULT 0
        );
        CREATE INDEX IF NOT EXISTS IX_AccountTransactions_Account ON AccountTransactions(AccountId, TransactionDate);
        CREATE TABLE IF NOT EXISTS Categories (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Name TEXT NOT NULL UNIQUE COLLATE NOCASE,
            Color TEXT NOT NULL DEFAULT '#3B82F6',
            Icon TEXT NOT NULL DEFAULT '•',
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS Expenses (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Amount INTEGER NOT NULL CHECK (Amount > 0),
            Category TEXT NOT NULL,
            PaymentMethod TEXT NOT NULL,
            ExpenseDate TEXT NOT NULL,
            Note TEXT NOT NULL DEFAULT '',
            CreatedAt TEXT NOT NULL,
            AccountId INTEGER NULL REFERENCES Accounts(Id),
            AffectsBalance INTEGER NOT NULL DEFAULT 1,
            IsSystemGenerated INTEGER NOT NULL DEFAULT 0
        );
        CREATE INDEX IF NOT EXISTS IX_Expenses_ExpenseDate ON Expenses(ExpenseDate DESC);
        CREATE TABLE IF NOT EXISTS Incomes (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Amount INTEGER NOT NULL CHECK (Amount > 0),
            Source TEXT NOT NULL,
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            IncomeDate TEXT NOT NULL,
            Note TEXT NOT NULL DEFAULT '',
            CreatedAt TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_Incomes_IncomeDate ON Incomes(IncomeDate DESC);
        CREATE TABLE IF NOT EXISTS SavingsGoals (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Name TEXT NOT NULL,
            TargetAmount INTEGER NOT NULL CHECK(TargetAmount > 0),
            SavedAmount INTEGER NOT NULL DEFAULT 0 CHECK(SavedAmount >= 0),
            TargetDate TEXT NULL,
            Icon TEXT NOT NULL DEFAULT '✦',
            Color TEXT NOT NULL DEFAULT '#00C987',
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS SavingsContributions (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            GoalId INTEGER NOT NULL REFERENCES SavingsGoals(Id) ON DELETE CASCADE,
            Amount INTEGER NOT NULL CHECK(Amount > 0),
            ContributionDate TEXT NOT NULL,
            Note TEXT NOT NULL DEFAULT '',
            CreatedAt TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_SavingsContributions_Goal ON SavingsContributions(GoalId, ContributionDate DESC);
        CREATE TABLE IF NOT EXISTS Budgets (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            MonthKey TEXT NOT NULL,
            CategoryId INTEGER NULL REFERENCES Categories(Id),
            LimitAmount INTEGER NOT NULL CHECK(LimitAmount > 0),
            AlertPercent INTEGER NOT NULL DEFAULT 80
        );
        CREATE UNIQUE INDEX IF NOT EXISTS UX_Budgets_Month_Category ON Budgets(MonthKey, IFNULL(CategoryId,0));
        CREATE TABLE IF NOT EXISTS Debts (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Direction TEXT NOT NULL CHECK(Direction IN ('Olingan','Berilgan')),
            Counterparty TEXT NOT NULL,
            Title TEXT NOT NULL DEFAULT '',
            StartDate TEXT NOT NULL,
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            Notes TEXT NOT NULL DEFAULT '',
            IsClosed INTEGER NOT NULL DEFAULT 0,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS DebtTranches (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            DebtId INTEGER NOT NULL REFERENCES Debts(Id) ON DELETE CASCADE,
            Amount INTEGER NOT NULL CHECK(Amount > 0),
            PrincipalOutstanding INTEGER NOT NULL CHECK(PrincipalOutstanding >= 0),
            InterestOutstanding INTEGER NOT NULL DEFAULT 0,
            InterestMode TEXT NOT NULL DEFAULT 'Foizsiz',
            AnnualRate REAL NOT NULL DEFAULT 0,
            OneTimeRate REAL NOT NULL DEFAULT 0,
            TermMonths INTEGER NOT NULL DEFAULT 0,
            StartDate TEXT NOT NULL,
            LastAccrualDate TEXT NOT NULL,
            Notes TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS DebtPayments (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            DebtId INTEGER NOT NULL REFERENCES Debts(Id),
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            Amount INTEGER NOT NULL CHECK(Amount > 0),
            InterestPart INTEGER NOT NULL DEFAULT 0,
            PrincipalPart INTEGER NOT NULL DEFAULT 0,
            PaymentDate TEXT NOT NULL,
            Note TEXT NOT NULL DEFAULT '',
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS Loans (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Name TEXT NOT NULL,
            Lender TEXT NOT NULL DEFAULT '',
            OriginalPrincipal INTEGER NOT NULL CHECK(OriginalPrincipal > 0),
            PrincipalOutstanding INTEGER NOT NULL CHECK(PrincipalOutstanding >= 0),
            AnnualRate REAL NOT NULL DEFAULT 0,
            TermMonths INTEGER NOT NULL CHECK(TermMonths > 0),
            RemainingMonths INTEGER NOT NULL,
            RepaymentType TEXT NOT NULL CHECK(RepaymentType IN ('Annuitet','Differensial')),
            StartDate TEXT NOT NULL,
            NextPaymentDate TEXT NOT NULL,
            LastAccrualDate TEXT NOT NULL,
            InterestOutstanding INTEGER NOT NULL DEFAULT 0,
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            IsClosed INTEGER NOT NULL DEFAULT 0,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS LoanPayments (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            LoanId INTEGER NOT NULL REFERENCES Loans(Id),
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            Amount INTEGER NOT NULL CHECK(Amount > 0),
            InterestPart INTEGER NOT NULL DEFAULT 0,
            PrincipalPart INTEGER NOT NULL DEFAULT 0,
            PaymentType TEXT NOT NULL DEFAULT 'Reja bo‘yicha',
            Strategy TEXT NOT NULL DEFAULT '',
            PaymentDate TEXT NOT NULL,
            Note TEXT NOT NULL DEFAULT '',
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS Reminders (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Kind TEXT NOT NULL,
            Title TEXT NOT NULL,
            DueDate TEXT NOT NULL,
            ReminderTime TEXT NOT NULL DEFAULT '09:00',
            IsActive INTEGER NOT NULL DEFAULT 1,
            LastNotifiedDate TEXT NULL,
            LinkedEntityType TEXT NULL,
            LinkedEntityId INTEGER NULL,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS RecurringTransactions (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Kind TEXT NOT NULL CHECK(Kind IN ('Xarajat','Daromad')),
            Title TEXT NOT NULL,
            Amount INTEGER NOT NULL CHECK(Amount > 0),
            CategoryOrSource TEXT NOT NULL,
            PaymentMethod TEXT NOT NULL DEFAULT 'Bank kartasi',
            AccountId INTEGER NOT NULL REFERENCES Accounts(Id),
            FrequencyUnit TEXT NOT NULL CHECK(FrequencyUnit IN ('Kun','Hafta','Oy','Yil')),
            FrequencyInterval INTEGER NOT NULL DEFAULT 1 CHECK(FrequencyInterval BETWEEN 1 AND 365),
            AnchorDay INTEGER NOT NULL DEFAULT 1 CHECK(AnchorDay BETWEEN 1 AND 31),
            NextDueDate TEXT NOT NULL,
            EndDate TEXT NULL,
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_RecurringTransactions_Due ON RecurringTransactions(IsActive,NextDueDate);
        CREATE TABLE IF NOT EXISTS RecurringOccurrences (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            RecurringId INTEGER NOT NULL REFERENCES RecurringTransactions(Id),
            OccurrenceDate TEXT NOT NULL,
            Kind TEXT NOT NULL,
            EntityId INTEGER NOT NULL,
            CreatedAt TEXT NOT NULL,
            UNIQUE(RecurringId,OccurrenceDate)
        );
        CREATE TABLE IF NOT EXISTS CategoryRules (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            MatchText TEXT NOT NULL,
            MatchMode TEXT NOT NULL DEFAULT 'Tarkibida' CHECK(MatchMode IN ('Tarkibida','Boshlanishi','Aniq')),
            CategoryId INTEGER NOT NULL REFERENCES Categories(Id),
            Priority INTEGER NOT NULL DEFAULT 100,
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_CategoryRules_Priority ON CategoryRules(IsActive,Priority DESC);
        CREATE TABLE IF NOT EXISTS ImportedTransactions (
            Fingerprint TEXT PRIMARY KEY,
            ImportedAt TEXT NOT NULL,
            SourceFile TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS AuditLog (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            CreatedAt TEXT NOT NULL,
            EntityType TEXT NOT NULL,
            EntityId TEXT NOT NULL,
            Action TEXT NOT NULL,
            Details TEXT NOT NULL DEFAULT ''
        );
        CREATE INDEX IF NOT EXISTS IX_AuditLog_CreatedAt ON AuditLog(CreatedAt DESC);
        """;

    private static void EnsureExpenseColumns(SqliteConnection connection)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA table_info(Expenses);";
            using var reader = check.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        if (!columns.Contains("AccountId"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Expenses ADD COLUMN AccountId INTEGER NULL;";
            alter.ExecuteNonQuery();
        }
        if (!columns.Contains("AffectsBalance"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Expenses ADD COLUMN AffectsBalance INTEGER NOT NULL DEFAULT 1;";
            alter.ExecuteNonQuery();
        }
        if (!columns.Contains("IsSystemGenerated"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Expenses ADD COLUMN IsSystemGenerated INTEGER NOT NULL DEFAULT 0;";
            alter.ExecuteNonQuery();
        }
    }

    private static void EnsureLoanColumns(SqliteConnection connection)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA table_info(Loans);";
            using var reader = check.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        if (!columns.Contains("LastAccrualDate"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Loans ADD COLUMN LastAccrualDate TEXT NOT NULL DEFAULT '2000-01-01';";
            alter.ExecuteNonQuery();
            using var update = connection.CreateCommand();
            update.CommandText = "UPDATE Loans SET LastAccrualDate=StartDate WHERE LastAccrualDate='2000-01-01';";
            update.ExecuteNonQuery();
        }
        if (!columns.Contains("InterestOutstanding"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Loans ADD COLUMN InterestOutstanding INTEGER NOT NULL DEFAULT 0;";
            alter.ExecuteNonQuery();
        }
    }

    private static void EnsureReminderColumns(SqliteConnection connection)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA table_info(Reminders);";
            using var reader = check.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        if (!columns.Contains("LinkedEntityType"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Reminders ADD COLUMN LinkedEntityType TEXT NULL;";
            alter.ExecuteNonQuery();
        }
        if (!columns.Contains("LinkedEntityId"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Reminders ADD COLUMN LinkedEntityId INTEGER NULL;";
            alter.ExecuteNonQuery();
        }
        using var index = connection.CreateCommand();
        index.CommandText = "CREATE INDEX IF NOT EXISTS IX_Reminders_LinkedEntity ON Reminders(LinkedEntityType,LinkedEntityId);";
        index.ExecuteNonQuery();
    }

    private static void EnsurePlanningColumns(SqliteConnection connection)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA table_info(AccountTransactions);";
            using var reader = check.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        if (!columns.Contains("IsReconciled"))
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE AccountTransactions ADD COLUMN IsReconciled INTEGER NOT NULL DEFAULT 0;";
            alter.ExecuteNonQuery();
        }
        using var index = connection.CreateCommand();
        index.CommandText = "CREATE INDEX IF NOT EXISTS IX_AccountTransactions_Reconciled ON AccountTransactions(AccountId,IsReconciled,TransactionDate);";
        index.ExecuteNonQuery();

        var recurringColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var checkRecurring = connection.CreateCommand())
        {
            checkRecurring.CommandText = "PRAGMA table_info(RecurringTransactions);";
            using var reader = checkRecurring.ExecuteReader();
            while (reader.Read()) recurringColumns.Add(reader.GetString(1));
        }
        if (!recurringColumns.Contains("AnchorDay"))
        {
            using var alterRecurring = connection.CreateCommand();
            alterRecurring.CommandText = "ALTER TABLE RecurringTransactions ADD COLUMN AnchorDay INTEGER NOT NULL DEFAULT 1 CHECK(AnchorDay BETWEEN 1 AND 31);";
            alterRecurring.ExecuteNonQuery();
            using var backfill = connection.CreateCommand();
            backfill.CommandText = "UPDATE RecurringTransactions SET AnchorDay=CAST(substr(NextDueDate,9,2) AS INTEGER) WHERE AnchorDay=1;";
            backfill.ExecuteNonQuery();
        }
    }

    private static void SeedDefaults(SqliteConnection connection)
    {
        using var tx = connection.BeginTransaction();
        var categories = new[]
        {
            ("Ovqatlanish", "#F59E0B", "🍽"), ("Transport", "#3B82F6", "🚕"),
            ("Xarid", "#A78BFA", "🛍"), ("Uy", "#14B8A6", "🏠"),
            ("Sog'liq", "#F87171", "❤"), ("Ta'lim", "#60A5FA", "📚"),
            ("Ko'ngilochar", "#EC4899", "🎮"), ("Boshqa", "#94A3B8", "•")
        };
        foreach (var category in categories)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = "INSERT OR IGNORE INTO Categories(Name,Color,Icon,IsActive,CreatedAt) VALUES($n,$c,$i,1,$d);";
            insert.Parameters.AddWithValue("$n", category.Item1);
            insert.Parameters.AddWithValue("$c", category.Item2);
            insert.Parameters.AddWithValue("$i", category.Item3);
            insert.Parameters.AddWithValue("$d", UtcNow());
            insert.ExecuteNonQuery();
        }
        using (var count = connection.CreateCommand())
        {
            count.Transaction = tx;
            count.CommandText = "SELECT COUNT(*) FROM Accounts;";
            if (Convert.ToInt32(count.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
            {
                using var add = connection.CreateCommand();
                add.Transaction = tx;
                add.CommandText = "INSERT INTO Accounts(Name,Kind,OpeningBalance,IsActive,CreatedAt) VALUES('Naqd pul','Naqd pul',0,1,$d);";
                add.Parameters.AddWithValue("$d", UtcNow());
                add.ExecuteNonQuery();
            }
        }
        tx.Commit();
    }

    private static void MigrateOldExpensesToAccountLedger(SqliteConnection connection)
    {
        using var tx = connection.BeginTransaction();
        var accountId = 0;
        using (var account = connection.CreateCommand())
        {
            account.Transaction = tx;
            account.CommandText = "SELECT Id FROM Accounts WHERE IsActive=1 ORDER BY Id LIMIT 1;";
            accountId = Convert.ToInt32(account.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        using (var update = connection.CreateCommand())
        {
            update.Transaction = tx;
            update.CommandText = "UPDATE Expenses SET AccountId=$a,AffectsBalance=0 WHERE AccountId IS NULL;";
            update.Parameters.AddWithValue("$a", accountId);
            update.ExecuteNonQuery();
        }
        using (var migrate = connection.CreateCommand())
        {
            migrate.Transaction = tx;
            migrate.CommandText = """
                INSERT INTO AccountTransactions(AccountId,Delta,Type,ReferenceId,Note,TransactionDate,CreatedAt)
                SELECT e.AccountId, -e.Amount, 'Expense', e.Id, 'Eski versiyadan ko‘chirildi', e.ExpenseDate, $now
                FROM Expenses e
                WHERE e.AffectsBalance=1 AND NOT EXISTS (
                    SELECT 1 FROM AccountTransactions a WHERE a.Type='Expense' AND a.ReferenceId=e.Id
                );
                """;
            migrate.Parameters.AddWithValue("$now", UtcNow());
            migrate.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public List<Account> GetAccounts(bool includeInactive = false)
    {
        using var c = OpenConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"""
            SELECT a.Id,a.Name,a.Kind,a.OpeningBalance,a.IsActive,
                   a.OpeningBalance + COALESCE(SUM(t.Delta),0) AS Balance
            FROM Accounts a LEFT JOIN AccountTransactions t ON t.AccountId=a.Id
            {(includeInactive ? "" : "WHERE a.IsActive=1")}
            GROUP BY a.Id ORDER BY a.IsActive DESC,a.Name COLLATE NOCASE;
            """;
        using var r = cmd.ExecuteReader();
        var rows = new List<Account>();
        while (r.Read()) rows.Add(new Account { Id=r.GetInt32(0), Name=r.GetString(1), Kind=r.GetString(2), OpeningBalance=r.GetInt64(3), IsActive=r.GetInt32(4)==1, Balance=r.GetInt64(5) });
        return rows;
    }

    public int AddAccount(string name, string kind, long openingBalance)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Hisob nomini kiriting.");
        if (openingBalance < 0) throw new ArgumentOutOfRangeException(nameof(openingBalance));
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO Accounts(Name,Kind,OpeningBalance,CreatedAt) VALUES($n,$k,$b,$d); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$n",name.Trim()); cmd.Parameters.AddWithValue("$k",kind); cmd.Parameters.AddWithValue("$b",openingBalance); cmd.Parameters.AddWithValue("$d",UtcNow());
        var id=Convert.ToInt32(cmd.ExecuteScalar(),CultureInfo.InvariantCulture);
        AddAudit(c,tx,"Hisob",id.ToString(CultureInfo.InvariantCulture),"Yaratildi",$"{name}; boshlang‘ich balans {openingBalance}");
        tx.Commit(); PersistEncryptedDatabase(); return id;
    }

    public void AddMoneyToAccount(int accountId, long amount, DateTime date, string note)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        using var c=OpenConnection(); using var tx=c.BeginTransaction();
        InsertAccountTransaction(c,tx,accountId,amount,"To‘ldirish",null,note,date);
        AddAudit(c,tx,"Hisob",accountId.ToString(CultureInfo.InvariantCulture),"Balans to‘ldirildi",$"+{amount}; {note}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void SetAccountActive(int id, bool active)
    {
        using var c=OpenConnection(); using var tx=c.BeginTransaction(); using var cmd=c.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="UPDATE Accounts SET IsActive=$a WHERE Id=$id;"; cmd.Parameters.AddWithValue("$a",active?1:0); cmd.Parameters.AddWithValue("$id",id); cmd.ExecuteNonQuery();
        AddAudit(c,tx,"Hisob",id.ToString(CultureInfo.InvariantCulture),active?"Faollashtirildi":"Yashirildi",""); tx.Commit(); PersistEncryptedDatabase();
    }

    public void RenameAccount(int id, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Hisob nomini kiriting.");
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "UPDATE Accounts SET Name=$n WHERE Id=$id;";
        cmd.Parameters.AddWithValue("$n", name.Trim()); cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Hisob topilmadi.");
        AddAudit(c, tx, "Hisob", id.ToString(CultureInfo.InvariantCulture), "Nom o'zgartirildi", name.Trim());
        tx.Commit(); PersistEncryptedDatabase();
    }

    public List<Category> GetCategories(bool includeHidden = false)
    {
        using var c=OpenConnection(); using var cmd=c.CreateCommand();
        cmd.CommandText=$"SELECT Id,Name,Color,Icon,IsActive FROM Categories {(includeHidden?"":"WHERE IsActive=1")} ORDER BY IsActive DESC,Name COLLATE NOCASE;";
        using var r=cmd.ExecuteReader(); var rows=new List<Category>();
        while(r.Read()) rows.Add(new Category{Id=r.GetInt32(0),Name=r.GetString(1),Color=r.GetString(2),Icon=r.GetString(3),IsActive=r.GetInt32(4)==1}); return rows;
    }

    public void AddCategory(string name,string color,string icon)
    {
        if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Kategoriya nomini kiriting.");
        if(!IsHexColor(color)) throw new ArgumentException("Rang #RRGGBB formatida bo‘lishi kerak.");
        using var c=OpenConnection(); using var tx=c.BeginTransaction(); using var cmd=c.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO Categories(Name,Color,Icon,CreatedAt) VALUES($n,$c,$i,$d); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$n",name.Trim());cmd.Parameters.AddWithValue("$c",color);cmd.Parameters.AddWithValue("$i",string.IsNullOrWhiteSpace(icon)?"•":icon.Trim());cmd.Parameters.AddWithValue("$d",UtcNow());
        var id=Convert.ToInt32(cmd.ExecuteScalar(),CultureInfo.InvariantCulture); AddAudit(c,tx,"Kategoriya",id.ToString(CultureInfo.InvariantCulture),"Yaratildi",name);tx.Commit(); PersistEncryptedDatabase();
    }

    public void UpdateCategory(int id,string name,string color,string icon,bool active)
    {
        if(string.IsNullOrWhiteSpace(name)||!IsHexColor(color)) throw new ArgumentException("Kategoriya nomi yoki rangi noto‘g‘ri.");
        using var c=OpenConnection();using var tx=c.BeginTransaction();
        string oldName;
        using (var read=c.CreateCommand()) { read.Transaction=tx; read.CommandText="SELECT Name FROM Categories WHERE Id=$id;"; read.Parameters.AddWithValue("$id",id); oldName=Convert.ToString(read.ExecuteScalar(),CultureInfo.InvariantCulture) ?? throw new InvalidOperationException("Kategoriya topilmadi."); }
        using(var cmd=c.CreateCommand()) { cmd.Transaction=tx; cmd.CommandText="UPDATE Categories SET Name=$n,Color=$c,Icon=$i,IsActive=$a WHERE Id=$id;";cmd.Parameters.AddWithValue("$n",name.Trim());cmd.Parameters.AddWithValue("$c",color);cmd.Parameters.AddWithValue("$i",icon);cmd.Parameters.AddWithValue("$a",active?1:0);cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery(); }
        if (!string.Equals(oldName,name.Trim(),StringComparison.Ordinal)) { using var rename=c.CreateCommand(); rename.Transaction=tx; rename.CommandText="UPDATE Expenses SET Category=$new WHERE Category=$old;"; rename.Parameters.AddWithValue("$new",name.Trim()); rename.Parameters.AddWithValue("$old",oldName); rename.ExecuteNonQuery(); }
        AddAudit(c,tx,"Kategoriya",id.ToString(CultureInfo.InvariantCulture),"Tahrirlandi yoki yashirildi",$"{oldName} → {name}; faol={active}");tx.Commit(); PersistEncryptedDatabase();
    }

    public void AddExpense(long amount,string category,string paymentMethod,int accountId,DateTime date,string note)
    {
        if(amount<=0)throw new ArgumentOutOfRangeException(nameof(amount));
        using var c=OpenConnection();using var tx=c.BeginTransaction();
        using(var cmd=c.CreateCommand())
        {
            cmd.Transaction=tx;cmd.CommandText="INSERT INTO Expenses(Amount,Category,PaymentMethod,ExpenseDate,Note,CreatedAt,AccountId) VALUES($a,$cat,$p,$d,$n,$now,$acc); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$a",amount);cmd.Parameters.AddWithValue("$cat",category);cmd.Parameters.AddWithValue("$p",paymentMethod);cmd.Parameters.AddWithValue("$d",DateKey(date));cmd.Parameters.AddWithValue("$n",note);cmd.Parameters.AddWithValue("$now",UtcNow());cmd.Parameters.AddWithValue("$acc",accountId);
            var id=Convert.ToInt32(cmd.ExecuteScalar(),CultureInfo.InvariantCulture);
            InsertAccountTransaction(c,tx,accountId,-amount,"Expense",id,note,date);
            AddAudit(c,tx,"Xarajat",id.ToString(CultureInfo.InvariantCulture),"Yaratildi",$"{amount}; {category}; {note}");
        }
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void UpdateExpense(int id,long amount,string category,string paymentMethod,int accountId,DateTime date,string note)
    {
        if(amount<=0)throw new ArgumentOutOfRangeException(nameof(amount));
        using var c=OpenConnection();using var tx=c.BeginTransaction();
        Expense? old=null;
        using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT Id,Amount,Category,PaymentMethod,AccountId,ExpenseDate,Note,AffectsBalance,IsSystemGenerated FROM Expenses WHERE Id=$id;";q.Parameters.AddWithValue("$id",id);using var r=q.ExecuteReader();if(r.Read())old=new Expense{Id=r.GetInt32(0),Amount=r.GetInt64(1),Category=r.GetString(2),PaymentMethod=r.GetString(3),AccountId=r.IsDBNull(4)?accountId:r.GetInt32(4),ExpenseDate=DateTime.ParseExact(r.GetString(5),"yyyy-MM-dd",CultureInfo.InvariantCulture),Note=r.GetString(6),AffectsBalance=r.GetInt32(7)==1,IsSystemGenerated=r.GetInt32(8)==1};}
        if(old is null)throw new InvalidOperationException("Xarajat topilmadi.");
        if(old.IsSystemGenerated)throw new InvalidOperationException("Bu yozuv kredit yoki qarz foizi tizimi tomonidan yaratilgan. Uni bu bo‘limdan tahrirlab bo‘lmaydi.");
        using(var cmd=c.CreateCommand()){cmd.Transaction=tx;cmd.CommandText="UPDATE Expenses SET Amount=$a,Category=$cat,PaymentMethod=$p,AccountId=$acc,ExpenseDate=$d,Note=$n WHERE Id=$id;";cmd.Parameters.AddWithValue("$a",amount);cmd.Parameters.AddWithValue("$cat",category);cmd.Parameters.AddWithValue("$p",paymentMethod);cmd.Parameters.AddWithValue("$acc",accountId);cmd.Parameters.AddWithValue("$d",DateKey(date));cmd.Parameters.AddWithValue("$n",note);cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();}
        if (old.AffectsBalance)
        {
            using(var del=c.CreateCommand()){del.Transaction=tx;del.CommandText="DELETE FROM AccountTransactions WHERE Type='Expense' AND ReferenceId=$id;";del.Parameters.AddWithValue("$id",id);del.ExecuteNonQuery();}
            InsertAccountTransaction(c,tx,accountId,-amount,"Expense",id,note,date);
        }
        AddAudit(c,tx,"Xarajat",id.ToString(CultureInfo.InvariantCulture),"Tahrirlandi",$"Oldin: {old.Amount}/{old.Category}/{old.AccountId}; yangi: {amount}/{category}/{accountId}");tx.Commit(); PersistEncryptedDatabase();
    }

    public void DeleteExpense(int id)
    {
        using var c=OpenConnection();using var tx=c.BeginTransaction();
        string details="";using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT Amount,Category,Note,AffectsBalance,IsSystemGenerated FROM Expenses WHERE Id=$id;";q.Parameters.AddWithValue("$id",id);using var r=q.ExecuteReader();if(r.Read()){if(r.GetInt32(4)==1)throw new InvalidOperationException("Bu yozuv kredit yoki qarz foizi tizimi tomonidan yaratilgan. Uni bu bo‘limdan o‘chirib bo‘lmaydi.");details=$"{r.GetInt64(0)}; {r.GetString(1)}; {r.GetString(2)}";} else throw new InvalidOperationException("Xarajat topilmadi.");}
        using(var del=c.CreateCommand()){del.Transaction=tx;del.CommandText="DELETE FROM AccountTransactions WHERE Type='Expense' AND ReferenceId=$id AND EXISTS(SELECT 1 FROM Expenses WHERE Id=$id AND AffectsBalance=1); DELETE FROM Expenses WHERE Id=$id;";del.Parameters.AddWithValue("$id",id);del.ExecuteNonQuery();}
        AddAudit(c,tx,"Xarajat",id.ToString(CultureInfo.InvariantCulture),"O‘chirildi",details);tx.Commit(); PersistEncryptedDatabase();
    }

    public List<Expense> GetExpenses(DateTime? from=null,DateTime? to=null)
    {
        using var c=OpenConnection();using var cmd=c.CreateCommand();
        cmd.CommandText="""
            SELECT e.Id,e.Amount,e.Category,e.PaymentMethod,COALESCE(e.AccountId,0),COALESCE(a.Name,''),e.ExpenseDate,e.Note,e.AffectsBalance,e.IsSystemGenerated
            FROM Expenses e LEFT JOIN Accounts a ON a.Id=e.AccountId
            WHERE ($f IS NULL OR e.ExpenseDate >= $f) AND ($t IS NULL OR e.ExpenseDate <= $t)
            ORDER BY e.ExpenseDate DESC,e.Id DESC;
            """;
        cmd.Parameters.AddWithValue("$f",from is null?DBNull.Value:DateKey(from.Value));cmd.Parameters.AddWithValue("$t",to is null?DBNull.Value:DateKey(to.Value));
        using var r=cmd.ExecuteReader();var rows=new List<Expense>();while(r.Read())rows.Add(new Expense{Id=r.GetInt32(0),Amount=r.GetInt64(1),Category=r.GetString(2),PaymentMethod=r.GetString(3),AccountId=r.GetInt32(4),AccountName=r.GetString(5),ExpenseDate=DateTime.ParseExact(r.GetString(6),"yyyy-MM-dd",CultureInfo.InvariantCulture),Note=r.GetString(7),AffectsBalance=r.GetInt32(8)==1,IsSystemGenerated=r.GetInt32(9)==1});return rows;
    }

    public void AddIncome(long amount, string source, int accountId, DateTime date, string note)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("Daromad manbasini kiriting.");
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO Incomes(Amount,Source,AccountId,IncomeDate,Note,CreatedAt) VALUES($a,$s,$acc,$d,$n,$now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$a", amount); cmd.Parameters.AddWithValue("$s", source.Trim());
        cmd.Parameters.AddWithValue("$acc", accountId); cmd.Parameters.AddWithValue("$d", DateKey(date));
        cmd.Parameters.AddWithValue("$n", note.Trim()); cmd.Parameters.AddWithValue("$now", UtcNow());
        var id = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        InsertAccountTransaction(c, tx, accountId, amount, "Income", id, note, date);
        AddAudit(c, tx, "Daromad", id.ToString(CultureInfo.InvariantCulture), "Yaratildi", $"{amount}; {source}; {accountId}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void UpdateIncome(int id, long amount, string source, int accountId, DateTime date, string note)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("Daromad manbasini kiriting.");
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        string oldDetails;
        using (var read = c.CreateCommand())
        {
            read.Transaction = tx; read.CommandText = "SELECT Amount,Source,AccountId FROM Incomes WHERE Id=$id;";
            read.Parameters.AddWithValue("$id", id); using var r = read.ExecuteReader();
            if (!r.Read()) throw new InvalidOperationException("Daromad yozuvi topilmadi.");
            oldDetails = $"{r.GetInt64(0)}; {r.GetString(1)}; {r.GetInt32(2)}";
        }
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx; cmd.CommandText = "UPDATE Incomes SET Amount=$a,Source=$s,AccountId=$acc,IncomeDate=$d,Note=$n WHERE Id=$id;";
            cmd.Parameters.AddWithValue("$a", amount); cmd.Parameters.AddWithValue("$s", source.Trim());
            cmd.Parameters.AddWithValue("$acc", accountId); cmd.Parameters.AddWithValue("$d", DateKey(date));
            cmd.Parameters.AddWithValue("$n", note.Trim()); cmd.Parameters.AddWithValue("$id", id); cmd.ExecuteNonQuery();
        }
        using (var del = c.CreateCommand())
        {
            del.Transaction = tx; del.CommandText = "DELETE FROM AccountTransactions WHERE Type='Income' AND ReferenceId=$id;";
            del.Parameters.AddWithValue("$id", id); del.ExecuteNonQuery();
        }
        InsertAccountTransaction(c, tx, accountId, amount, "Income", id, note, date);
        AddAudit(c, tx, "Daromad", id.ToString(CultureInfo.InvariantCulture), "Tahrirlandi", $"Oldin: {oldDetails}; yangi: {amount}; {source}; {accountId}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void DeleteIncome(int id)
    {
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        string details;
        using (var read = c.CreateCommand())
        {
            read.Transaction = tx; read.CommandText = "SELECT Amount,Source FROM Incomes WHERE Id=$id;";
            read.Parameters.AddWithValue("$id", id); using var r = read.ExecuteReader();
            if (!r.Read()) throw new InvalidOperationException("Daromad yozuvi topilmadi.");
            details = $"{r.GetInt64(0)}; {r.GetString(1)}";
        }
        using (var del = c.CreateCommand())
        {
            del.Transaction = tx; del.CommandText = "DELETE FROM AccountTransactions WHERE Type='Income' AND ReferenceId=$id; DELETE FROM Incomes WHERE Id=$id;";
            del.Parameters.AddWithValue("$id", id); del.ExecuteNonQuery();
        }
        AddAudit(c, tx, "Daromad", id.ToString(CultureInfo.InvariantCulture), "O'chirildi", details);
        tx.Commit(); PersistEncryptedDatabase();
    }

    public List<Income> GetIncomes(DateTime? from = null, DateTime? to = null)
    {
        using var c = OpenConnection(); using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT i.Id,i.Amount,i.Source,i.AccountId,COALESCE(a.Name,''),i.IncomeDate,i.Note
            FROM Incomes i LEFT JOIN Accounts a ON a.Id=i.AccountId
            WHERE ($f IS NULL OR i.IncomeDate >= $f) AND ($t IS NULL OR i.IncomeDate <= $t)
            ORDER BY i.IncomeDate DESC,i.Id DESC;
            """;
        cmd.Parameters.AddWithValue("$f", from is null ? DBNull.Value : DateKey(from.Value));
        cmd.Parameters.AddWithValue("$t", to is null ? DBNull.Value : DateKey(to.Value));
        using var r = cmd.ExecuteReader(); var rows = new List<Income>();
        while (r.Read()) rows.Add(new Income { Id=r.GetInt32(0), Amount=r.GetInt64(1), Source=r.GetString(2), AccountId=r.GetInt32(3), AccountName=r.GetString(4), IncomeDate=DateTime.ParseExact(r.GetString(5),"yyyy-MM-dd",CultureInfo.InvariantCulture), Note=r.GetString(6) });
        return rows;
    }

    public int AddSavingsGoal(string name, long targetAmount, DateTime? targetDate, string icon, string color)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Jamg'arma maqsadi nomini kiriting.");
        if (targetAmount <= 0) throw new ArgumentOutOfRangeException(nameof(targetAmount));
        if (!IsHexColor(color)) throw new ArgumentException("Rang #RRGGBB formatida bo'lishi kerak.");
        using var c = OpenConnection(); using var tx = c.BeginTransaction(); using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO SavingsGoals(Name,TargetAmount,TargetDate,Icon,Color,CreatedAt) VALUES($n,$t,$d,$i,$c,$now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$n", name.Trim()); cmd.Parameters.AddWithValue("$t", targetAmount);
        cmd.Parameters.AddWithValue("$d", targetDate is null ? DBNull.Value : DateKey(targetDate.Value));
        cmd.Parameters.AddWithValue("$i", string.IsNullOrWhiteSpace(icon) ? "✦" : icon.Trim());
        cmd.Parameters.AddWithValue("$c", color); cmd.Parameters.AddWithValue("$now", UtcNow());
        var id = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        AddAudit(c, tx, "Jamg'arma", id.ToString(CultureInfo.InvariantCulture), "Yaratildi", $"{name}; maqsad {targetAmount}");
        tx.Commit(); PersistEncryptedDatabase(); return id;
    }

    public void AddSavingsContribution(int goalId, long amount, DateTime date, string note)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        long target, saved; string name;
        using (var read = c.CreateCommand())
        {
            read.Transaction = tx; read.CommandText = "SELECT Name,TargetAmount,SavedAmount FROM SavingsGoals WHERE Id=$id AND IsActive=1;";
            read.Parameters.AddWithValue("$id", goalId); using var r = read.ExecuteReader();
            if (!r.Read()) throw new InvalidOperationException("Faol jamg'arma maqsadi topilmadi.");
            name = r.GetString(0); target = r.GetInt64(1); saved = r.GetInt64(2);
        }
        if (amount > target - saved) throw new ArgumentException("Kiritilgan summa maqsad qoldig'idan katta.");
        using (var add = c.CreateCommand())
        {
            add.Transaction = tx; add.CommandText = "INSERT INTO SavingsContributions(GoalId,Amount,ContributionDate,Note,CreatedAt) VALUES($g,$a,$d,$n,$now); UPDATE SavingsGoals SET SavedAmount=SavedAmount+$a WHERE Id=$g;";
            add.Parameters.AddWithValue("$g", goalId); add.Parameters.AddWithValue("$a", amount); add.Parameters.AddWithValue("$d", DateKey(date));
            add.Parameters.AddWithValue("$n", note.Trim()); add.Parameters.AddWithValue("$now", UtcNow()); add.ExecuteNonQuery();
        }
        AddAudit(c, tx, "Jamg'arma", goalId.ToString(CultureInfo.InvariantCulture), "Mablag' qo'shildi", $"{name}; +{amount}; {note}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void SetSavingsGoalActive(int id, bool active)
    {
        using var c = OpenConnection(); using var tx = c.BeginTransaction(); using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "UPDATE SavingsGoals SET IsActive=$a WHERE Id=$id;"; cmd.Parameters.AddWithValue("$a", active ? 1 : 0); cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Jamg'arma maqsadi topilmadi.");
        AddAudit(c, tx, "Jamg'arma", id.ToString(CultureInfo.InvariantCulture), active ? "Faollashtirildi" : "Arxivlandi", "");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public List<SavingsGoal> GetSavingsGoals(bool includeInactive = false)
    {
        using var c = OpenConnection(); using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT Id,Name,TargetAmount,SavedAmount,TargetDate,Icon,Color,IsActive FROM SavingsGoals {(includeInactive ? "" : "WHERE IsActive=1")} ORDER BY IsActive DESC,Id DESC;";
        using var r = cmd.ExecuteReader(); var rows = new List<SavingsGoal>();
        while (r.Read()) rows.Add(new SavingsGoal { Id=r.GetInt32(0), Name=r.GetString(1), TargetAmount=r.GetInt64(2), SavedAmount=r.GetInt64(3), TargetDate=r.IsDBNull(4) ? null : DateTime.ParseExact(r.GetString(4),"yyyy-MM-dd",CultureInfo.InvariantCulture), Icon=r.GetString(5), Color=r.GetString(6), IsActive=r.GetInt32(7)==1 });
        return rows;
    }

    public List<Budget> GetBudgets(string monthKey)
    {
        if (!DateTime.TryParseExact(monthKey, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedMonth))
            throw new ArgumentException("Oy yyyy-MM formatida bo‘lsin.", nameof(monthKey));
        using var c=OpenConnection(); using var cmd=c.CreateCommand();
        cmd.CommandText="""
            SELECT b.Id,b.MonthKey,b.CategoryId,COALESCE(c.Name,'Umumiy'),b.LimitAmount,b.AlertPercent,
                   COALESCE((SELECT SUM(e.Amount) FROM Expenses e WHERE substr(e.ExpenseDate,1,7)=b.MonthKey AND (b.CategoryId IS NULL OR e.Category=c.Name)),0)
            FROM Budgets b LEFT JOIN Categories c ON c.Id=b.CategoryId WHERE b.MonthKey=$m ORDER BY b.CategoryId IS NOT NULL,c.Name;
            """;
        cmd.Parameters.AddWithValue("$m",monthKey); using var r=cmd.ExecuteReader(); var rows=new List<Budget>();
        var daysInMonth=DateTime.DaysInMonth(parsedMonth.Year,parsedMonth.Month);
        var elapsed=parsedMonth.Year==DateTime.Today.Year && parsedMonth.Month==DateTime.Today.Month ? DateTime.Today.Day
            : parsedMonth.Date>DateTime.Today.Date ? 0 : daysInMonth;
        var isCurrentMonth = parsedMonth.Year == DateTime.Today.Year && parsedMonth.Month == DateTime.Today.Month;
        var remaining=Math.Max(0,daysInMonth-elapsed+(isCurrentMonth?1:0));
        while(r.Read())
        {
            var item=new Budget { Id=r.GetInt32(0),MonthKey=r.GetString(1),CategoryId=r.IsDBNull(2)?null:r.GetInt32(2),CategoryName=r.GetString(3),LimitAmount=r.GetInt64(4),AlertPercent=r.GetInt32(5),SpentAmount=r.GetInt64(6) };
            item.DaysRemaining=remaining;
            item.DailyAllowance=remaining>0?Math.Max(0,(item.LimitAmount-item.SpentAmount)/remaining):0;
            item.ProjectedEndSpend=elapsed>0?(long)Math.Round(item.SpentAmount*(double)daysInMonth/elapsed,MidpointRounding.AwayFromZero):0;
            if(parsedMonth.Date>DateTime.Today.Date) item.PaceStatus="Hali boshlanmagan";
            else if(item.SpentAmount>item.LimitAmount) item.PaceStatus="Limitdan oshgan";
            else if(item.ProjectedEndSpend>item.LimitAmount) item.PaceStatus="Sur’at yuqori";
            else item.PaceStatus="Rejada";
            rows.Add(item);
        }
        return rows;
    }

    public void SaveBudget(string monthKey,int? categoryId,long limit,int alertPercent)
    {
        if(!DateTime.TryParseExact(monthKey,"yyyy-MM",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))throw new ArgumentException("Oy yyyy-MM formatida bo‘lsin.");
        if(limit<=0||alertPercent<1||alertPercent>1000)throw new ArgumentException("Budjet summasi yoki ogohlantirish foizi noto‘g‘ri.");
        using var c=OpenConnection();using var tx=c.BeginTransaction();using var cmd=c.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO Budgets(MonthKey,CategoryId,LimitAmount,AlertPercent) VALUES($m,$c,$l,$p) ON CONFLICT DO UPDATE SET LimitAmount=excluded.LimitAmount,AlertPercent=excluded.AlertPercent;";
        cmd.Parameters.AddWithValue("$m",monthKey);cmd.Parameters.AddWithValue("$c",categoryId is null?DBNull.Value:categoryId.Value);cmd.Parameters.AddWithValue("$l",limit);cmd.Parameters.AddWithValue("$p",alertPercent);cmd.ExecuteNonQuery();AddAudit(c,tx,"Budjet",monthKey,"Saqlash",$"{categoryId?.ToString()??"Umumiy"}: {limit}; alert {alertPercent}%");tx.Commit(); PersistEncryptedDatabase();
    }

    public List<RecurringTransaction> GetRecurringTransactions(bool includeInactive = true)
    {
        using var c = OpenConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"""
            SELECT r.Id,r.Kind,r.Title,r.Amount,r.CategoryOrSource,r.PaymentMethod,r.AccountId,
                   a.Name,r.FrequencyUnit,r.FrequencyInterval,r.AnchorDay,r.NextDueDate,r.EndDate,r.IsActive
            FROM RecurringTransactions r JOIN Accounts a ON a.Id=r.AccountId
            {(includeInactive ? "" : "WHERE r.IsActive=1")}
            ORDER BY r.IsActive DESC,r.NextDueDate,r.Title COLLATE NOCASE;
            """;
        using var reader = cmd.ExecuteReader();
        var rows = new List<RecurringTransaction>();
        while (reader.Read()) rows.Add(new RecurringTransaction
        {
            Id = reader.GetInt32(0), Kind = reader.GetString(1), Title = reader.GetString(2), Amount = reader.GetInt64(3),
            CategoryOrSource = reader.GetString(4), PaymentMethod = reader.GetString(5), AccountId = reader.GetInt32(6),
            AccountName = reader.GetString(7), FrequencyUnit = reader.GetString(8), FrequencyInterval = reader.GetInt32(9),
            AnchorDay = reader.GetInt32(10),
            NextDueDate = DateTime.ParseExact(reader.GetString(11), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            EndDate = reader.IsDBNull(12) ? null : DateTime.ParseExact(reader.GetString(12), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            IsActive = reader.GetInt32(13) == 1
        });
        return rows;
    }

    public int AddRecurringTransaction(string kind, string title, long amount, string categoryOrSource,
        string paymentMethod, int accountId, string frequencyUnit, int frequencyInterval, DateTime nextDueDate, DateTime? endDate)
    {
        ValidateRecurring(kind, title, amount, categoryOrSource, frequencyUnit, frequencyInterval, nextDueDate, endDate);
        using var c = OpenConnection();
        using var tx = c.BeginTransaction();
        EnsureActiveAccount(c, tx, accountId);
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO RecurringTransactions(Kind,Title,Amount,CategoryOrSource,PaymentMethod,AccountId,FrequencyUnit,FrequencyInterval,AnchorDay,NextDueDate,EndDate,CreatedAt) VALUES($k,$t,$a,$c,$p,$acc,$u,$i,$anchor,$d,$end,$now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$k", kind); cmd.Parameters.AddWithValue("$t", title.Trim()); cmd.Parameters.AddWithValue("$a", amount);
        cmd.Parameters.AddWithValue("$c", categoryOrSource.Trim()); cmd.Parameters.AddWithValue("$p", string.IsNullOrWhiteSpace(paymentMethod) ? "Bank kartasi" : paymentMethod.Trim());
        cmd.Parameters.AddWithValue("$acc", accountId); cmd.Parameters.AddWithValue("$u", frequencyUnit); cmd.Parameters.AddWithValue("$i", frequencyInterval);
        cmd.Parameters.AddWithValue("$anchor", nextDueDate.Day); cmd.Parameters.AddWithValue("$d", DateKey(nextDueDate)); cmd.Parameters.AddWithValue("$end", endDate is null ? DBNull.Value : DateKey(endDate.Value)); cmd.Parameters.AddWithValue("$now", UtcNow());
        var id = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        UpsertRecurringReminder(c, tx, id, title.Trim(), nextDueDate, isActive: true);
        AddAudit(c, tx, "Takroriy reja", id.ToString(CultureInfo.InvariantCulture), "Yaratildi", $"{kind}; {title}; {amount}; {frequencyInterval} {frequencyUnit}; {DateKey(nextDueDate)}");
        tx.Commit(); PersistEncryptedDatabase(); return id;
    }

    public void UpdateRecurringTransaction(int id, string kind, string title, long amount, string categoryOrSource,
        string paymentMethod, int accountId, string frequencyUnit, int frequencyInterval, DateTime nextDueDate, DateTime? endDate)
    {
        ValidateRecurring(kind, title, amount, categoryOrSource, frequencyUnit, frequencyInterval, nextDueDate, endDate);
        using var c = OpenConnection(); using var tx = c.BeginTransaction(); EnsureActiveAccount(c, tx, accountId); using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "UPDATE RecurringTransactions SET Kind=$k,Title=$t,Amount=$a,CategoryOrSource=$c,PaymentMethod=$p,AccountId=$acc,FrequencyUnit=$u,FrequencyInterval=$i,AnchorDay=$anchor,NextDueDate=$d,EndDate=$end WHERE Id=$id;";
        cmd.Parameters.AddWithValue("$k", kind); cmd.Parameters.AddWithValue("$t", title.Trim()); cmd.Parameters.AddWithValue("$a", amount);
        cmd.Parameters.AddWithValue("$c", categoryOrSource.Trim()); cmd.Parameters.AddWithValue("$p", string.IsNullOrWhiteSpace(paymentMethod) ? "Bank kartasi" : paymentMethod.Trim());
        cmd.Parameters.AddWithValue("$acc", accountId); cmd.Parameters.AddWithValue("$u", frequencyUnit); cmd.Parameters.AddWithValue("$i", frequencyInterval);
        cmd.Parameters.AddWithValue("$anchor", nextDueDate.Day); cmd.Parameters.AddWithValue("$d", DateKey(nextDueDate)); cmd.Parameters.AddWithValue("$end", endDate is null ? DBNull.Value : DateKey(endDate.Value)); cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Takroriy reja topilmadi.");
        bool isActive;
        using (var state = c.CreateCommand())
        {
            state.Transaction = tx; state.CommandText = "SELECT IsActive FROM RecurringTransactions WHERE Id=$id;"; state.Parameters.AddWithValue("$id", id);
            isActive = Convert.ToInt32(state.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
        }
        UpsertRecurringReminder(c, tx, id, title.Trim(), nextDueDate, isActive);
        AddAudit(c, tx, "Takroriy reja", id.ToString(CultureInfo.InvariantCulture), "Tahrirlandi", $"{kind}; {title}; {amount}; {DateKey(nextDueDate)}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void SetRecurringTransactionActive(int id, bool active)
    {
        using var c = OpenConnection(); using var tx = c.BeginTransaction(); using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "UPDATE RecurringTransactions SET IsActive=$a WHERE Id=$id;";
        cmd.Parameters.AddWithValue("$a", active ? 1 : 0); cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Takroriy reja topilmadi.");
        string reminderTitle;
        DateTime reminderDate;
        DateTime? reminderEndDate;
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx; q.CommandText = "SELECT Title,NextDueDate,EndDate FROM RecurringTransactions WHERE Id=$id;"; q.Parameters.AddWithValue("$id", id);
            using var r = q.ExecuteReader();
            if (!r.Read()) throw new InvalidOperationException("Takroriy reja topilmadi.");
            reminderTitle = r.GetString(0);
            reminderDate = DateTime.ParseExact(r.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            reminderEndDate = r.IsDBNull(2) ? null : DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        if (active && reminderEndDate is DateTime end && reminderDate.Date > end.Date)
            throw new InvalidOperationException("Bu rejaning amal qilish muddati tugagan. Avval rejani tahrirlab, tugash sanasini yangilang.");
        UpsertRecurringReminder(c, tx, id, reminderTitle, reminderDate, active);
        AddAudit(c, tx, "Takroriy reja", id.ToString(CultureInfo.InvariantCulture), active ? "Faollashtirildi" : "To‘xtatildi", "");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public string PostRecurringTransaction(int id)
    {
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        string kind, title, category, payment, frequencyUnit, dateKey, endKey;
        long amount; int accountId, frequencyInterval, anchorDay;
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT Kind,Title,Amount,CategoryOrSource,PaymentMethod,AccountId,FrequencyUnit,FrequencyInterval,AnchorDay,NextDueDate,COALESCE(EndDate,'') FROM RecurringTransactions WHERE Id=$id AND IsActive=1;";
            q.Parameters.AddWithValue("$id", id); using var r = q.ExecuteReader();
            if (!r.Read()) throw new InvalidOperationException("Faol takroriy reja topilmadi.");
            kind = r.GetString(0); title = r.GetString(1); amount = r.GetInt64(2); category = r.GetString(3); payment = r.GetString(4);
            accountId = r.GetInt32(5); frequencyUnit = r.GetString(6); frequencyInterval = r.GetInt32(7); anchorDay = r.GetInt32(8); dateKey = r.GetString(9); endKey = r.GetString(10);
        }
        var dueDate = DateTime.ParseExact(dateKey, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        EnsureActiveAccount(c, tx, accountId);
        if (dueDate.Date > DateTime.Today) throw new InvalidOperationException("Bu to‘lov sanasi hali kelmagan. Kelganda tasdiqlab kiriting.");
        if (!string.IsNullOrEmpty(endKey) && DateTime.ParseExact(endKey, "yyyy-MM-dd", CultureInfo.InvariantCulture).Date < dueDate.Date)
            throw new InvalidOperationException("Takroriy rejaning amal qilish muddati tugagan.");
        using (var existing = c.CreateCommand())
        {
            existing.Transaction = tx; existing.CommandText = "SELECT 1 FROM RecurringOccurrences WHERE RecurringId=$id AND OccurrenceDate=$d LIMIT 1;";
            existing.Parameters.AddWithValue("$id", id); existing.Parameters.AddWithValue("$d", dateKey);
            if (existing.ExecuteScalar() is not null) throw new InvalidOperationException("Bu sana uchun to‘lov avval kiritilgan.");
        }
        int entityId;
        if (kind == "Xarajat")
        {
            using var insert = c.CreateCommand(); insert.Transaction = tx;
            insert.CommandText = "INSERT INTO Expenses(Amount,Category,PaymentMethod,ExpenseDate,Note,CreatedAt,AccountId) VALUES($a,$c,$p,$d,$n,$now,$acc); SELECT last_insert_rowid();";
            insert.Parameters.AddWithValue("$a", amount); insert.Parameters.AddWithValue("$c", category); insert.Parameters.AddWithValue("$p", payment);
            insert.Parameters.AddWithValue("$d", dateKey); insert.Parameters.AddWithValue("$n", "Takroriy reja: " + title); insert.Parameters.AddWithValue("$now", UtcNow()); insert.Parameters.AddWithValue("$acc", accountId);
            entityId = Convert.ToInt32(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
            InsertAccountTransaction(c, tx, accountId, -amount, "Expense", entityId, "Takroriy reja: " + title, dueDate);
        }
        else
        {
            using var insert = c.CreateCommand(); insert.Transaction = tx;
            insert.CommandText = "INSERT INTO Incomes(Amount,Source,AccountId,IncomeDate,Note,CreatedAt) VALUES($a,$s,$acc,$d,$n,$now); SELECT last_insert_rowid();";
            insert.Parameters.AddWithValue("$a", amount); insert.Parameters.AddWithValue("$s", category); insert.Parameters.AddWithValue("$acc", accountId);
            insert.Parameters.AddWithValue("$d", dateKey); insert.Parameters.AddWithValue("$n", "Takroriy reja: " + title); insert.Parameters.AddWithValue("$now", UtcNow());
            entityId = Convert.ToInt32(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
            InsertAccountTransaction(c, tx, accountId, amount, "Income", entityId, "Takroriy reja: " + title, dueDate);
        }
        using (var occurrence = c.CreateCommand())
        {
            occurrence.Transaction = tx;
            occurrence.CommandText = "INSERT INTO RecurringOccurrences(RecurringId,OccurrenceDate,Kind,EntityId,CreatedAt) VALUES($r,$d,$k,$e,$now);";
            occurrence.Parameters.AddWithValue("$r", id); occurrence.Parameters.AddWithValue("$d", dateKey); occurrence.Parameters.AddWithValue("$k", kind);
            occurrence.Parameters.AddWithValue("$e", entityId); occurrence.Parameters.AddWithValue("$now", UtcNow()); occurrence.ExecuteNonQuery();
        }
        var next = AdvanceRecurringDate(dueDate, frequencyUnit, frequencyInterval, anchorDay);
        var shouldStop = !string.IsNullOrEmpty(endKey) && next.Date > DateTime.ParseExact(endKey, "yyyy-MM-dd", CultureInfo.InvariantCulture).Date;
        using (var update = c.CreateCommand())
        {
            update.Transaction = tx; update.CommandText = "UPDATE RecurringTransactions SET NextDueDate=$d,IsActive=$active WHERE Id=$id;";
            update.Parameters.AddWithValue("$d", DateKey(next)); update.Parameters.AddWithValue("$active", shouldStop ? 0 : 1); update.Parameters.AddWithValue("$id", id); update.ExecuteNonQuery();
        }
        UpsertRecurringReminder(c, tx, id, title, next, isActive: !shouldStop);
        AddAudit(c, tx, kind, entityId.ToString(CultureInfo.InvariantCulture), "Takroriy rejadan kiritildi", $"Reja #{id}; {title}; {amount}; {dateKey}");
        tx.Commit(); PersistEncryptedDatabase();
        return $"{kind} tasdiqlandi: {Money.Format(amount)} · {dueDate:dd.MM.yyyy}";
    }

    public List<CategoryRule> GetCategoryRules()
    {
        using var c = OpenConnection(); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT r.Id,r.MatchText,r.MatchMode,c.Name,r.Priority,r.IsActive FROM CategoryRules r JOIN Categories c ON c.Id=r.CategoryId ORDER BY r.IsActive DESC,r.Priority DESC,r.Id;";
        using var reader = cmd.ExecuteReader(); var rows = new List<CategoryRule>();
        while (reader.Read()) rows.Add(new CategoryRule { Id=reader.GetInt32(0), MatchText=reader.GetString(1), MatchMode=reader.GetString(2), CategoryName=reader.GetString(3), Priority=reader.GetInt32(4), IsActive=reader.GetInt32(5)==1 });
        return rows;
    }

    public void AddCategoryRule(string matchText, string matchMode, int categoryId, int priority)
    {
        if (string.IsNullOrWhiteSpace(matchText)) throw new ArgumentException("Qidiriladigan matnni kiriting.");
        if (matchMode is not ("Tarkibida" or "Boshlanishi" or "Aniq")) throw new ArgumentException("Moslik turi noto‘g‘ri.");
        if (priority < 1 || priority > 10000) throw new ArgumentOutOfRangeException(nameof(priority));
        using var c=OpenConnection(); using var tx=c.BeginTransaction();
        using (var categoryCheck=c.CreateCommand()) { categoryCheck.Transaction=tx; categoryCheck.CommandText="SELECT 1 FROM Categories WHERE Id=$id AND IsActive=1;"; categoryCheck.Parameters.AddWithValue("$id",categoryId); if(categoryCheck.ExecuteScalar() is null) throw new InvalidOperationException("Faol kategoriya tanlang."); }
        using var cmd=c.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO CategoryRules(MatchText,MatchMode,CategoryId,Priority,CreatedAt) VALUES($m,$t,$c,$p,$now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$m",matchText.Trim()); cmd.Parameters.AddWithValue("$t",matchMode); cmd.Parameters.AddWithValue("$c",categoryId); cmd.Parameters.AddWithValue("$p",priority); cmd.Parameters.AddWithValue("$now",UtcNow());
        var id=Convert.ToInt32(cmd.ExecuteScalar(),CultureInfo.InvariantCulture);
        AddAudit(c,tx,"Kategoriya qoidasi",id.ToString(CultureInfo.InvariantCulture),"Yaratildi",$"{matchText}; {matchMode}; kategoriya ID {categoryId}; ustuvorlik {priority}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void SetCategoryRuleActive(int id, bool active)
    {
        using var c=OpenConnection(); using var tx=c.BeginTransaction(); using var cmd=c.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="UPDATE CategoryRules SET IsActive=$a WHERE Id=$id;"; cmd.Parameters.AddWithValue("$a",active?1:0); cmd.Parameters.AddWithValue("$id",id);
        if(cmd.ExecuteNonQuery()==0) throw new InvalidOperationException("Kategoriya qoidasi topilmadi.");
        AddAudit(c,tx,"Kategoriya qoidasi",id.ToString(CultureInfo.InvariantCulture),active?"Faollashtirildi":"O‘chirildi","");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public string? SuggestCategoryForText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        using var c=OpenConnection(); using var cmd=c.CreateCommand();
        cmd.CommandText="SELECT r.MatchText,r.MatchMode,c.Name FROM CategoryRules r JOIN Categories c ON c.Id=r.CategoryId WHERE r.IsActive=1 AND c.IsActive=1 ORDER BY r.Priority DESC,r.Id;";
        using var reader=cmd.ExecuteReader();
        while(reader.Read())
        {
            var pattern=reader.GetString(0).Trim(); var mode=reader.GetString(1); var category=reader.GetString(2);
            var normalized=text.Trim();
            var match=mode switch { "Aniq"=>string.Equals(normalized,pattern,StringComparison.OrdinalIgnoreCase), "Boshlanishi"=>normalized.StartsWith(pattern,StringComparison.OrdinalIgnoreCase), _=>normalized.Contains(pattern,StringComparison.OrdinalIgnoreCase) };
            if(match) return category;
        }
        return null;
    }

    public CashflowForecastSummary GetCashflowForecast(int days)
    {
        if (days is not (30 or 90 or 180 or 365)) throw new ArgumentOutOfRangeException(nameof(days));
        var from = DateTime.Today; var to = from.AddDays(days - 1);
        var activeAccounts = GetAccounts();
        var activeAccountIds = activeAccounts.Select(a => a.Id).ToHashSet();
        var summary = new CashflowForecastSummary { FromDate=from, ToDate=to, StartingBalance=activeAccounts.Sum(a=>a.Balance) };
        foreach (var recurring in GetRecurringTransactions(false).Where(x => activeAccountIds.Contains(x.AccountId)))
        {
            var due = recurring.NextDueDate.Date;
            while (due <= to && (recurring.EndDate is null || due <= recurring.EndDate.Value.Date))
            {
                if (due >= from)
                {
                    var signed = recurring.Kind == "Daromad" ? recurring.Amount : -recurring.Amount;
                    summary.Entries.Add(new CashflowForecastEntry { Date=due, Title=recurring.Title, Kind=recurring.Kind, Amount=signed, Source=$"Takroriy reja · {recurring.AccountName}" });
                }
                due = AdvanceRecurringDate(due, recurring.FrequencyUnit, recurring.FrequencyInterval, recurring.AnchorDay);
            }
        }
        foreach (var loan in GetLoans(accrueInterest: false).Where(x=>!x.IsClosed && activeAccountIds.Contains(x.AccountId)))
        {
            foreach (var payment in CalculateSchedule(loan).Where(x=>x.DueDate.Date>=from && x.DueDate.Date<=to))
            {
                summary.Entries.Add(new CashflowForecastEntry { Date=payment.DueDate.Date, Title=$"Kredit: {loan.Name}", Kind="Kredit to‘lovi", Amount=-payment.Payment, Source=$"Kredit · {loan.AccountName}" });
            }
        }
        summary.Entries = summary.Entries.OrderBy(x=>x.Date).ThenBy(x=>x.Kind=="Daromad"?0:1).ToList();
        var balance = summary.StartingBalance; var lowest = balance; var lowestDate = from;
        foreach (var entry in summary.Entries)
        {
            balance = checked(balance + entry.Amount); entry.BalanceAfter = balance;
            if (balance < lowest) { lowest=balance; lowestDate=entry.Date; }
        }
        summary.ProjectedBalance=balance; summary.LowestBalance=lowest; summary.LowestBalanceDate=lowestDate;
        return summary;
    }

    public BankImportResult ImportBankTransactions(IEnumerable<BankImportRow> sourceRows, string sourceFile)
    {
        var allRows = sourceRows.ToList();
        var rows = allRows.Where(x=>x.IsValid && !x.IsDuplicate).ToList();
        var result = new BankImportResult
        {
            DuplicatesSkipped = allRows.Count(x=>x.IsDuplicate),
            InvalidSkipped = allRows.Count(x=>!x.IsValid)
        };
        if (rows.Count==0) return result;
        using var c=OpenConnection(); using var tx=c.BeginTransaction();
        foreach (var row in rows)
        {
            if (row.Amount <= 0 || row.Kind is not ("Xarajat" or "Daromad") || string.IsNullOrWhiteSpace(row.Fingerprint)
                || !string.Equals(row.Fingerprint, BankCsvParser.CreateFingerprint(row), StringComparison.Ordinal))
                throw new InvalidDataException($"CSV {row.RowNumber}-qatori noto‘g‘ri yoki preview ma'lumoti o‘zgargan. Previewni qayta oling.");
            EnsureActiveAccount(c, tx, row.AccountId);
            using (var duplicate=c.CreateCommand())
            {
                duplicate.Transaction=tx; duplicate.CommandText="SELECT 1 FROM ImportedTransactions WHERE Fingerprint=$f LIMIT 1;";
                duplicate.Parameters.AddWithValue("$f",row.Fingerprint);
                if(duplicate.ExecuteScalar() is not null){result.DuplicatesSkipped++;continue;}
            }
            var delta = row.Kind=="Daromad" ? row.Amount : -row.Amount;
            int? matchedId=null;
            long candidateCount;
            long exactDescriptionCount = 0;
            using (var candidates=c.CreateCommand())
            {
                candidates.Transaction=tx;
                candidates.CommandText="SELECT COUNT(*) FROM AccountTransactions WHERE AccountId=$a AND Delta=$d AND TransactionDate BETWEEN $from AND $to AND Type IN ('Expense','Income') AND IsReconciled=0;";
                candidates.Parameters.AddWithValue("$a",row.AccountId); candidates.Parameters.AddWithValue("$d",delta);
                candidates.Parameters.AddWithValue("$from",DateKey(row.TransactionDate.AddDays(-2))); candidates.Parameters.AddWithValue("$to",DateKey(row.TransactionDate.AddDays(2)));
                candidateCount=Convert.ToInt64(candidates.ExecuteScalar(),CultureInfo.InvariantCulture);
            }
            // Amount/date alone are not enough to reconcile a bank statement safely.
            // Require an exact, non-empty description match; otherwise skip for manual review.
            if (candidateCount > 0 && !string.IsNullOrWhiteSpace(row.Description))
            {
                using var exact=c.CreateCommand(); exact.Transaction=tx;
                exact.CommandText="SELECT COUNT(*) FROM AccountTransactions WHERE AccountId=$a AND Delta=$d AND TransactionDate BETWEEN $from AND $to AND Type IN ('Expense','Income') AND IsReconciled=0 AND lower(trim(Note))=lower(trim($note));";
                exact.Parameters.AddWithValue("$a",row.AccountId); exact.Parameters.AddWithValue("$d",delta);
                exact.Parameters.AddWithValue("$from",DateKey(row.TransactionDate.AddDays(-2))); exact.Parameters.AddWithValue("$to",DateKey(row.TransactionDate.AddDays(2)));
                exact.Parameters.AddWithValue("$note",row.Description.Trim());
                exactDescriptionCount=Convert.ToInt64(exact.ExecuteScalar(),CultureInfo.InvariantCulture);
            }
            if (candidateCount > 0 && exactDescriptionCount != 1)
            {
                result.AmbiguousSkipped++;
                AddAudit(c,tx,"Bank reconciliation",row.Fingerprint,"Mos yozuvni tasdiqlash uchun tavsif yetarli emas — import o'tkazib yuborildi",$"{row.TransactionDate:yyyy-MM-dd}; {row.Kind}; {row.Amount}; {row.AccountName}; ehtimoliy mosliklar: {candidateCount}; aniq tavsif mosligi: {exactDescriptionCount}");
                continue;
            }
            if (candidateCount > 0 && exactDescriptionCount == 1)
            {
                using var match=c.CreateCommand(); match.Transaction=tx;
                match.CommandText="SELECT Id FROM AccountTransactions WHERE AccountId=$a AND Delta=$d AND TransactionDate BETWEEN $from AND $to AND Type IN ('Expense','Income') AND IsReconciled=0 AND lower(trim(Note))=lower(trim($note)) LIMIT 1;";
                match.Parameters.AddWithValue("$a",row.AccountId); match.Parameters.AddWithValue("$d",delta);
                match.Parameters.AddWithValue("$from",DateKey(row.TransactionDate.AddDays(-2))); match.Parameters.AddWithValue("$to",DateKey(row.TransactionDate.AddDays(2)));
                match.Parameters.AddWithValue("$note",row.Description.Trim());
                var value=match.ExecuteScalar(); if(value is not null && value is not DBNull) matchedId=Convert.ToInt32(value,CultureInfo.InvariantCulture);
                if (matchedId is null)
                {
                    result.AmbiguousSkipped++;
                    AddAudit(c,tx,"Bank reconciliation",row.Fingerprint,"Mos yozuv topilmadi — import o'tkazib yuborildi","Moslik qayta tekshiruvda yo‘qoldi.");
                    continue;
                }
            }
            if(matchedId is int ledgerId)
            {
                using var mark=c.CreateCommand(); mark.Transaction=tx; mark.CommandText="UPDATE AccountTransactions SET IsReconciled=1 WHERE Id=$id;"; mark.Parameters.AddWithValue("$id",ledgerId); mark.ExecuteNonQuery();
                AddAudit(c,tx,"Bank reconciliation",ledgerId.ToString(CultureInfo.InvariantCulture),"Bank ko‘chirmasi bilan moslandi",$"{row.TransactionDate:yyyy-MM-dd}; {row.Kind}; {row.Amount}; {row.AccountName}; {Path.GetFileName(sourceFile)}");
                result.MatchedAndReconciled++;
            }
            else
            {
                int entityId;
                if(row.Kind=="Xarajat")
                {
                    using var insert=c.CreateCommand(); insert.Transaction=tx;
                    insert.CommandText="INSERT INTO Expenses(Amount,Category,PaymentMethod,ExpenseDate,Note,CreatedAt,AccountId) VALUES($a,$cat,$p,$d,$n,$now,$acc); SELECT last_insert_rowid();";
                    insert.Parameters.AddWithValue("$a",row.Amount); insert.Parameters.AddWithValue("$cat",row.CategoryOrSource); insert.Parameters.AddWithValue("$p",row.PaymentMethod); insert.Parameters.AddWithValue("$d",DateKey(row.TransactionDate)); insert.Parameters.AddWithValue("$n",row.Description); insert.Parameters.AddWithValue("$now",UtcNow()); insert.Parameters.AddWithValue("$acc",row.AccountId);
                    entityId=Convert.ToInt32(insert.ExecuteScalar(),CultureInfo.InvariantCulture);
                    InsertAccountTransaction(c,tx,row.AccountId,-row.Amount,"Expense",entityId,row.Description,row.TransactionDate);
                }
                else
                {
                    using var insert=c.CreateCommand(); insert.Transaction=tx;
                    insert.CommandText="INSERT INTO Incomes(Amount,Source,AccountId,IncomeDate,Note,CreatedAt) VALUES($a,$s,$acc,$d,$n,$now); SELECT last_insert_rowid();";
                    insert.Parameters.AddWithValue("$a",row.Amount); insert.Parameters.AddWithValue("$s",row.CategoryOrSource); insert.Parameters.AddWithValue("$acc",row.AccountId); insert.Parameters.AddWithValue("$d",DateKey(row.TransactionDate)); insert.Parameters.AddWithValue("$n",row.Description); insert.Parameters.AddWithValue("$now",UtcNow());
                    entityId=Convert.ToInt32(insert.ExecuteScalar(),CultureInfo.InvariantCulture);
                    InsertAccountTransaction(c,tx,row.AccountId,row.Amount,"Income",entityId,row.Description,row.TransactionDate);
                }
                using var reconcile=c.CreateCommand(); reconcile.Transaction=tx; reconcile.CommandText="UPDATE AccountTransactions SET IsReconciled=1 WHERE Type IN ('Expense','Income') AND ReferenceId=$id;"; reconcile.Parameters.AddWithValue("$id",entityId); reconcile.ExecuteNonQuery();
                AddAudit(c,tx,row.Kind,entityId.ToString(CultureInfo.InvariantCulture),"Bank CSV orqali import qilindi",$"{row.TransactionDate:yyyy-MM-dd}; {row.Amount}; {row.AccountName}; {sourceFile}");
                result.Added++;
            }
            using (var saved=c.CreateCommand())
            {
                saved.Transaction=tx; saved.CommandText="INSERT OR IGNORE INTO ImportedTransactions(Fingerprint,ImportedAt,SourceFile) VALUES($f,$d,$s);";
                saved.Parameters.AddWithValue("$f",row.Fingerprint); saved.Parameters.AddWithValue("$d",UtcNow()); saved.Parameters.AddWithValue("$s",Path.GetFileName(sourceFile)); saved.ExecuteNonQuery();
            }
        }
        AddAudit(c,tx,"Bank import",Path.GetFileName(sourceFile),"Yakunlandi",$"Yangi: {result.Added}; moslandi: {result.MatchedAndReconciled}; takror: {result.DuplicatesSkipped}");
        tx.Commit(); PersistEncryptedDatabase(); return result;
    }

    public void ExportTransactionsCsv(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Eksport fayl manzili bo‘sh.", nameof(path));
        var fullPath = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(folder)) Directory.CreateDirectory(folder);

        using var c = OpenConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT e.ExpenseDate AS TransactionDate,'Xarajat' AS Kind,e.Amount AS Amount,
                   COALESCE(a.Name,'Hisob tanlanmagan') AS AccountName,e.Category AS Category,
                   e.PaymentMethod AS PaymentMethod,e.Note AS Note
            FROM Expenses e LEFT JOIN Accounts a ON a.Id=e.AccountId
            UNION ALL
            SELECT i.IncomeDate AS TransactionDate,'Daromad' AS Kind,i.Amount AS Amount,
                   COALESCE(a.Name,'Hisob tanlanmagan') AS AccountName,i.Source AS Category,
                   '—' AS PaymentMethod,i.Note AS Note
            FROM Incomes i LEFT JOIN Accounts a ON a.Id=i.AccountId
            ORDER BY TransactionDate DESC,Kind;
            """;

        static string Csv(string? value)
        {
            var text = value ?? string.Empty;
            return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        var tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var writer = new StreamWriter(tempPath, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("Sana,Turi,Summa_UZS,Hisob,Kategoriya,To‘lov_usuli,Izoh");
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var date = reader.GetString(0);
                    var kind = reader.GetString(1);
                    var amount = reader.GetInt64(2).ToString(CultureInfo.InvariantCulture);
                    var account = reader.GetString(3);
                    var category = reader.GetString(4);
                    var payment = reader.GetString(5);
                    var note = reader.GetString(6);
                    writer.WriteLine(string.Join(",", new[] { Csv(date), Csv(kind), amount, Csv(account), Csv(category), Csv(payment), Csv(note) }));
                }
            }
            if (File.Exists(fullPath)) File.Replace(tempPath, fullPath, null);
            else File.Move(tempPath, fullPath);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void UpsertRecurringReminder(SqliteConnection c, SqliteTransaction tx, int recurringId, string title, DateTime dueDate, bool isActive)
    {
        int? reminderId = null;
        var reminderTime = "09:00";
        using (var find = c.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = "SELECT Id,ReminderTime FROM Reminders WHERE LinkedEntityType='Recurring' AND LinkedEntityId=$id ORDER BY Id DESC LIMIT 1;";
            find.Parameters.AddWithValue("$id", recurringId);
            using var reader = find.ExecuteReader();
            if (reader.Read()) { reminderId = reader.GetInt32(0); reminderTime = reader.GetString(1); }
        }
        if (reminderId is int existingId)
        {
            using var update = c.CreateCommand(); update.Transaction = tx;
            update.CommandText = "UPDATE Reminders SET Kind='Takroriy to‘lov',Title=$t,DueDate=$d,LastNotifiedDate=NULL,IsActive=$a WHERE Id=$id;";
            update.Parameters.AddWithValue("$t", title); update.Parameters.AddWithValue("$d", DateKey(dueDate));
            update.Parameters.AddWithValue("$a", isActive ? 1 : 0); update.Parameters.AddWithValue("$id", existingId); update.ExecuteNonQuery();
        }
        else if (isActive)
        {
            InsertReminder(c, tx, "Takroriy to‘lov", title, dueDate, reminderTime, "Recurring", recurringId);
        }
    }

    private static void EnsureActiveAccount(SqliteConnection c, SqliteTransaction tx, int accountId)
    {
        using var cmd=c.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="SELECT 1 FROM Accounts WHERE Id=$id AND IsActive=1 LIMIT 1;"; cmd.Parameters.AddWithValue("$id",accountId);
        if(cmd.ExecuteScalar() is null) throw new InvalidOperationException("Faol hisob tanlang.");
    }

    private static void ValidateRecurring(string kind,string title,long amount,string categoryOrSource,string frequencyUnit,int frequencyInterval,DateTime nextDueDate,DateTime? endDate)
    {
        if(kind is not ("Xarajat" or "Daromad")) throw new ArgumentException("Reja turi noto‘g‘ri.");
        if(string.IsNullOrWhiteSpace(title)||string.IsNullOrWhiteSpace(categoryOrSource)) throw new ArgumentException("Nomi va kategoriya/manbani kiriting.");
        if(amount<=0) throw new ArgumentOutOfRangeException(nameof(amount));
        if(frequencyUnit is not ("Kun" or "Hafta" or "Oy" or "Yil")||frequencyInterval<1||frequencyInterval>365) throw new ArgumentException("Takrorlanish davri noto‘g‘ri.");
        if(endDate is not null && endDate.Value.Date<nextDueDate.Date) throw new ArgumentException("Tugash sanasi keyingi to‘lov sanasidan oldin bo‘lmasin.");
    }

    private static DateTime AdvanceRecurringDate(DateTime date, string unit, int interval, int anchorDay)
    {
        if (unit == "Kun") return date.AddDays(interval);
        if (unit == "Hafta") return date.AddDays(checked(interval * 7));
        var target = unit switch
        {
            "Oy" => date.AddMonths(interval),
            "Yil" => date.AddYears(interval),
            _ => throw new InvalidOperationException("Takrorlanish birligi noto‘g‘ri.")
        };
        var day = Math.Clamp(anchorDay, 1, DateTime.DaysInMonth(target.Year, target.Month));
        return new DateTime(target.Year, target.Month, day, date.Hour, date.Minute, date.Second, date.Kind);
    }

    public List<Debt> GetDebts(bool accrue=true)
    {
        using var c=OpenConnection();if(accrue){AccrueDebtInterest(c);PersistEncryptedDatabase();}
        using var cmd=c.CreateCommand();cmd.CommandText="""
            SELECT d.Id,d.Direction,d.Counterparty,d.Title,d.StartDate,
                   COALESCE((SELECT t.InterestMode FROM DebtTranches t WHERE t.DebtId=d.Id ORDER BY t.Id LIMIT 1),'Foizsiz'),
                   COALESCE((SELECT t.AnnualRate FROM DebtTranches t WHERE t.DebtId=d.Id ORDER BY t.Id LIMIT 1),0),
                   COALESCE((SELECT t.OneTimeRate FROM DebtTranches t WHERE t.DebtId=d.Id ORDER BY t.Id LIMIT 1),0),
                   COALESCE((SELECT t.TermMonths FROM DebtTranches t WHERE t.DebtId=d.Id ORDER BY t.Id LIMIT 1),0),d.AccountId,a.Name,
                   COALESCE((SELECT SUM(t.PrincipalOutstanding) FROM DebtTranches t WHERE t.DebtId=d.Id),0),
                   COALESCE((SELECT SUM(t.InterestOutstanding) FROM DebtTranches t WHERE t.DebtId=d.Id),0),d.Notes,d.IsClosed
            FROM Debts d JOIN Accounts a ON a.Id=d.AccountId ORDER BY d.IsClosed,d.StartDate DESC,d.Id DESC;
            """;using var r=cmd.ExecuteReader();var rows=new List<Debt>();while(r.Read())rows.Add(new Debt{Id=r.GetInt32(0),Direction=r.GetString(1),Counterparty=r.GetString(2),Title=r.GetString(3),StartDate=DateTime.ParseExact(r.GetString(4),"yyyy-MM-dd",CultureInfo.InvariantCulture),InterestMode=r.GetString(5),AnnualRate=(decimal)r.GetDouble(6),OneTimeRate=(decimal)r.GetDouble(7),TermMonths=r.GetInt32(8),AccountId=r.GetInt32(9),AccountName=r.GetString(10),PrincipalOutstanding=r.GetInt64(11),InterestOutstanding=r.GetInt64(12),Notes=r.GetString(13),IsClosed=r.GetInt32(14)==1});return rows;
    }

    public int AddDebt(string direction,string counterparty,string title,long amount,DateTime startDate,int accountId,string interestMode,decimal annualRate,decimal oneTimeRate,int termMonths,string notes,string reminderTime)
    {
        if(amount<=0||string.IsNullOrWhiteSpace(counterparty))throw new ArgumentException("Qarz summasi va odam/tashkilot nomini kiriting.");
        if(direction is not("Olingan" or "Berilgan"))throw new ArgumentException("Qarz yo‘nalishi noto‘g‘ri.");
        if(annualRate < 0 || oneTimeRate < 0 || termMonths < 0 || interestMode is not ("Foizsiz" or "Yillik" or "Bir martalik")) throw new ArgumentException("Qarz foizi yoki muddati noto‘g‘ri.");
        using var c=OpenConnection();using var tx=c.BeginTransaction();
        using var cmd=c.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO Debts(Direction,Counterparty,Title,StartDate,AccountId,Notes,CreatedAt) VALUES($d,$c,$t,$s,$a,$n,$now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$d",direction);cmd.Parameters.AddWithValue("$c",counterparty.Trim());cmd.Parameters.AddWithValue("$t",title.Trim());cmd.Parameters.AddWithValue("$s",DateKey(startDate));cmd.Parameters.AddWithValue("$a",accountId);cmd.Parameters.AddWithValue("$n",notes);cmd.Parameters.AddWithValue("$now",UtcNow());var id=Convert.ToInt32(cmd.ExecuteScalar(),CultureInfo.InvariantCulture);
        AddDebtTrancheCore(c,tx,id,amount,startDate,interestMode,annualRate,oneTimeRate,termMonths,notes);
        InsertAccountTransaction(c,tx,accountId,direction=="Olingan"?amount:-amount,direction=="Olingan"?"Qarz olindi":"Qarz berildi",id,counterparty,startDate);
        AddAudit(c,tx,"Qarz",id.ToString(CultureInfo.InvariantCulture),"Yaratildi",$"{direction}; {counterparty}; {amount}");
        if(termMonths > 0) InsertReminder(c,tx,"Qarz muddati",$"{title} — {counterparty}",startDate.AddMonths(termMonths),reminderTime,"Debt",id);
        tx.Commit(); PersistEncryptedDatabase();return id;
    }

    public void AddDebtTranche(int debtId,int accountId,long amount,DateTime date,bool inheritTerms,string interestMode,decimal annualRate,decimal oneTimeRate,int termMonths,string notes,string reminderTime)
    {
        if(amount<=0)throw new ArgumentOutOfRangeException(nameof(amount));using var c=OpenConnection();using var tx=c.BeginTransaction();
        string direction="";
        using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT Direction FROM Debts WHERE Id=$id AND IsClosed=0;";q.Parameters.AddWithValue("$id",debtId);using var r=q.ExecuteReader();if(!r.Read())throw new InvalidOperationException("Faol qarz topilmadi.");direction=r.GetString(0);}
        if(inheritTerms){using var q=c.CreateCommand();q.Transaction=tx;q.CommandText="SELECT InterestMode,AnnualRate,OneTimeRate,TermMonths FROM DebtTranches WHERE DebtId=$id ORDER BY Id DESC LIMIT 1;";q.Parameters.AddWithValue("$id",debtId);using var r=q.ExecuteReader();if(r.Read()){interestMode=r.GetString(0);annualRate=(decimal)r.GetDouble(1);oneTimeRate=(decimal)r.GetDouble(2);termMonths=r.GetInt32(3);}}
        AddDebtTrancheCore(c,tx,debtId,amount,date,interestMode,annualRate,oneTimeRate,termMonths,notes);
        InsertAccountTransaction(c,tx,accountId,direction=="Olingan"?amount:-amount,direction=="Olingan"?"Qarz qo‘shimcha olindi":"Qarz qo‘shimcha berildi",debtId,notes,date);
        if (termMonths > 0) InsertReminder(c, tx, "Qarz muddati", notes, date.AddMonths(termMonths), reminderTime, "Debt", debtId);
        AddAudit(c,tx,"Qarz",debtId.ToString(CultureInfo.InvariantCulture),"Qo‘shimcha summa",$"{amount}; {interestMode}; {annualRate}%");tx.Commit(); PersistEncryptedDatabase();
    }

    public void RecordDebtPayment(int debtId,int accountId,long amount,DateTime date,string note)
    {
        if(amount<=0)throw new ArgumentOutOfRangeException(nameof(amount));using var c=OpenConnection();using var tx=c.BeginTransaction();
        AccrueDebtInterest(c,tx,debtId);
        string direction="";using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT Direction FROM Debts WHERE Id=$id;";q.Parameters.AddWithValue("$id",debtId);direction=Convert.ToString(q.ExecuteScalar(),CultureInfo.InvariantCulture)??throw new InvalidOperationException("Qarz topilmadi.");}
        long interest=0,principal=0;
        using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT COALESCE(SUM(InterestOutstanding),0),COALESCE(SUM(PrincipalOutstanding),0) FROM DebtTranches WHERE DebtId=$id;";q.Parameters.AddWithValue("$id",debtId);using var r=q.ExecuteReader();r.Read();interest=r.GetInt64(0);principal=r.GetInt64(1);}
        if(amount>interest+principal)throw new InvalidOperationException("To‘lov qolgan qarzdan ko‘p. Ortiqcha summani alohida yangi operatsiya sifatida kiriting.");
        var interestPaid=Math.Min(amount,interest);var principalPaid=amount-interestPaid;var leftInterest=interestPaid;var leftPrincipal=principalPaid;
        using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText="SELECT Id,InterestOutstanding,PrincipalOutstanding FROM DebtTranches WHERE DebtId=$id ORDER BY Id;";q.Parameters.AddWithValue("$id",debtId);using var r=q.ExecuteReader();var parts=new List<(int id,long i,long p)>();while(r.Read())parts.Add((r.GetInt32(0),r.GetInt64(1),r.GetInt64(2)));r.Close();foreach(var part in parts){var i=Math.Min(leftInterest,part.i);leftInterest-=i;var p=Math.Min(leftPrincipal,part.p);leftPrincipal-=p;using var u=c.CreateCommand();u.Transaction=tx;u.CommandText="UPDATE DebtTranches SET InterestOutstanding=InterestOutstanding-$i,PrincipalOutstanding=PrincipalOutstanding-$p WHERE Id=$id;";u.Parameters.AddWithValue("$i",i);u.Parameters.AddWithValue("$p",p);u.Parameters.AddWithValue("$id",part.id);u.ExecuteNonQuery();}}
        using(var ins=c.CreateCommand()){ins.Transaction=tx;ins.CommandText="INSERT INTO DebtPayments(DebtId,AccountId,Amount,InterestPart,PrincipalPart,PaymentDate,Note,CreatedAt) VALUES($d,$a,$v,$i,$p,$dt,$n,$now);";ins.Parameters.AddWithValue("$d",debtId);ins.Parameters.AddWithValue("$a",accountId);ins.Parameters.AddWithValue("$v",amount);ins.Parameters.AddWithValue("$i",interestPaid);ins.Parameters.AddWithValue("$p",principalPaid);ins.Parameters.AddWithValue("$dt",DateKey(date));ins.Parameters.AddWithValue("$n",note);ins.Parameters.AddWithValue("$now",UtcNow());ins.ExecuteNonQuery();}
        InsertAccountTransaction(c,tx,accountId,direction=="Olingan"?-amount:amount,direction=="Olingan"?"Olingan qarz qaytarildi":"Berilgan qarz qaytdi",debtId,note,date);
        if (direction == "Olingan" && interestPaid > 0)
        {
            using var interestExpense = c.CreateCommand();
            interestExpense.Transaction = tx;
            interestExpense.CommandText = "INSERT INTO Expenses(Amount,Category,PaymentMethod,ExpenseDate,Note,CreatedAt,AccountId,AffectsBalance,IsSystemGenerated) VALUES($v,'Qarz foizi',$method,$d,$n,$now,$a,0,1);";
            interestExpense.Parameters.AddWithValue("$method", GetAccountKind(c, tx, accountId));
            interestExpense.Parameters.AddWithValue("$v", interestPaid);
            interestExpense.Parameters.AddWithValue("$d", DateKey(date));
            interestExpense.Parameters.AddWithValue("$n", $"{debtId}-qarz foizi: {note}");
            interestExpense.Parameters.AddWithValue("$now", UtcNow());
            interestExpense.Parameters.AddWithValue("$a", accountId);
            interestExpense.ExecuteNonQuery();
        }
        using(var close=c.CreateCommand()){close.Transaction=tx;close.CommandText="UPDATE Debts SET IsClosed=CASE WHEN (SELECT COALESCE(SUM(PrincipalOutstanding+InterestOutstanding),0) FROM DebtTranches WHERE DebtId=$id)=0 THEN 1 ELSE 0 END WHERE Id=$id;";close.Parameters.AddWithValue("$id",debtId);close.ExecuteNonQuery();}
        using (var reminders = c.CreateCommand())
        {
            reminders.Transaction = tx;
            reminders.CommandText = "UPDATE Reminders SET IsActive=0 WHERE LinkedEntityType='Debt' AND LinkedEntityId=$id AND EXISTS(SELECT 1 FROM Debts WHERE Id=$id AND IsClosed=1);";
            reminders.Parameters.AddWithValue("$id", debtId);
            reminders.ExecuteNonQuery();
        }
        AddAudit(c,tx,"Qarz",debtId.ToString(CultureInfo.InvariantCulture),"To‘lov qayd etildi",$"Jami {amount}; foiz {interestPaid}; asosiy {principalPaid}");tx.Commit(); PersistEncryptedDatabase();
    }

    public List<Loan> GetLoans() => GetLoans(accrueInterest: true);

    private List<Loan> GetLoans(bool accrueInterest)
    {
        using var c = OpenConnection();
        if (accrueInterest && AccrueLoanInterest(c)) PersistEncryptedDatabase();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT l.Id,l.Name,l.Lender,l.OriginalPrincipal,l.PrincipalOutstanding,l.InterestOutstanding,
                   l.AnnualRate,l.TermMonths,l.RemainingMonths,l.RepaymentType,l.StartDate,l.NextPaymentDate,
                   l.AccountId,a.Name,l.IsClosed
            FROM Loans l JOIN Accounts a ON a.Id=l.AccountId
            ORDER BY l.IsClosed,l.NextPaymentDate;
            """;
        using var r = cmd.ExecuteReader();
        var rows = new List<Loan>();
        while (r.Read())
        {
            var loan = new Loan
            {
                Id = r.GetInt32(0), Name = r.GetString(1), Lender = r.GetString(2),
                OriginalPrincipal = r.GetInt64(3), PrincipalOutstanding = r.GetInt64(4),
                InterestOutstanding = r.GetInt64(5), AnnualRate = (decimal)r.GetDouble(6),
                TermMonths = r.GetInt32(7), RemainingMonths = r.GetInt32(8),
                RepaymentType = r.GetString(9),
                StartDate = DateTime.ParseExact(r.GetString(10), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                NextPaymentDate = DateTime.ParseExact(r.GetString(11), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                AccountId = r.GetInt32(12), AccountName = r.GetString(13), IsClosed = r.GetInt32(14) == 1
            };
            loan.MonthlyPayment = CalculateSchedule(loan).FirstOrDefault()?.Payment ?? 0;
            rows.Add(loan);
        }
        return rows;
    }

    public int AddLoan(string name,string lender,long principal,decimal annualRate,int months,string repaymentType,DateTime startDate,int accountId,string reminderTime)
    {
        if(string.IsNullOrWhiteSpace(name) || principal<=0 || months<=0 || annualRate<0 || repaymentType is not ("Annuitet" or "Differensial"))throw new ArgumentException("Kredit nomi, summasi, muddati, foizi yoki to‘lov usuli noto‘g‘ri.");
        using var c=OpenConnection();using var tx=c.BeginTransaction();using var cmd=c.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO Loans(Name,Lender,OriginalPrincipal,PrincipalOutstanding,AnnualRate,TermMonths,RemainingMonths,RepaymentType,StartDate,NextPaymentDate,LastAccrualDate,InterestOutstanding,AccountId,CreatedAt) VALUES($n,$l,$p,$p,$r,$m,$m,$t,$s,$next,$s,0,$a,$now); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$n",name.Trim());cmd.Parameters.AddWithValue("$l",lender.Trim());cmd.Parameters.AddWithValue("$p",principal);cmd.Parameters.AddWithValue("$r",(double)annualRate);cmd.Parameters.AddWithValue("$m",months);cmd.Parameters.AddWithValue("$t",repaymentType);cmd.Parameters.AddWithValue("$s",DateKey(startDate));cmd.Parameters.AddWithValue("$next",DateKey(startDate.AddMonths(1)));cmd.Parameters.AddWithValue("$a",accountId);cmd.Parameters.AddWithValue("$now",UtcNow());var id=Convert.ToInt32(cmd.ExecuteScalar(),CultureInfo.InvariantCulture);
        InsertAccountTransaction(c,tx,accountId,principal,"Kredit olindi",id,name,startDate);
        InsertReminder(c,tx,"Kredit to'lovi",$"{name} — {lender}",startDate.AddMonths(1),reminderTime,"Loan",id);
        AddAudit(c,tx,"Kredit",id.ToString(CultureInfo.InvariantCulture),"Yaratildi",$"{name}; {principal}; {annualRate}%; {months} oy; {repaymentType}");tx.Commit(); PersistEncryptedDatabase();return id;
    }

    public List<LoanScheduleRow> CalculateSchedule(Loan loan)
    {
        var rows=new List<LoanScheduleRow>();if(loan.PrincipalOutstanding<=0||loan.RemainingMonths<=0)return rows;
        var balance = loan.PrincipalOutstanding;
        var months = loan.RemainingMonths;
        var carryInterest = loan.InterestOutstanding;
        var monthlyRate = (double)loan.AnnualRate / 1200d;
        var fixedPrincipal = loan.RepaymentType == "Differensial" ? (double)balance / months : 0d;
        var fixedPayment = monthlyRate == 0d
            ? (long)Math.Ceiling((double)balance / months)
            : (long)Math.Round(balance * monthlyRate / (1d - Math.Pow(1d + monthlyRate, -months)), MidpointRounding.AwayFromZero);
        for (var i = 1; i <= months && balance > 0; i++)
        {
            var monthlyInterest = (long)Math.Round(balance * monthlyRate, MidpointRounding.AwayFromZero);
            var carried = i == 1 ? carryInterest : 0;
            var interest = monthlyInterest + carried;
            long principal;
            if (loan.RepaymentType == "Differensial")
                principal = i == months ? balance : Math.Min(balance, (long)Math.Round(fixedPrincipal, MidpointRounding.AwayFromZero));
            else
                principal = Math.Min(balance, Math.Max(0, fixedPayment - monthlyInterest));
            var paymentTotal = principal + interest;
            balance -= principal;
            rows.Add(new LoanScheduleRow { Number = i, DueDate = (loan.NextPaymentDate ?? loan.StartDate.AddMonths(1)).AddMonths(i - 1), Payment = paymentTotal, Interest = interest, Principal = principal, Remaining = balance });
        }
        return rows;
    }

    public void RecordLoanPayment(int loanId, int paymentAccountId, long amount, DateTime date, string paymentType, string strategy, string note)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        using var c = OpenConnection();
        using var tx = c.BeginTransaction();

        Loan loan;
        string lastAccrualDate;
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = """
                SELECT Id,Name,Lender,OriginalPrincipal,PrincipalOutstanding,InterestOutstanding,AnnualRate,
                       TermMonths,RemainingMonths,RepaymentType,StartDate,NextPaymentDate,LastAccrualDate,
                       AccountId,(SELECT Name FROM Accounts WHERE Id=Loans.AccountId),IsClosed
                FROM Loans WHERE Id=$id;
                """;
            q.Parameters.AddWithValue("$id", loanId);
            using var r = q.ExecuteReader();
            if (!r.Read()) throw new InvalidOperationException("Kredit topilmadi.");
            lastAccrualDate = r.GetString(12);
            loan = new Loan
            {
                Id = r.GetInt32(0), Name = r.GetString(1), Lender = r.GetString(2),
                OriginalPrincipal = r.GetInt64(3), PrincipalOutstanding = r.GetInt64(4),
                InterestOutstanding = r.GetInt64(5), AnnualRate = (decimal)r.GetDouble(6),
                TermMonths = r.GetInt32(7), RemainingMonths = r.GetInt32(8), RepaymentType = r.GetString(9),
                StartDate = DateTime.ParseExact(r.GetString(10), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                NextPaymentDate = DateTime.ParseExact(r.GetString(11), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                AccountId = r.GetInt32(13), AccountName = r.GetString(14), IsClosed = r.GetInt32(15) == 1
            };
        }
        if (loan.IsClosed) throw new InvalidOperationException("Kredit yopilgan.");
        loan.MonthlyPayment = CalculateSchedule(loan).FirstOrDefault()?.Payment ?? 0;
        if (paymentType is not ("Reja bo'yicha" or "Muddatidan oldin"))
            throw new ArgumentException("To'lov turi noto'g'ri.");
        if (strategy is not ("Muddatni qisqartirish" or "Oylik to'lovni kamaytirish"))
            throw new ArgumentException("Muddatidan oldingi to'lov strategiyasi noto'g'ri.");

        var lastDate = DateTime.ParseExact(lastAccrualDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var days = Math.Max(0, (date.Date - lastDate.Date).Days);
        var newlyAccrued = (long)Math.Round(loan.PrincipalOutstanding * (double)loan.AnnualRate / 100d * days / 365d, MidpointRounding.AwayFromZero);
        var interestDue = checked(loan.InterestOutstanding + newlyAccrued);
        loan.InterestOutstanding = interestDue;
        var scheduledPayment = CalculateSchedule(loan).FirstOrDefault()?.Payment ?? 0;
        var fullScheduledPaymentMade = paymentType != "Reja bo'yicha" || amount >= scheduledPayment;
        var interestPaid = Math.Min(amount, interestDue);
        var principalPaid = amount - interestPaid;
        if (principalPaid > loan.PrincipalOutstanding)
            throw new InvalidOperationException("To'lov foiz va asosiy qarzning jami qoldig'idan ko'p.");

        using (var ins = c.CreateCommand())
        {
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO LoanPayments(LoanId,AccountId,Amount,InterestPart,PrincipalPart,PaymentType,Strategy,PaymentDate,Note,CreatedAt) VALUES($l,$a,$v,$i,$p,$t,$s,$d,$n,$now);";
            ins.Parameters.AddWithValue("$l", loanId); ins.Parameters.AddWithValue("$a", paymentAccountId);
            ins.Parameters.AddWithValue("$v", amount); ins.Parameters.AddWithValue("$i", interestPaid);
            ins.Parameters.AddWithValue("$p", principalPaid); ins.Parameters.AddWithValue("$t", paymentType);
            ins.Parameters.AddWithValue("$s", strategy); ins.Parameters.AddWithValue("$d", DateKey(date));
            ins.Parameters.AddWithValue("$n", note); ins.Parameters.AddWithValue("$now", UtcNow()); ins.ExecuteNonQuery();
        }

        InsertAccountTransaction(c, tx, paymentAccountId, -amount,
            paymentType == "Muddatidan oldin" ? "Kredit muddatidan oldin to'landi" : "Kredit to'lovi", loanId, note, date);

        if (interestPaid > 0)
        {
            using var exp = c.CreateCommand();
            exp.Transaction = tx;
            exp.CommandText = "INSERT INTO Expenses(Amount,Category,PaymentMethod,ExpenseDate,Note,CreatedAt,AccountId,AffectsBalance,IsSystemGenerated) VALUES($v,'Kredit foizi',$method,$d,$n,$now,$a,0,1);";
            exp.Parameters.AddWithValue("$method", GetAccountKind(c, tx, paymentAccountId));
            exp.Parameters.AddWithValue("$v", interestPaid);
            exp.Parameters.AddWithValue("$d", DateKey(date));
            exp.Parameters.AddWithValue("$n", $"{loan.Name} foiz to'lovi");
            exp.Parameters.AddWithValue("$now", UtcNow());
            exp.Parameters.AddWithValue("$a", paymentAccountId);
            exp.ExecuteNonQuery();
        }

        var remaining = loan.PrincipalOutstanding - principalPaid;
        var accruedRemaining = interestDue - interestPaid;
        var remainingMonths = loan.RemainingMonths;
        if (paymentType == "Reja bo'yicha" && fullScheduledPaymentMade) remainingMonths = Math.Max(0, remainingMonths - 1);
        else if (paymentType == "Muddatidan oldin" && strategy == "Muddatni qisqartirish")
        {
            if (loan.RepaymentType == "Differensial")
            {
                var scheduledPrincipal = Math.Max(1, (long)Math.Ceiling((double)loan.OriginalPrincipal / Math.Max(1, loan.TermMonths)));
                remainingMonths = remaining <= 0 ? 0 : (int)Math.Ceiling((double)remaining / scheduledPrincipal);
            }
            else remainingMonths = EstimateMonths(remaining, loan.AnnualRate, Math.Max(1, loan.MonthlyPayment));
        }
        var closed = remaining == 0 && accruedRemaining == 0;
        var currentNextDue = loan.NextPaymentDate ?? date.AddMonths(1);
        var nextDue = paymentType == "Reja bo'yicha" && fullScheduledPaymentMade ? currentNextDue.AddMonths(1) : currentNextDue;

        using (var upd = c.CreateCommand())
        {
            upd.Transaction = tx;
            upd.CommandText = "UPDATE Loans SET PrincipalOutstanding=$p,InterestOutstanding=$i,RemainingMonths=$m,IsClosed=$c,NextPaymentDate=$n,LastAccrualDate=$last WHERE Id=$id;";
            upd.Parameters.AddWithValue("$p", remaining); upd.Parameters.AddWithValue("$i", accruedRemaining);
            upd.Parameters.AddWithValue("$m", remainingMonths); upd.Parameters.AddWithValue("$c", closed ? 1 : 0);
            upd.Parameters.AddWithValue("$n", DateKey(nextDue)); upd.Parameters.AddWithValue("$last", DateKey(date));
            upd.Parameters.AddWithValue("$id", loanId); upd.ExecuteNonQuery();
        }

        var reminderTitle = $"{loan.Name} — {loan.Lender}";
        var reminderTime = "09:00";
        using (var oldRem = c.CreateCommand())
        {
            oldRem.Transaction = tx;
            oldRem.CommandText = "SELECT ReminderTime FROM Reminders WHERE IsActive=1 AND (LinkedEntityType='Loan' AND LinkedEntityId=$id OR (LinkedEntityType IS NULL AND Kind=$kind AND Title=$title)) ORDER BY Id DESC LIMIT 1;";
            oldRem.Parameters.AddWithValue("$id", loanId);
            oldRem.Parameters.AddWithValue("$kind", "Kredit to'lovi");
            oldRem.Parameters.AddWithValue("$title", reminderTitle);
            var value = oldRem.ExecuteScalar();
            if (value is string text && !string.IsNullOrWhiteSpace(text)) reminderTime = text;
        }
        using (var oldRem = c.CreateCommand())
        {
            oldRem.Transaction = tx;
            oldRem.CommandText = "UPDATE Reminders SET IsActive=0 WHERE IsActive=1 AND (LinkedEntityType='Loan' AND LinkedEntityId=$id OR (LinkedEntityType IS NULL AND Kind=$kind AND Title=$title));";
            oldRem.Parameters.AddWithValue("$id", loanId);
            oldRem.Parameters.AddWithValue("$kind", "Kredit to'lovi");
            oldRem.Parameters.AddWithValue("$title", reminderTitle);
            oldRem.ExecuteNonQuery();
        }
        if (!closed) InsertReminder(c, tx, "Kredit to'lovi", reminderTitle, nextDue, reminderTime, "Loan", loanId);
        AddAudit(c, tx, "Kredit", loanId.ToString(CultureInfo.InvariantCulture), "To'lov",
            $"Jami {amount}; foiz {interestPaid}; asosiy {principalPaid}; foiz qoldig'i {accruedRemaining}; {strategy}; reja to'lovi to'liq={fullScheduledPaymentMade}");
        tx.Commit();
        PersistEncryptedDatabase();
    }

    public List<AccountTransactionEntry> GetAccountTransactions(int limit = 1000)
    {
        using var c = OpenConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT t.Id, a.Name, t.Type, t.Delta, t.TransactionDate, t.Note, t.IsReconciled
            FROM AccountTransactions t JOIN Accounts a ON a.Id=t.AccountId
            ORDER BY t.Id DESC LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10000));
        using var r = cmd.ExecuteReader();
        var rows = new List<AccountTransactionEntry>();
        while (r.Read()) rows.Add(new AccountTransactionEntry
        {
            Id = r.GetInt32(0), AccountName = r.GetString(1), Type = r.GetString(2),
            Delta = r.GetInt64(3), TransactionDate = DateTime.ParseExact(r.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Note = r.GetString(5), IsReconciled = r.GetInt32(6) == 1
        });
        return rows;
    }

    public List<DebtPaymentEntry> GetDebtPayments(int limit = 1000)
    {
        using var c = OpenConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT p.Id, d.Direction, d.Counterparty, a.Name, p.Amount, p.InterestPart,
                   p.PrincipalPart, p.PaymentDate, p.Note
            FROM DebtPayments p JOIN Debts d ON d.Id=p.DebtId JOIN Accounts a ON a.Id=p.AccountId
            ORDER BY p.Id DESC LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10000));
        using var r = cmd.ExecuteReader();
        var rows = new List<DebtPaymentEntry>();
        while (r.Read()) rows.Add(new DebtPaymentEntry
        {
            Id = r.GetInt32(0), Direction = r.GetString(1), Counterparty = r.GetString(2), AccountName = r.GetString(3),
            Amount = r.GetInt64(4), InterestPart = r.GetInt64(5), PrincipalPart = r.GetInt64(6),
            PaymentDate = DateTime.ParseExact(r.GetString(7), "yyyy-MM-dd", CultureInfo.InvariantCulture), Note = r.GetString(8)
        });
        return rows;
    }

    public List<LoanPaymentEntry> GetLoanPayments(int limit = 1000)
    {
        using var c = OpenConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT p.Id, l.Name, l.Lender, a.Name, p.Amount, p.InterestPart, p.PrincipalPart,
                   p.PaymentType, p.PaymentDate, p.Note
            FROM LoanPayments p JOIN Loans l ON l.Id=p.LoanId JOIN Accounts a ON a.Id=p.AccountId
            ORDER BY p.Id DESC LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10000));
        using var r = cmd.ExecuteReader();
        var rows = new List<LoanPaymentEntry>();
        while (r.Read()) rows.Add(new LoanPaymentEntry
        {
            Id = r.GetInt32(0), LoanName = r.GetString(1), Lender = r.GetString(2), AccountName = r.GetString(3),
            Amount = r.GetInt64(4), InterestPart = r.GetInt64(5), PrincipalPart = r.GetInt64(6),
            PaymentType = r.GetString(7), PaymentDate = DateTime.ParseExact(r.GetString(8), "yyyy-MM-dd", CultureInfo.InvariantCulture), Note = r.GetString(9)
        });
        return rows;
    }

    public List<AuditEntry> GetAudit(int limit=500)
    {
        using var c=OpenConnection();using var cmd=c.CreateCommand();cmd.CommandText="SELECT Id,CreatedAt,EntityType,EntityId,Action,Details FROM AuditLog ORDER BY Id DESC LIMIT $l;";cmd.Parameters.AddWithValue("$l",limit);using var r=cmd.ExecuteReader();var rows=new List<AuditEntry>();while(r.Read())rows.Add(new AuditEntry{Id=r.GetInt32(0),CreatedAt=DateTime.Parse(r.GetString(1),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind).ToLocalTime(),EntityType=r.GetString(2),EntityId=r.GetString(3),Action=r.GetString(4),Details=r.GetString(5)});return rows;
    }

    public void AddReminder(string kind,string title,DateTime dueDate,TimeSpan time)
    {
        using var c=OpenConnection();using var tx=c.BeginTransaction();
        InsertReminder(c,tx,kind,title,dueDate,time.ToString(@"hh\:mm"));
        AddAudit(c,tx,"Eslatma",title,"Yaratildi",$"{kind}; {DateKey(dueDate)} {time.ToString(@"hh\:mm", CultureInfo.InvariantCulture)}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void UpdateReminder(int id, string title, DateTime dueDate, string reminderTime)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Eslatma nomini kiriting.");
        if (!TimeSpan.TryParseExact(reminderTime, @"hh\:mm", CultureInfo.InvariantCulture, out var parsed) || parsed < TimeSpan.Zero || parsed >= TimeSpan.FromDays(1))
            throw new ArgumentException("Eslatma vaqti HH:mm formatida bo'lsin.");
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "UPDATE Reminders SET Title=$t,DueDate=$d,ReminderTime=$time,LastNotifiedDate=NULL WHERE Id=$id;";
        cmd.Parameters.AddWithValue("$t", title.Trim()); cmd.Parameters.AddWithValue("$d", DateKey(dueDate));
        cmd.Parameters.AddWithValue("$time", parsed.ToString(@"hh\:mm", CultureInfo.InvariantCulture)); cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Eslatma topilmadi.");
        AddAudit(c, tx, "Eslatma", id.ToString(CultureInfo.InvariantCulture), "Tahrirlandi", $"{title}; {DateKey(dueDate)} {parsed.ToString(@"hh\:mm", CultureInfo.InvariantCulture)}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public void SetReminderActive(int id, bool active)
    {
        using var c = OpenConnection(); using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "UPDATE Reminders SET IsActive=$a WHERE Id=$id;";
        cmd.Parameters.AddWithValue("$a", active ? 1 : 0); cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Eslatma topilmadi.");
        AddAudit(c, tx, "Eslatma", id.ToString(CultureInfo.InvariantCulture), active ? "Faollashtirildi" : "O'chirildi", "");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public List<Reminder> GetDueReminders(DateTime now)
    {
        using var c=OpenConnection();using var cmd=c.CreateCommand();cmd.CommandText="SELECT Id,Kind,Title,DueDate,ReminderTime,IsActive,LastNotifiedDate FROM Reminders WHERE IsActive=1 AND DueDate <= $to;";cmd.Parameters.AddWithValue("$to",DateKey(now.Date.AddDays(3)));using var r=cmd.ExecuteReader();var rows=new List<Reminder>();while(r.Read())rows.Add(new Reminder{Id=r.GetInt32(0),Kind=r.GetString(1),Title=r.GetString(2),DueDate=DateTime.ParseExact(r.GetString(3),"yyyy-MM-dd",CultureInfo.InvariantCulture),ReminderTime=r.GetString(4),IsActive=r.GetInt32(5)==1,LastNotifiedDate=r.IsDBNull(6)?null:DateTime.ParseExact(r.GetString(6),"yyyy-MM-dd",CultureInfo.InvariantCulture)});return rows;
    }

    public void MarkReminderNotified(int id,DateTime date)
    {
        using var c = OpenConnection();
        using var tx = c.BeginTransaction();
        string kind = ""; string title = ""; DateTime dueDate = date;
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx; q.CommandText = "SELECT Kind,Title,DueDate FROM Reminders WHERE Id=$id;"; q.Parameters.AddWithValue("$id", id);
            using var r = q.ExecuteReader(); if (r.Read()) { kind = r.GetString(0); title = r.GetString(1); dueDate = DateTime.ParseExact(r.GetString(2), "yyyy-MM-dd", CultureInfo.InvariantCulture); }
        }
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            if (kind == "Takroriy xarajat" && dueDate.Date <= date.Date)
            {
                var nextDue = dueDate;
                do { nextDue = nextDue.AddMonths(1); } while (nextDue.Date <= date.Date);
                cmd.CommandText = "UPDATE Reminders SET LastNotifiedDate=$d,DueDate=$next WHERE Id=$id;";
                cmd.Parameters.AddWithValue("$next", DateKey(nextDue));
            }
            else cmd.CommandText = "UPDATE Reminders SET LastNotifiedDate=$d WHERE Id=$id;";
            cmd.Parameters.AddWithValue("$d", DateKey(date));
            cmd.Parameters.AddWithValue("$id", id); cmd.ExecuteNonQuery();
        }
        AddAudit(c, tx, "Eslatma", id.ToString(CultureInfo.InvariantCulture), "Bildirishnoma yuborildi", $"{kind}; {title}; {DateKey(date)}");
        tx.Commit(); PersistEncryptedDatabase();
    }

    public List<Reminder> GetAllReminders()
    {
        using var c=OpenConnection();using var cmd=c.CreateCommand();cmd.CommandText="SELECT Id,Kind,Title,DueDate,ReminderTime,IsActive,LastNotifiedDate FROM Reminders ORDER BY DueDate;";using var r=cmd.ExecuteReader();var rows=new List<Reminder>();while(r.Read())rows.Add(new Reminder{Id=r.GetInt32(0),Kind=r.GetString(1),Title=r.GetString(2),DueDate=DateTime.ParseExact(r.GetString(3),"yyyy-MM-dd",CultureInfo.InvariantCulture),ReminderTime=r.GetString(4),IsActive=r.GetInt32(5)==1,LastNotifiedDate=r.IsDBNull(6)?null:DateTime.ParseExact(r.GetString(6),"yyyy-MM-dd",CultureInfo.InvariantCulture)});return rows;
    }

    public string? EnsureDailyBackup(bool force=false)
    {
        Directory.CreateDirectory(BackupFolder);
        var date = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var existing = Directory.GetFiles(BackupFolder, $"MyFinance_{date}_*.mfbak").OrderByDescending(File.GetCreationTimeUtc).FirstOrDefault();
        if (existing is not null && !force) return null;
        var path = Path.Combine(BackupFolder, $"MyFinance_{DateTime.Now:yyyy-MM-dd_HHmmss}.mfbak");
        var tempDb = Path.Combine(Path.GetTempPath(), "myfinance-backup-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tempDb, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString()))
            { dest.Open(); _anchor!.BackupDatabase(dest); }
            var plain = File.ReadAllBytes(tempDb);
            try { File.WriteAllBytes(path, _security.Encrypt(plain)); }
            finally { CryptographicOperations.ZeroMemory(plain); }
            RotateBackups(30);
            return path;
        }
        finally { TryDelete(tempDb); }
    }

    public List<string> ListBackups() => Directory.Exists(BackupFolder)
        ? Directory.GetFiles(BackupFolder, "MyFinance_*.mfbak").OrderByDescending(File.GetCreationTimeUtc).ToList()
        : new();

    public void RestoreBackup(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Zaxira topilmadi.", path);
        var plain = _security.Decrypt(File.ReadAllBytes(path));
        var tempDb = Path.Combine(Path.GetTempPath(), "myfinance-restore-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            File.WriteAllBytes(tempDb, plain);
            using (var test = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tempDb, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                test.Open(); using var cmd = test.CreateCommand(); cmd.CommandText = "PRAGMA integrity_check;";
                if (!string.Equals(Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture), "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Zaxira bazasi yaxlitlik tekshiruvidan o'tmadi.");
            }
            var safetyPath = EnsureDailyBackup(true);
            using (var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tempDb, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            { source.Open(); source.BackupDatabase(_anchor!); }
            // A backup created by an earlier app version may not contain additive 1.4.0 tables.
            using (var migrated = OpenConnection())
            using (var schema = migrated.CreateCommand())
            {
                schema.CommandText = "PRAGMA foreign_keys=ON;" + SchemaSql;
                schema.ExecuteNonQuery();
                EnsureExpenseColumns(migrated);
                EnsureLoanColumns(migrated);
                EnsureReminderColumns(migrated);
                EnsurePlanningColumns(migrated);
                SeedDefaults(migrated);
                MigrateOldExpensesToAccountLedger(migrated);
            }
            PersistEncryptedDatabase();
            using var auditConn = OpenConnection(); using var tx = auditConn.BeginTransaction();
            AddAudit(auditConn, tx, "Zaxira", path, "Tiklandi", $"Oldingi holat nusxasi: {safetyPath}"); tx.Commit(); PersistEncryptedDatabase();
        }
        finally { CryptographicOperations.ZeroMemory(plain); TryDelete(tempDb); }
    }

    private void RotateBackups(int keep)
    {
        foreach(var file in ListBackups().Skip(keep)){try{File.Delete(file);}catch(IOException){}}
    }

    private static void InsertReminder(SqliteConnection c,SqliteTransaction tx,string kind,string title,DateTime dueDate,string time,string? linkedEntityType=null,int? linkedEntityId=null)
    {
        using var cmd=c.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO Reminders(Kind,Title,DueDate,ReminderTime,LinkedEntityType,LinkedEntityId,CreatedAt) VALUES($k,$t,$d,$time,$entityType,$entityId,$now);";
        cmd.Parameters.AddWithValue("$k",kind);cmd.Parameters.AddWithValue("$t",title);cmd.Parameters.AddWithValue("$d",DateKey(dueDate));
        cmd.Parameters.AddWithValue("$time",time);cmd.Parameters.AddWithValue("$entityType",linkedEntityType is null?DBNull.Value:linkedEntityType);
        cmd.Parameters.AddWithValue("$entityId",linkedEntityId is null?DBNull.Value:linkedEntityId.Value);
        cmd.Parameters.AddWithValue("$now",UtcNow());cmd.ExecuteNonQuery();
    }

    private static void AddDebtTrancheCore(SqliteConnection c,SqliteTransaction tx,int debtId,long amount,DateTime date,string mode,decimal annualRate,decimal oneTimeRate,int months,string notes)
    {
        var interest=mode=="Bir martalik"?(long)Math.Round(amount*(double)oneTimeRate/100d,MidpointRounding.AwayFromZero):0;
        using var cmd=c.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO DebtTranches(DebtId,Amount,PrincipalOutstanding,InterestOutstanding,InterestMode,AnnualRate,OneTimeRate,TermMonths,StartDate,LastAccrualDate,Notes) VALUES($d,$a,$a,$i,$m,$r,$o,$t,$s,$s,$n);";
        cmd.Parameters.AddWithValue("$d",debtId);cmd.Parameters.AddWithValue("$a",amount);cmd.Parameters.AddWithValue("$i",interest);cmd.Parameters.AddWithValue("$m",mode);cmd.Parameters.AddWithValue("$r",(double)annualRate);cmd.Parameters.AddWithValue("$o",(double)oneTimeRate);cmd.Parameters.AddWithValue("$t",months);cmd.Parameters.AddWithValue("$s",DateKey(date));cmd.Parameters.AddWithValue("$n",notes);cmd.ExecuteNonQuery();
    }

    private static void AccrueDebtInterest(SqliteConnection c,SqliteTransaction? tx=null,int? debtId=null)
    {
        if (tx is null) { using var ownTx=c.BeginTransaction(); AccrueDebtInterest(c,ownTx,debtId); ownTx.Commit(); return; }
        var parts=new List<(int id,long principal,long interest,double rate,string mode,DateTime last)>();using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=$"SELECT Id,PrincipalOutstanding,InterestOutstanding,AnnualRate,InterestMode,LastAccrualDate FROM DebtTranches {(debtId is null?"":"WHERE DebtId=$d")};";if(debtId is not null)q.Parameters.AddWithValue("$d",debtId.Value);using var r=q.ExecuteReader();while(r.Read())parts.Add((r.GetInt32(0),r.GetInt64(1),r.GetInt64(2),r.GetDouble(3),r.GetString(4),DateTime.ParseExact(r.GetString(5),"yyyy-MM-dd",CultureInfo.InvariantCulture)));}
        foreach(var p in parts){var days=(DateTime.Today-p.last.Date).Days;if(days<=0)continue;long add=p.mode=="Yillik"&&p.principal>0?(long)Math.Round(p.principal*p.rate/100d*days/365d,MidpointRounding.AwayFromZero):0;using var u=c.CreateCommand();u.Transaction=tx;u.CommandText="UPDATE DebtTranches SET InterestOutstanding=InterestOutstanding+$i,LastAccrualDate=$d WHERE Id=$id;";u.Parameters.AddWithValue("$i",add);u.Parameters.AddWithValue("$d",DateKey(DateTime.Today));u.Parameters.AddWithValue("$id",p.id);u.ExecuteNonQuery();if(add>0)AddAudit(c,tx,"Qarz bo'lagi",p.id.ToString(CultureInfo.InvariantCulture),"Foiz hisoblandi",$"{add} UZS; {days} kun; {p.rate}% yillik");}
    }

    private static bool AccrueLoanInterest(SqliteConnection c)
    {
        var today = DateTime.Today;
        var loans = new List<(int Id, long Principal, long Interest, double Rate, DateTime LastDate)>();
        using (var query = c.CreateCommand())
        {
            query.CommandText = "SELECT Id,PrincipalOutstanding,InterestOutstanding,AnnualRate,LastAccrualDate FROM Loans WHERE IsClosed=0 AND PrincipalOutstanding>0;";
            using var reader = query.ExecuteReader();
            while (reader.Read())
                loans.Add((reader.GetInt32(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetDouble(3), DateTime.ParseExact(reader.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }
        var changed = false;
        using var tx = c.BeginTransaction();
        foreach (var loan in loans)
        {
            var days = (today - loan.LastDate.Date).Days;
            if (days <= 0) continue;
            var added = (long)Math.Round(loan.Principal * loan.Rate / 100d * days / 365d, MidpointRounding.AwayFromZero);
            using var update = c.CreateCommand(); update.Transaction = tx;
            update.CommandText = "UPDATE Loans SET InterestOutstanding=InterestOutstanding+$interest,LastAccrualDate=$today WHERE Id=$id;";
            update.Parameters.AddWithValue("$interest", added);
            update.Parameters.AddWithValue("$today", DateKey(today));
            update.Parameters.AddWithValue("$id", loan.Id);
            update.ExecuteNonQuery();
            if (added > 0) AddAudit(c, tx, "Kredit", loan.Id.ToString(CultureInfo.InvariantCulture), "Foiz hisoblandi", $"{added} UZS; {days} kun; {loan.Rate}% yillik");
            changed = true;
        }
        tx.Commit();
        return changed;
    }

    private static int EstimateMonths(long balance,decimal annualRate,long fixedPayment)
    {
        if(balance<=0)return 0;var rate=(double)annualRate/1200d;if(fixedPayment<=balance*rate)return 600;var months=0;var remaining=(double)balance;while(remaining>0&&months<600){var interest=remaining*rate;remaining-=Math.Max(1,fixedPayment-interest);months++;}return Math.Max(1,months);
    }

    private static string GetAccountKind(SqliteConnection c, SqliteTransaction tx, int accountId)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT Kind FROM Accounts WHERE Id=$id;"; cmd.Parameters.AddWithValue("$id", accountId);
        return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "Bank kartasi";
    }

    private static void InsertAccountTransaction(SqliteConnection c,SqliteTransaction tx,int accountId,long delta,string type,int? referenceId,string note,DateTime date)
    {
        using var cmd=c.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO AccountTransactions(AccountId,Delta,Type,ReferenceId,Note,TransactionDate,CreatedAt) VALUES($a,$d,$t,$r,$n,$date,$now);";cmd.Parameters.AddWithValue("$a",accountId);cmd.Parameters.AddWithValue("$d",delta);cmd.Parameters.AddWithValue("$t",type);cmd.Parameters.AddWithValue("$r",referenceId is null?DBNull.Value:referenceId.Value);cmd.Parameters.AddWithValue("$n",note);cmd.Parameters.AddWithValue("$date",DateKey(date));cmd.Parameters.AddWithValue("$now",UtcNow());cmd.ExecuteNonQuery();
    }

    private static void AddAudit(SqliteConnection c,SqliteTransaction tx,string type,string id,string action,string details)
    {
        using var cmd=c.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO AuditLog(CreatedAt,EntityType,EntityId,Action,Details) VALUES($d,$t,$id,$a,$x);";cmd.Parameters.AddWithValue("$d",UtcNow());cmd.Parameters.AddWithValue("$t",type);cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$a",action);cmd.Parameters.AddWithValue("$x",details);cmd.ExecuteNonQuery();
    }

    private static bool IsHexColor(string value) => value.Length==7&&value[0]=='#'&&value.Skip(1).All(Uri.IsHexDigit);
    private static string DateKey(DateTime date)=>date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static string UtcNow()=>DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture);
    private SqliteConnection OpenConnection()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = new SqliteConnection(_memoryConnectionString);
        connection.Open();
        return connection;
    }

    private void PersistEncryptedDatabase()
    {
        if (_anchor is null || _disposed) return;
        MyFinance.App.StartupStage = "DatabaseService: SQLite xotira bazasini diskka nusxalash";
        var tempDb = Path.Combine(Path.GetTempPath(), "myfinance-save-" + Guid.NewGuid().ToString("N") + ".db");
        var tempEncrypted = DatabasePath + ".tmp";
        try
        {
            using (var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tempDb, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString()))
            { destination.Open(); _anchor.BackupDatabase(destination); }
            var plaintext = File.ReadAllBytes(tempDb);
            try { File.WriteAllBytes(tempEncrypted, _security.Encrypt(plaintext)); }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
            File.Move(tempEncrypted, DatabasePath, true);
        }
        finally { TryDelete(tempDb); TryDelete(tempEncrypted); }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        PersistEncryptedDatabase();
        _disposed = true;
        _anchor?.Dispose();
        _anchor = null;
        SqliteConnection.ClearAllPools();
    }
}
