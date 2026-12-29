using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Cryptographically strong Private Folder Vault:
/// - Authenticated encryption via AES-256-GCM (12-byte random nonce + 16-byte authentication tag)
/// - Random 256-bit Data Encryption Key (DEK) per vault
/// - Dual key wrapping using PBKDF2-HMAC-SHA256 (310,000 iterations):
///     1) User Password wraps DEK
///     2) Emergency Recovery Key (WC-RK-...) independently wraps DEK
/// - Self-contained encrypted container (.wcvault) stored alongside the folder so vaults on D:/E:/USB
///   remain 100% recoverable even after reinstalling Windows on C:
/// </summary>
public sealed class FolderVaultService
{
    private const int Pbkdf2Iterations = 310_000;
    private const int KeyLength = 32;
    private const int SaltLength = 32;
    private const int NonceLength = 12;
    private const int TagLength = 16;

    private readonly string _indexPath;
    private readonly AuditLogger _audit;
    private readonly object _indexLock = new();

    private sealed class VaultHeader
    {
        public int FormatVersion { get; set; } = 1;
        public string VaultId { get; set; } = string.Empty;
        public string FolderName { get; set; } = string.Empty;
        public string OriginalPath { get; set; } = string.Empty;
        public bool StealthMode { get; set; }
        public string? PasswordHint { get; set; }
        public int FileCount { get; set; }
        public long OriginalBytes { get; set; }
        public DateTimeOffset LockedAt { get; set; }

        public string PasswordSaltB64 { get; set; } = string.Empty;
        public string PasswordWrapNonceB64 { get; set; } = string.Empty;
        public string PasswordWrapTagB64 { get; set; } = string.Empty;
        public string PasswordWrappedDekB64 { get; set; } = string.Empty;

        public string RecoverySaltB64 { get; set; } = string.Empty;
        public string RecoveryWrapNonceB64 { get; set; } = string.Empty;
        public string RecoveryWrapTagB64 { get; set; } = string.Empty;
        public string RecoveryWrappedDekB64 { get; set; } = string.Empty;

        public string PayloadNonceB64 { get; set; } = string.Empty;
        public string PayloadTagB64 { get; set; } = string.Empty;
    }

