using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyFinance.Security;

public sealed class RecoveryRequiredException : CryptographicException
{
    public RecoveryRequiredException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Protects a random database key with Windows DPAPI and encrypts database snapshots with AES-256-GCM.</summary>
public sealed class SecurityService
{
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("MFINENC1");
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MyFinance.DatabaseKey.v1");
    private byte[] _masterKey = Array.Empty<byte>();
    private string _securityFolder = "";
    private string _backupFolder = "";

    public string? RecoveryKey { get; private set; }
    public bool IsInitialized => _masterKey.Length == 32;
    public bool CreatedNewKey { get; private set; }
    public string RecoveryPackagePath => Path.Combine(_backupFolder, "MyFinance-Recovery.mfr");

    public void Initialize(string appDataFolder, string backupFolder)
    {
        if (IsInitialized) return;
        _securityFolder = Path.Combine(appDataFolder, "Security");
        _backupFolder = backupFolder;
        Directory.CreateDirectory(_securityFolder);
        Directory.CreateDirectory(_backupFolder);
        var protectedKeyPath = Path.Combine(_securityFolder, "master-key.dpapi");
        var protectedRecoveryPath = Path.Combine(_securityFolder, "recovery-code.dpapi");
        var encryptedDatabasePath = Path.Combine(appDataFolder, "Data", "myfinance.db.enc");

        if (File.Exists(protectedKeyPath))
        {
            try
            {
                _masterKey = ProtectedData.Unprotect(File.ReadAllBytes(protectedKeyPath), Entropy, DataProtectionScope.CurrentUser);
                if (_masterKey.Length != 32) throw new CryptographicException("Moliyaviy Ko‘makchi shifrlash kaliti noto'g'ri.");
                if (File.Exists(protectedRecoveryPath))
                    RecoveryKey = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(protectedRecoveryPath), Entropy, DataProtectionScope.CurrentUser));
                return;
            }
            catch (CryptographicException ex)
            {
                throw new RecoveryRequiredException("Windows foydalanuvchi profilingizdagi DPAPI kalitini ochib bo'lmadi. Tiklash paketi va tiklash kaliti kerak.", ex);
            }
        }

        if (File.Exists(encryptedDatabasePath))
            throw new RecoveryRequiredException("Shifrlangan baza bor, ammo uning Windows kaliti topilmadi. Yangi kalit yaratilmadi; tiklash paketi va kalit bilan tiklang.");

