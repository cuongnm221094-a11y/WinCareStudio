using WinCare.Core.Security;
using WinCare.Core.Services;
using Xunit;

namespace WinCare.Tests;

public sealed class FolderVaultCryptoTests
{
    [Fact]
    public void Aes256GcmVault_RoundTripPasswordAndRecoveryKeyAndTamperDetection()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), $"wc_vault_test_{Guid.NewGuid():N}");
        var secretDir = Path.Combine(sandbox, "TaiLieuMat");
        var indexDir = Path.Combine(sandbox, "index");
        Directory.CreateDirectory(secretDir);
        Directory.CreateDirectory(Path.Combine(secretDir, "Sub"));

        var file1 = Path.Combine(secretDir, "salary.txt");
        var file2 = Path.Combine(secretDir, "Sub", "contract.bin");
        File.WriteAllText(file1, "Confidential Accounting Sheet 2026");
        byte[] binarySample = Enumerable.Range(0, 2048).Select(i => (byte)(i % 251)).ToArray();
        File.WriteAllBytes(file2, binarySample);

        var audit = new AuditLogger(Path.Combine(sandbox, "logs"));
        var vaultSvc = new FolderVaultService(audit, indexDir);

        try
        {
            // 1. Lock folder with AES-256-GCM
            var lockRes = vaultSvc.LockFolder(secretDir, "Str0ngPass!2026", "Year hint", stealthMode: false);
            Assert.True(lockRes.Success, lockRes.Message);
            Assert.NotNull(lockRes.Vault);
            Assert.NotNull(lockRes.RecoveryKey);
            Assert.StartsWith("WC-RK-", lockRes.RecoveryKey);
            Assert.False(Directory.Exists(secretDir));
            Assert.True(Directory.Exists(lockRes.Vault!.VaultContainerPath));

            // 2. Wrong password must fail cleanly
            var wrongRes = vaultSvc.UnlockFolder(lockRes.Vault.VaultId, "WrongPass123", useRecoveryKey: false);
            Assert.False(wrongRes.Success);
            Assert.True(Directory.Exists(lockRes.Vault.VaultContainerPath));

            // 3. Simulate OS reinstall (brand new empty index dir) + DiscoverExternalVault + Unlock via Recovery Key!
            var freshSvc = new FolderVaultService(audit, Path.Combine(sandbox, "fresh_index"));
            var discovered = freshSvc.DiscoverExternalVault(lockRes.Vault.VaultContainerPath);
            Assert.NotNull(discovered);
            Assert.Equal("TaiLieuMat", discovered!.FolderName);

            var unlockRes = freshSvc.UnlockFolder(discovered.VaultId, lockRes.RecoveryKey!, useRecoveryKey: true);
            Assert.True(unlockRes.Success, unlockRes.Message);
            Assert.True(Directory.Exists(secretDir));
            Assert.Equal("Confidential Accounting Sheet 2026", File.ReadAllText(file1));
            Assert.Equal(binarySample, File.ReadAllBytes(file2));

            // 4. Re-lock and tamper 1 byte of payload.enc -> AES-GCM Auth Tag MUST reject!
            var relock = freshSvc.LockFolder(secretDir, "SecondPass#99", null, stealthMode: true);
            Assert.True(relock.Success);
            var payloadFile = Path.Combine(relock.Vault!.VaultContainerPath, "payload.enc");
            var tampered = File.ReadAllBytes(payloadFile);
            tampered[tampered.Length / 2] ^= 0xFF;
            File.WriteAllBytes(payloadFile, tampered);

            var tamperRes = freshSvc.UnlockFolder(relock.Vault.VaultId, "SecondPass#99", useRecoveryKey: false);
            Assert.False(tamperRes.Success);
            Assert.Contains("integrity", tamperRes.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }
}
