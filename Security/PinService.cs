using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MyFinance.Security;

public sealed class PinService
{
    private const int Iterations = 250_000;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MyFinance.Pin.v1");
    private readonly string _path;
    private readonly string _lockoutPath;

    private sealed record PinData(string Salt, string Hash, int Iterations);
    private sealed record LockoutData(int FailedAttempts, DateTime? LockedUntilUtc);

    public PinService(string appDataFolder)
    {
        var folder = Path.Combine(appDataFolder, "Security");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "pin.dpapi");
        _lockoutPath = Path.Combine(folder, "pin-lockout.dpapi");
    }

    public TimeSpan GetLockoutRemaining()
    {
        var state = LoadLockout();
        if (state.LockedUntilUtc is not DateTime until) return TimeSpan.Zero;
        var remaining = until - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            SaveLockout(new LockoutData(0, null));
            return TimeSpan.Zero;
        }
        return remaining;
    }

    public TimeSpan RegisterFailedAttempt()
    {
        var remaining = GetLockoutRemaining();
        if (remaining > TimeSpan.Zero) return remaining;
        var state = LoadLockout();
        var attempts = state.FailedAttempts + 1;
        if (attempts >= 5)
        {
            SaveLockout(new LockoutData(0, DateTime.UtcNow.AddSeconds(30)));
            return TimeSpan.FromSeconds(30);
        }
        SaveLockout(new LockoutData(attempts, null));
        return TimeSpan.Zero;
    }

    public void ResetFailedAttempts() => SaveLockout(new LockoutData(0, null));

    private LockoutData LoadLockout()
    {
        if (!File.Exists(_lockoutPath)) return new LockoutData(0, null);
        try
        {
            var protectedBytes = File.ReadAllBytes(_lockoutPath);
            var json = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            return System.Text.Json.JsonSerializer.Deserialize<LockoutData>(json) ?? new LockoutData(0, null);
        }
        catch (Exception ex) when (ex is CryptographicException or System.Text.Json.JsonException or IOException)
        {
            return new LockoutData(0, null);
        }
    }

    private void SaveLockout(LockoutData state)
    {
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state);
        var protectedBytes = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);
        var temporary = _lockoutPath + ".tmp";
        File.WriteAllBytes(temporary, protectedBytes);
        File.Move(temporary, _lockoutPath, true);
        CryptographicOperations.ZeroMemory(json);
        CryptographicOperations.ZeroMemory(protectedBytes);
    }

    public bool IsConfigured
    {
        get
        {
            if (!File.Exists(_path)) return false;
            try
            {
                var data = ProtectedData.Unprotect(File.ReadAllBytes(_path), Entropy, DataProtectionScope.CurrentUser);
                CryptographicOperations.ZeroMemory(data);
                return true;
            }
            catch (CryptographicException) { return false; }
        }
    }

    public void SetPin(string pin)
    {
        Validate(pin);
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new PinData(Convert.ToBase64String(salt), Convert.ToBase64String(hash), Iterations));
        File.WriteAllBytes(_path, ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser));
        ResetFailedAttempts();
        CryptographicOperations.ZeroMemory(hash);
    }

    public bool Verify(string pin)
    {
        if (!IsConfigured || pin.Length != 4 || !pin.All(char.IsDigit)) return false;
        try
        {
            var json = ProtectedData.Unprotect(File.ReadAllBytes(_path), Entropy, DataProtectionScope.CurrentUser);
            var data = System.Text.Json.JsonSerializer.Deserialize<PinData>(json);
            if (data is null) return false;
            var salt = Convert.FromBase64String(data.Salt);
            var expected = Convert.FromBase64String(data.Hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(pin, salt, data.Iterations, HashAlgorithmName.SHA256, expected.Length);
            var ok = CryptographicOperations.FixedTimeEquals(expected, actual);
            CryptographicOperations.ZeroMemory(actual);
            return ok;
        }
        catch (CryptographicException) { return false; }
    }

    private static void Validate(string pin)
    {
        if (pin.Length != 4 || !pin.All(char.IsDigit)) throw new ArgumentException("PIN aynan 4 ta raqam bo'lishi kerak.");
    }
}