    public FolderVaultService(AuditLogger audit, string? indexDirectory = null)
    {
        _audit = audit;
        var dir = indexDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinCareStudio",
            "vault");
        Directory.CreateDirectory(dir);
        _indexPath = Path.Combine(dir, "vault_index.json");
    }

    public IReadOnlyList<VaultItemInfo> ListVaults()
    {
        var list = LoadIndex();
        var active = new List<VaultItemInfo>();
        bool changed = false;

        foreach (var item in list)
        {
            if (Directory.Exists(item.VaultContainerPath) &&
                File.Exists(Path.Combine(item.VaultContainerPath, "vault.header.json")) &&
                File.Exists(Path.Combine(item.VaultContainerPath, "payload.enc")))
            {
                active.Add(item);
            }
            else
            {
                changed = true;
            }
        }

        if (changed) SaveIndex(active);
        return active;
    }

    public VaultItemInfo? DiscoverExternalVault(string containerPath)
    {
        var headerPath = Path.Combine(containerPath, "vault.header.json");
        var payloadPath = Path.Combine(containerPath, "payload.enc");
        if (!File.Exists(headerPath) || !File.Exists(payloadPath)) return null;

        var header = JsonSerializer.Deserialize<VaultHeader>(File.ReadAllText(headerPath));
        if (header == null) return null;

        var item = new VaultItemInfo(
            VaultId: header.VaultId,
            FolderName: header.FolderName,
            OriginalPath: header.OriginalPath,
            VaultContainerPath: Path.GetFullPath(containerPath),
            IsLocked: true,
            StealthMode: header.StealthMode,
            PasswordHint: header.PasswordHint,
            FileCount: header.FileCount,
            TotalBytes: header.OriginalBytes,
            LockedAt: header.LockedAt);

        UpsertIndex(item);
        return item;
    }

    public VaultLockResponse LockFolder(string folderPath, string password, string? hint, bool stealthMode)
    {
        if (!InputValidator.IsSafeUserFolderPath(folderPath))
            return new VaultLockResponse(false, "Cannot lock a protected system folder or drive root.", null, null);

        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
            return new VaultLockResponse(false, "Password must be at least 6 characters long.", null, null);

        var fullSource = Path.GetFullPath(folderPath.Trim());
        if (!Directory.Exists(fullSource))
            return new VaultLockResponse(false, $"Folder does not exist: {fullSource}", null, null);

        var parentDir = Path.GetDirectoryName(fullSource);
        if (string.IsNullOrEmpty(parentDir))
            return new VaultLockResponse(false, "Invalid folder parent path.", null, null);

        var folderName = Path.GetFileName(fullSource.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var vaultId = Guid.NewGuid().ToString("N")[..12];
        var containerName = stealthMode ? $".{folderName}.{vaultId}.wcvault" : $"{folderName}.wcvault";
        var containerPath = Path.Combine(parentDir, containerName);

        if (Directory.Exists(containerPath))
            return new VaultLockResponse(false, "A vault container already exists at this location.", null, null);

        var files = Directory.GetFiles(fullSource, "*", SearchOption.AllDirectories);
        long totalBytes = files.Sum(f => new FileInfo(f).Length);

        var tempZipPath = Path.Combine(parentDir, $".wc_stage_{vaultId}.zip");
        byte[] dek = RandomNumberGenerator.GetBytes(KeyLength);
        string recoveryKey = GenerateRecoveryKey();

        try
        {
            // 1. Package directory atomically into staging zip
            ZipFile.CreateFromDirectory(fullSource, tempZipPath, CompressionLevel.Fastest, includeBaseDirectory: false);
            byte[] plaintextZip = File.ReadAllBytes(tempZipPath);

            // 2. Encrypt payload with AES-256-GCM
            byte[] payloadNonce = RandomNumberGenerator.GetBytes(NonceLength);
            byte[] payloadCipher = new byte[plaintextZip.Length];
            byte[] payloadTag = new byte[TagLength];
            byte[] aad = Encoding.UTF8.GetBytes($"WinCareVault:v1:{vaultId}");

            using (var aes = new AesGcm(dek, TagLength))
            {
                aes.Encrypt(payloadNonce, plaintextZip, payloadCipher, payloadTag, aad);
            }

            CryptographicOperations.ZeroMemory(plaintextZip);

            // 3. Wrap DEK with User Password & Recovery Key independently
            var (pwSalt, pwNonce, pwTag, pwWrapped) = WrapKey(dek, password, aad);
            var (rkSalt, rkNonce, rkTag, rkWrapped) = WrapKey(dek, recoveryKey, aad);

            // 4. Write self-contained vault container
            Directory.CreateDirectory(containerPath);
            File.WriteAllBytes(Path.Combine(containerPath, "payload.enc"), payloadCipher);

            var header = new VaultHeader
            {
                FormatVersion = 1,
                VaultId = vaultId,
                FolderName = folderName,
                OriginalPath = fullSource,
                StealthMode = stealthMode,
                PasswordHint = string.IsNullOrWhiteSpace(hint) ? null : hint.Trim(),
                FileCount = files.Length,
                OriginalBytes = totalBytes,
                LockedAt = DateTimeOffset.UtcNow,
                PasswordSaltB64 = Convert.ToBase64String(pwSalt),
                PasswordWrapNonceB64 = Convert.ToBase64String(pwNonce),
                PasswordWrapTagB64 = Convert.ToBase64String(pwTag),
                PasswordWrappedDekB64 = Convert.ToBase64String(pwWrapped),
                RecoverySaltB64 = Convert.ToBase64String(rkSalt),
                RecoveryWrapNonceB64 = Convert.ToBase64String(rkNonce),
                RecoveryWrapTagB64 = Convert.ToBase64String(rkTag),
                RecoveryWrappedDekB64 = Convert.ToBase64String(rkWrapped),
                PayloadNonceB64 = Convert.ToBase64String(payloadNonce),
                PayloadTagB64 = Convert.ToBase64String(payloadTag)
            };

            File.WriteAllText(
                Path.Combine(containerPath, "vault.header.json"),
                JsonSerializer.Serialize(header, new JsonSerializerOptions { WriteIndented = true }));

            if (OperatingSystem.IsWindows())
            {
                WriteWindowsDesktopIni(containerPath, folderName, stealthMode);
            }

            // 5. Only remove original plaintext folder AFTER encrypted payload + header are flushed cleanly
            Directory.Delete(fullSource, recursive: true);

            var info = new VaultItemInfo(
                VaultId: vaultId,
                FolderName: folderName,
                OriginalPath: fullSource,
                VaultContainerPath: containerPath,
                IsLocked: true,
                StealthMode: stealthMode,
                PasswordHint: header.PasswordHint,
                FileCount: files.Length,
                TotalBytes: totalBytes,
                LockedAt: header.LockedAt);

            UpsertIndex(info);
            _audit.Record("Vault", "LockFolder", true, $"Encrypted '{folderName}' ({files.Length} files) with AES-256-GCM.");

            return new VaultLockResponse(true, $"Folder '{folderName}' encrypted and locked with AES-256-GCM.", info, recoveryKey);
        }
        catch (Exception ex)
        {
            try { if (Directory.Exists(containerPath)) Directory.Delete(containerPath, true); } catch { }
            _audit.Record("Vault", "LockFolder", false, ex.Message, "error");
            return new VaultLockResponse(false, $"Failed to lock folder: {ex.Message}", null, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
            try { if (File.Exists(tempZipPath)) File.Delete(tempZipPath); } catch { }
        }
    }

    public OperationResult UnlockFolder(string containerOrVaultId, string secret, bool useRecoveryKey = false, string? customRestorePath = null)
    {
        if (string.IsNullOrWhiteSpace(secret))
            return new OperationResult(false, "Password or recovery key is required.");

        string? containerPath = ResolveContainerPath(containerOrVaultId);
        if (string.IsNullOrEmpty(containerPath) || !Directory.Exists(containerPath))
            return new OperationResult(false, "Vault container not found.");

        var headerPath = Path.Combine(containerPath, "vault.header.json");
        var payloadPath = Path.Combine(containerPath, "payload.enc");
        if (!File.Exists(headerPath) || !File.Exists(payloadPath))
            return new OperationResult(false, "Vault container is incomplete or corrupted.");

        var header = JsonSerializer.Deserialize<VaultHeader>(File.ReadAllText(headerPath));
        if (header == null)
            return new OperationResult(false, "Unable to parse vault header.");

        byte[] aad = Encoding.UTF8.GetBytes($"WinCareVault:v1:{header.VaultId}");
        byte[]? dek = null;

        try
        {
            var salt = Convert.FromBase64String(useRecoveryKey ? header.RecoverySaltB64 : header.PasswordSaltB64);
            var nonce = Convert.FromBase64String(useRecoveryKey ? header.RecoveryWrapNonceB64 : header.PasswordWrapNonceB64);
            var tag = Convert.FromBase64String(useRecoveryKey ? header.RecoveryWrapTagB64 : header.PasswordWrapTagB64);
            var wrapped = Convert.FromBase64String(useRecoveryKey ? header.RecoveryWrappedDekB64 : header.PasswordWrappedDekB64);

            dek = UnwrapKey(wrapped, salt, nonce, tag, secret.Trim(), aad);
        }
        catch (CryptographicException)
        {
            _audit.Record("Vault", "UnlockFailed", false, $"Invalid {(useRecoveryKey ? "recovery key" : "password")} for '{header.FolderName}'.", "warning");
            return new OperationResult(false, useRecoveryKey
                ? "Invalid Emergency Recovery Key."
                : "Incorrect password. Please try again or use your Emergency Recovery Key.");
        }

        string targetPath = !string.IsNullOrWhiteSpace(customRestorePath)
            ? Path.GetFullPath(customRestorePath.Trim())
            : header.OriginalPath;

        if (!InputValidator.IsSafeUserFolderPath(targetPath))
        {
            CryptographicOperations.ZeroMemory(dek);
            return new OperationResult(false, "Unsafe restore target path.");
        }

        var parentDir = Path.GetDirectoryName(targetPath) ?? Path.GetDirectoryName(containerPath)!;
        var tempZip = Path.Combine(parentDir, $".wc_restore_{header.VaultId}.zip");

        try
        {
            byte[] cipher = File.ReadAllBytes(payloadPath);
            byte[] plain = new byte[cipher.Length];
            byte[] payloadNonce = Convert.FromBase64String(header.PayloadNonceB64);
            byte[] payloadTag = Convert.FromBase64String(header.PayloadTagB64);

            using (var aes = new AesGcm(dek, TagLength))
            {
                aes.Decrypt(payloadNonce, cipher, payloadTag, plain, aad);
            }

            File.WriteAllBytes(tempZip, plain);
            CryptographicOperations.ZeroMemory(plain);

            if (Directory.Exists(targetPath))
            {
                targetPath = $"{targetPath}_unlocked_{DateTimeOffset.Now:HHmmss}";
            }

            Directory.CreateDirectory(targetPath);
            ExtractZipSafelyNoZipSlip(tempZip, targetPath);

            // Clear hidden/system attributes on Windows before removing vault container
            ClearAttributesRecursive(containerPath);
            Directory.Delete(containerPath, recursive: true);
            RemoveFromIndex(header.VaultId);

            _audit.Record("Vault", "UnlockFolder", true, $"Decrypted and restored '{header.FolderName}' to '{targetPath}'.");
            return new OperationResult(true, $"Unlocked '{header.FolderName}' successfully.", new { restoredPath = targetPath });
        }
        catch (CryptographicException)
        {
            _audit.Record("Vault", "TamperDetected", false, $"AES-GCM authentication failed for '{header.FolderName}'.", "error");
            return new OperationResult(false, "Vault payload integrity check failed (file may have been tampered with or corrupted).");
        }
        catch (Exception ex)
        {
            _audit.Record("Vault", "UnlockError", false, ex.Message, "error");
            return new OperationResult(false, $"Failed to unlock vault: {ex.Message}");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
            try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
        }
    }

    private static (byte[] Salt, byte[] Nonce, byte[] Tag, byte[] Wrapped) WrapKey(byte[] dek, string secret, byte[] aad)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] kek = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeyLength);
        try
        {
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceLength);
            byte[] wrapped = new byte[dek.Length];
            byte[] tag = new byte[TagLength];
            using var aes = new AesGcm(kek, TagLength);
            aes.Encrypt(nonce, dek, wrapped, tag, aad);
            return (salt, nonce, tag, wrapped);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    private static byte[] UnwrapKey(byte[] wrapped, byte[] salt, byte[] nonce, byte[] tag, string secret, byte[] aad)
    {
        byte[] kek = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeyLength);
        try
        {
            byte[] dek = new byte[wrapped.Length];
            using var aes = new AesGcm(kek, TagLength);
            aes.Decrypt(nonce, wrapped, tag, dek, aad);
            return dek;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    private static void ExtractZipSafelyNoZipSlip(string zipPath, string destDir)
    {
        var fullDest = Path.GetFullPath(destDir);
        if (!fullDest.EndsWith(Path.DirectorySeparatorChar)) fullDest += Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var destPath = Path.GetFullPath(Path.Combine(fullDest, entry.FullName));
            if (!destPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Blocked Zip-Slip entry: {entry.FullName}");

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destPath);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                entry.ExtractToFile(destPath, overwrite: true);
            }
        }
    }

    private static string GenerateRecoveryKey()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Span<byte> raw = stackalloc byte[20];
        RandomNumberGenerator.Fill(raw);
        var sb = new StringBuilder("WC-RK");
        for (int i = 0; i < 20; i++)
        {
            if (i % 4 == 0) sb.Append('-');
            sb.Append(alphabet[raw[i] % alphabet.Length]);
        }
        return sb.ToString();
    }

    private static void WriteWindowsDesktopIni(string containerPath, string folderName, bool stealth)
    {
        try
        {
            var ini = Path.Combine(containerPath, "desktop.ini");
            File.WriteAllText(ini,
                "[.ShellClassInfo]\r\n" +
                "IconResource=%SystemRoot%\\System32\\imageres.dll,-54\r\n" +
                $"InfoTip=WinCare Studio Encrypted Vault ({folderName})\r\n");
            File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            var attrs = FileAttributes.ReadOnly | FileAttributes.System;
            if (stealth) attrs |= FileAttributes.Hidden;
            File.SetAttributes(containerPath, attrs);
        }
        catch { }
    }

    private static void ClearAttributesRecursive(string path)
    {
        try
        {
            foreach (var f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            foreach (var d in Directory.GetDirectories(path, "*", SearchOption.AllDirectories))
                File.SetAttributes(d, FileAttributes.Normal);
            File.SetAttributes(path, FileAttributes.Normal);
        }
        catch { }
    }

    private string? ResolveContainerPath(string containerOrVaultId)
    {
        if (Directory.Exists(containerOrVaultId)) return Path.GetFullPath(containerOrVaultId);
        return LoadIndex().FirstOrDefault(v =>
            string.Equals(v.VaultId, containerOrVaultId, StringComparison.OrdinalIgnoreCase))?.VaultContainerPath;
    }

    private List<VaultItemInfo> LoadIndex()
    {
        lock (_indexLock)
        {
            try
            {
                if (File.Exists(_indexPath))
                    return JsonSerializer.Deserialize<List<VaultItemInfo>>(File.ReadAllText(_indexPath)) ?? new();
            }
            catch { }
            return new();
        }
    }

    private void SaveIndex(List<VaultItemInfo> items)
    {
        lock (_indexLock)
        {
            var tmp = _indexPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _indexPath, overwrite: true);
        }
    }

    private void UpsertIndex(VaultItemInfo item)
    {
        var items = LoadIndex();
        items.RemoveAll(v => v.VaultId == item.VaultId);
        items.Insert(0, item);
        SaveIndex(items);
    }

    private void RemoveFromIndex(string vaultId)
    {
        var items = LoadIndex();
        items.RemoveAll(v => v.VaultId == vaultId);
        SaveIndex(items);
    }
}
