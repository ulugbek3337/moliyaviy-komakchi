using System;
using System.IO;

namespace MyFinance;

/// <summary>
/// Resolves the application's data and backup roots. Optional paired environment
/// variables provide an isolated test profile without touching the user's real data.
/// </summary>
public static class AppStoragePaths
{
    public const string DataRootVariable = "MYFINANCE_DATA_ROOT";
    public const string BackupRootVariable = "MYFINANCE_BACKUP_ROOT";

    public static bool IsolatedModeRequested =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataRootVariable)) ||
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BackupRootVariable));

    public static (string AppDataFolder, string BackupFolder, bool Isolated) Resolve()
    {
        var dataOverride = Environment.GetEnvironmentVariable(DataRootVariable);
        var backupOverride = Environment.GetEnvironmentVariable(BackupRootVariable);
        var hasData = !string.IsNullOrWhiteSpace(dataOverride);
        var hasBackup = !string.IsNullOrWhiteSpace(backupOverride);

        if (hasData != hasBackup)
            throw new InvalidOperationException(
                $"Izolyatsiyalangan sinov uchun {DataRootVariable} va {BackupRootVariable} " +
                "o‘zgaruvchilarining ikkalasini ham belgilang yoki ikkalasini ham olib tashlang.");

        var isolated = hasData && hasBackup;
        var appData = Path.GetFullPath(isolated
            ? dataOverride!
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyFinance"));
        var backup = Path.GetFullPath(isolated
            ? backupOverride!
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MyFinance Backup"));

        if (string.Equals(appData.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                          backup.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                          StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ma’lumotlar va zaxira papkalari alohida bo‘lishi kerak.");

        return (appData, backup, isolated);
    }
}
