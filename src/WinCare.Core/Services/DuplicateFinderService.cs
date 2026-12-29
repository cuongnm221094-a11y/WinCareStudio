using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Ultra-fast 3-Stage Hash Duplicate File Finder:
///   Stage 1: Group files by exact byte length (eliminates 98%+ non-duplicates in O(N))
///   Stage 2: Partial SHA-256 over first 4 KB + last 4 KB (eliminates colliding sizes cheaply)
///   Stage 3: Full SHA-256 verification before flagging any file as a duplicate
/// Safety: Blocks system directories and moves deleted duplicates to Recycle Bin (never permanent delete).
/// </summary>
public sealed class DuplicateFinderService
{
    private readonly AuditLogger _audit;
    private const int PartialChunkSize = 4096;

    public DuplicateFinderService(AuditLogger audit)
    {
        _audit = audit;
    }

    public DuplicateScanResult ScanFolder(string rootPath, long minFileSizeBytes = 1024, int maxFiles = 50_000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (!InputValidator.IsSafeUserFolderPath(rootPath) || !Directory.Exists(rootPath))
        {
            return new DuplicateScanResult(rootPath, 0, 0, 0, 0, sw.ElapsedMilliseconds, Array.Empty<DuplicateGroup>());
        }

        // Stage 1: Group by file length
        var bySize = new Dictionary<long, List<FileInfo>>();
        int totalFiles = 0;

        var stack = new Stack<string>();
        stack.Push(Path.GetFullPath(rootPath));

        while (stack.Count > 0 && totalFiles < maxFiles && !ct.IsCancellationRequested)
        {
            var dir = stack.Pop();
            if (!InputValidator.IsSafeUserFolderPath(dir)) continue;

            try
            {
                var di = new DirectoryInfo(dir);
                if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (di.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    di.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
                    di.Name.EndsWith(".wcvault", StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (var fi in di.EnumerateFiles())
                {
                    if (totalFiles >= maxFiles) break;
                    try
                    {
                        if (fi.Length < minFileSizeBytes) continue;
                        totalFiles++;
                        if (!bySize.TryGetValue(fi.Length, out var list))
                        {
                            list = new List<FileInfo>();
                            bySize[fi.Length] = list;
                        }
                        list.Add(fi);
                    }
                    catch { }
                }

                foreach (var sub in di.EnumerateDirectories())
                {
                    stack.Push(sub.FullName);
                }
            }
            catch { }
        }

        // Stage 2: Partial hash (head 4KB + tail 4KB)
        var candidateSizeGroups = bySize.Values.Where(l => l.Count >= 2).ToList();
        var byPartial = new Dictionary<string, List<FileInfo>>(StringComparer.Ordinal);

        foreach (var sizeGroup in candidateSizeGroups)
        {
            if (ct.IsCancellationRequested) break;
            foreach (var fi in sizeGroup)
            {
                var partial = ComputePartialHash(fi.FullName, fi.Length);
                if (partial == null) continue;
                var key = $"{fi.Length}:{partial}";
                if (!byPartial.TryGetValue(key, out var list))
                {
                    list = new List<FileInfo>();
                    byPartial[key] = list;
                }
                list.Add(fi);
            }
        }

        // Stage 3: Full SHA-256 verification
        var byFullHash = new Dictionary<string, List<FileInfo>>(StringComparer.Ordinal);
        foreach (var pGroup in byPartial.Values.Where(l => l.Count >= 2))
        {
            if (ct.IsCancellationRequested) break;
            foreach (var fi in pGroup)
            {
                var full = ComputeFullSha256(fi.FullName);
                if (full == null) continue;
                if (!byFullHash.TryGetValue(full, out var list))
                {
                    list = new List<FileInfo>();
                    byFullHash[full] = list;
                }
                list.Add(fi);
            }
        }

        var groups = new List<DuplicateGroup>();
        long totalReclaimable = 0;

        foreach (var (sha, list) in byFullHash.Where(kv => kv.Value.Count >= 2))
        {
            var ordered = list.OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.FullName.Length).ToList();
            long size = ordered[0].Length;
            long reclaim = size * (ordered.Count - 1);
            totalReclaimable += reclaim;

            var items = ordered.Select((fi, idx) => new DuplicateFileItem(
                Path: fi.FullName,
                SizeBytes: fi.Length,
                LastModified: fi.LastWriteTimeUtc,
                IsOriginal: idx == 0)).ToList();

            groups.Add(new DuplicateGroup(sha, size, reclaim, items));
        }

        groups = groups.OrderByDescending(g => g.ReclaimableBytes).ToList();
        sw.Stop();

        _audit.Record("Storage", "DuplicateScan", true,
            $"Scanned {totalFiles} files in '{rootPath}'; found {groups.Count} duplicate groups ({totalReclaimable / (1024.0 * 1024.0):F1} MB reclaimable).");

        return new DuplicateScanResult(
            ScannedRoot: rootPath,
            TotalFilesScanned: totalFiles,
            CandidateGroups: candidateSizeGroups.Count,
            DuplicateGroupsCount: groups.Count,
            TotalReclaimableBytes: totalReclaimable,
            ElapsedMs: sw.ElapsedMilliseconds,
            Groups: groups);
    }

    public OperationResult MoveDuplicatesToRecycleBin(IEnumerable<string> filePaths)
    {
        int removed = 0;
        long freedBytes = 0;
        var errors = new List<string>();

        foreach (var path in filePaths)
        {
            if (!InputValidator.IsSafeUserFolderPath(path) || !File.Exists(path))
            {
                errors.Add($"Skipped invalid or missing file: {path}");
                continue;
            }

            try
            {
                long len = new FileInfo(path).Length;
                bool ok = OperatingSystem.IsWindows()
                    ? SendToWindowsRecycleBin(path)
                    : MoveToLocalSafeTrash(path);

                if (ok)
                {
                    removed++;
                    freedBytes += len;
                }
                else
                {
                    errors.Add($"Could not recycle: {path}");
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }

        _audit.Record("Storage", "RecycleDuplicates", errors.Count == 0,
            $"Sent {removed} duplicate file(s) ({freedBytes / (1024.0 * 1024.0):F2} MB) to Recycle Bin.");

        return new OperationResult(
            removed > 0 || errors.Count == 0,
            $"Moved {removed} duplicate file(s) ({freedBytes / (1024.0 * 1024.0):F2} MB) safely to Recycle Bin.",
            new { removedCount = removed, freedBytes },
            errors.Count > 0 ? errors : null);
    }

    private static string? ComputePartialHash(string filePath, long length)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sha = SHA256.Create();
            byte[] buf = new byte[PartialChunkSize];

            int readHead = fs.Read(buf, 0, (int)Math.Min(PartialChunkSize, length));
            sha.TransformBlock(buf, 0, readHead, null, 0);

            if (length > PartialChunkSize)
            {
                fs.Seek(Math.Max(0, length - PartialChunkSize), SeekOrigin.Begin);
                int readTail = fs.Read(buf, 0, PartialChunkSize);
                sha.TransformBlock(buf, 0, readTail, null, 0);
            }

            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return Convert.ToHexString(sha.Hash!);
        }
        catch { return null; }
    }

    private static string? ComputeFullSha256(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(fs));
        }
        catch { return null; }
    }

    private static bool MoveToLocalSafeTrash(string filePath)
    {
        var trashDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinCareStudio",
            "RecycleStaging");
        Directory.CreateDirectory(trashDir);
        var dest = Path.Combine(trashDir, $"{DateTimeOffset.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}_{Path.GetFileName(filePath)}");
        File.Move(filePath, dest);
        return true;
    }

    private static bool SendToWindowsRecycleBin(string path)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = 0x0003, // FO_DELETE
            pFrom = path + '\0' + '\0',
            fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400 // FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
        };
        return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);
}