        _masterKey = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(protectedKeyPath, ProtectedData.Protect(_masterKey, Entropy, DataProtectionScope.CurrentUser));
        RecoveryKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        File.WriteAllBytes(protectedRecoveryPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(RecoveryKey), Entropy, DataProtectionScope.CurrentUser));
        WriteRecoveryPackage(RecoveryKey);
        CreatedNewKey = true;
    }

    public byte[] Encrypt(byte[] plaintext)
    {
        EnsureReady();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plaintext.Length];
        using var aes = new AesGcm(_masterKey, 16);
        aes.Encrypt(nonce, plaintext, cipher, tag, Magic);
        var output = new byte[Magic.Length + nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(Magic, 0, output, 0, Magic.Length);
        Buffer.BlockCopy(nonce, 0, output, Magic.Length, nonce.Length);
        Buffer.BlockCopy(tag, 0, output, Magic.Length + nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, output, Magic.Length + nonce.Length + tag.Length, cipher.Length);
        CryptographicOperations.ZeroMemory(cipher);
        return output;
    }

    public byte[] Decrypt(byte[] encrypted)
    {
        EnsureReady();
        if (encrypted.Length < Magic.Length + 12 + 16 || !encrypted.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new CryptographicException("Shifrlangan Moliyaviy Ko‘makchi fayl formati noto'g'ri.");
        var nonce = encrypted.AsSpan(Magic.Length, 12);
        var tag = encrypted.AsSpan(Magic.Length + 12, 16);
        var cipher = encrypted.AsSpan(Magic.Length + 28);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_masterKey, 16);
        aes.Decrypt(nonce, cipher, tag, plain, Magic);
        return plain;
    }

    public void ExportRecoveryKey(string path)
    {
        if (string.IsNullOrWhiteSpace(RecoveryKey)) throw new InvalidOperationException("Tiklash kaliti mavjud emas.");
        File.WriteAllText(path,
            "MYFINANCE TIKLASH KALITI\r\n\r\n" + RecoveryKey + "\r\n\r\n" +
            "Ushbu kalit va MyFinance-Recovery.mfr faylini alohida xavfsiz joyda saqlang. Ikkalasi bo'lmasa, Windows profili yo'qolganda ma'lumotlarni tiklab bo'lmaydi.\r\n",
            new UTF8Encoding(true));
    }

    public void ImportRecoveryPackage(string packagePath, string recoveryKey)
    {
        if (!File.Exists(packagePath)) throw new FileNotFoundException("Tiklash paketi topilmadi.", packagePath);
        if (string.IsNullOrWhiteSpace(recoveryKey)) throw new ArgumentException("Tiklash kalitini kiriting.");
        var data = File.ReadAllBytes(packagePath);
        if (data.Length != 16 + 12 + 16 + 32) throw new InvalidDataException("Tiklash paketi buzilgan yoki noto'g'ri formatda.");
        var salt = data.AsSpan(0, 16); var nonce = data.AsSpan(16, 12); var tag = data.AsSpan(28, 16); var cipher = data.AsSpan(44, 32);
        var derived = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(recoveryKey.Trim()), salt, 600_000, HashAlgorithmName.SHA256, 32);
        var master = new byte[32];
        try
        {
            using var aes = new AesGcm(derived, 16);
            aes.Decrypt(nonce, cipher, tag, master);
            var protectedKeyPath = Path.Combine(_securityFolder, "master-key.dpapi");
            var protectedRecoveryPath = Path.Combine(_securityFolder, "recovery-code.dpapi");
            File.WriteAllBytes(protectedKeyPath, ProtectedData.Protect(master, Entropy, DataProtectionScope.CurrentUser));
            File.WriteAllBytes(protectedRecoveryPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(recoveryKey.Trim()), Entropy, DataProtectionScope.CurrentUser));
            if (!string.Equals(Path.GetFullPath(packagePath), Path.GetFullPath(RecoveryPackagePath), StringComparison.OrdinalIgnoreCase))
                File.Copy(packagePath, RecoveryPackagePath, true);
            _masterKey = master.ToArray();
            RecoveryKey = recoveryKey.Trim();
        }
        catch (CryptographicException ex)
        {
            CryptographicOperations.ZeroMemory(master);
            throw new CryptographicException("Tiklash kaliti yoki paket mos kelmadi.", ex);
        }
        finally { CryptographicOperations.ZeroMemory(derived); }
        CryptographicOperations.ZeroMemory(master);
    }

    private void WriteRecoveryPackage(string recoveryKey)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16]; var cipher = new byte[32];
        var derived = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(recoveryKey), salt, 600_000, HashAlgorithmName.SHA256, 32);
        using (var aes = new AesGcm(derived, 16)) aes.Encrypt(nonce, _masterKey, cipher, tag);
        var bytes = new byte[salt.Length + nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(salt, 0, bytes, 0, salt.Length); Buffer.BlockCopy(nonce, 0, bytes, 16, nonce.Length);
        Buffer.BlockCopy(tag, 0, bytes, 28, tag.Length); Buffer.BlockCopy(cipher, 0, bytes, 44, cipher.Length);
        File.WriteAllBytes(RecoveryPackagePath, bytes);
        CryptographicOperations.ZeroMemory(derived);
        CryptographicOperations.ZeroMemory(cipher);
    }

    private void EnsureReady()
    {
        if (_masterKey.Length != 32) throw new InvalidOperationException("Ma'lumotlar shifrlash xizmati ishga tayyor emas.");
    }
}
