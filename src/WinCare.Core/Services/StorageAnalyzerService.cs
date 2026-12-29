using System.Diagnostics;
using WinCare.Core.Models;

namespace WinCare.Core.Services;

/// <summary>
/// Fast directory storage analyzer featuring true Squarified Treemap geometry
/// (Bruls-Huizing-van Wijk algorithm), extension category breakdown, and Large Files (>100 MB) discovery.
/// </summary>
public sealed class StorageAnalyzerService
{
    public StorageAnalysisResult AnalyzeDirectory(string rootPath, long largeFileThresholdBytes = 100L * 1024 * 1024, int maxDepth = 4, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
        {
            rootPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(rootPath) || !Directory.Exists(rootPath))
                rootPath = AppContext.BaseDirectory;
        }

        var fullRoot = Path.GetFullPath(rootPath);
        var categoryBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var largeFiles = new List<LargeFileItem>();
        var topItems = new List<(string Name, string FullPath, string Category, long Size, bool IsDir)>();

        int totalFiles = 0;
        int totalFolders = 0;
        long totalSize = 0;

        try
        {
            var rootInfo = new DirectoryInfo(fullRoot);
            foreach (var fi in rootInfo.EnumerateFiles())
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    long len = fi.Length;
                    string cat = ClassifyExtension(fi.Extension);
                    totalFiles++;
                    totalSize += len;
                    categoryBytes[cat] = categoryBytes.GetValueOrDefault(cat) + len;
                    topItems.Add((fi.Name, fi.FullName, cat, len, false));

                    if (len >= largeFileThresholdBytes)
                        largeFiles.Add(new LargeFileItem(fi.Name, fi.FullName, len, fi.Extension.ToLowerInvariant(), fi.LastWriteTimeUtc));
                }
                catch { }
            }

            foreach (var sub in rootInfo.EnumerateDirectories())
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    totalFolders++;
                    var (dirSize, dirFiles, dirFolders) = ScanSubtree(sub, maxDepth, largeFileThresholdBytes, categoryBytes, largeFiles, ct);
                    totalSize += dirSize;
                    totalFiles += dirFiles;
                    totalFolders += dirFolders;
                    if (dirSize > 0)
                        topItems.Add((sub.Name, sub.FullName, "Folder", dirSize, true));
                }
                catch { }
            }
        }
        catch { }

        var sortedTop = topItems.OrderByDescending(i => i.Size).Take(32).ToList();
        var treemapRects = ComputeSquarifiedTreemap(sortedTop, 0, 0, 1000, 600, totalSize);

        var categories = categoryBytes
            .OrderByDescending(kv => kv.Value)
            .Select(kv => new CategoryBreakdown(
                kv.Key,
                kv.Value,
                totalSize > 0 ? Math.Round(kv.Value * 100.0 / totalSize, 1) : 0))
            .ToList();

        sw.Stop();
        return new StorageAnalysisResult(
            RootPath: fullRoot,
            TotalSizeBytes: totalSize,
            TotalFiles: totalFiles,
            TotalFolders: totalFolders,
            ElapsedMs: sw.ElapsedMilliseconds,
            TreemapItems: treemapRects,
            LargeFiles: largeFiles.OrderByDescending(f => f.SizeBytes).Take(25).ToList(),
            Categories: categories);
    }

    public static IReadOnlyList<TreemapRect> ComputeSquarifiedTreemap(
        IReadOnlyList<(string Name, string FullPath, string Category, long Size, bool IsDir)> items,
        double x, double y, double width, double height, long parentTotalBytes)
    {
        var positive = items.Where(i => i.Size > 0).OrderByDescending(i => i.Size).ToList();
        if (positive.Count == 0 || width <= 0 || height <= 0) return Array.Empty<TreemapRect>();

        double totalItemSize = positive.Sum(i => (double)i.Size);
        double totalArea = width * height;
        var scaled = positive.Select(i => (Item: i, Area: i.Size / totalItemSize * totalArea)).ToList();

        var output = new List<TreemapRect>(positive.Count);
        double rx = x, ry = y, rw = width, rh = height;
        int idx = 0;

        while (idx < scaled.Count)
        {
            var row = new List<( (string Name, string FullPath, string Category, long Size, bool IsDir) Item, double Area )>();
            double shortSide = Math.Min(rw, rh);
            row.Add(scaled[idx++]);

            while (idx < scaled.Count)
            {
                var candidate = new List<( (string Name, string FullPath, string Category, long Size, bool IsDir) Item, double Area )>(row)
                {
                    scaled[idx]
                };

                if (WorstAspectRatio(candidate, shortSide) <= WorstAspectRatio(row, shortSide))
                {
                    row.Add(scaled[idx++]);
                }
                else
                {
                    break;
                }
            }

            double rowArea = row.Sum(r => r.Area);
            if (rw >= rh)
            {
                double colWidth = rh > 0 ? rowArea / rh : 0;
                double curY = ry;
                foreach (var entry in row)
                {
                    double h = colWidth > 0 ? entry.Area / colWidth : 0;
                    output.Add(BuildRect(entry.Item, rx, curY, colWidth, h, parentTotalBytes));
                    curY += h;
                }
                rx += colWidth;
                rw = Math.Max(0, rw - colWidth);
            }
            else
            {
                double rowHeight = rw > 0 ? rowArea / rw : 0;
                double curX = rx;
                foreach (var entry in row)
                {
                    double w = rowHeight > 0 ? entry.Area / rowHeight : 0;
                    output.Add(BuildRect(entry.Item, curX, ry, w, rowHeight, parentTotalBytes));
                    curX += w;
                }
                ry += rowHeight;
                rh = Math.Max(0, rh - rowHeight);
            }
        }

        return output;
    }

    private static TreemapRect BuildRect(
        (string Name, string FullPath, string Category, long Size, bool IsDir) item,
        double x, double y, double w, double h, long parentTotal) =>
        new(
            Name: item.Name,
            FullPath: item.FullPath,
            Category: item.Category,
            SizeBytes: item.Size,
            IsDirectory: item.IsDir,
            X: Math.Round(x, 2),
            Y: Math.Round(y, 2),
            Width: Math.Round(Math.Max(0, w), 2),
            Height: Math.Round(Math.Max(0, h), 2),
            PercentOfParent: parentTotal > 0 ? Math.Round(item.Size * 100.0 / parentTotal, 1) : 0);

    private static double WorstAspectRatio<T>(List<(T Item, double Area)> row, double side)
    {
        if (row.Count == 0 || side <= 0) return double.MaxValue;
        double sum = row.Sum(r => r.Area);
        if (sum <= 0) return double.MaxValue;
        double max = row.Max(r => r.Area);
        double min = row.Min(r => r.Area);
        if (min <= 0) return double.MaxValue;
        double s2 = side * side;
        return Math.Max((s2 * max) / (sum * sum), (sum * sum) / (s2 * min));
    }

    private static (long Size, int Files, int Folders) ScanSubtree(
        DirectoryInfo root,
        int maxDepth,
        long largeThreshold,
        Dictionary<string, long> categoryBytes,
        List<LargeFileItem> largeFiles,
        CancellationToken ct)
    {
        long size = 0;
        int files = 0;
        int folders = 0;
        var stack = new Stack<(DirectoryInfo Dir, int Depth)>();
        stack.Push((root, 0));

        while (stack.Count > 0 && !ct.IsCancellationRequested)
        {
            var (dir, depth) = stack.Pop();
            try
            {
                foreach (var fi in dir.EnumerateFiles())
                {
                    try
                    {
                        long len = fi.Length;
                        size += len;
                        files++;
                        string cat = ClassifyExtension(fi.Extension);
                        categoryBytes[cat] = categoryBytes.GetValueOrDefault(cat) + len;
                        if (len >= largeThreshold)
                            largeFiles.Add(new LargeFileItem(fi.Name, fi.FullName, len, fi.Extension.ToLowerInvariant(), fi.LastWriteTimeUtc));
                    }
                    catch { }
                }

                if (depth < maxDepth)
                {
                    foreach (var sub in dir.EnumerateDirectories())
                    {
                        if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        folders++;
                        stack.Push((sub, depth + 1));
                    }
                }
            }
            catch { }
        }

        return (size, files, folders);
    }

    private static string ClassifyExtension(string ext) => ext.ToLowerInvariant() switch
    {
        ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" or ".wmv" => "Video",
        ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".heic" or ".psd" or ".svg" => "Images",
        ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" => "Audio",
        ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".md" => "Documents",
        ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".iso" => "Archives",
        ".exe" or ".msi" or ".dll" or ".cs" or ".js" or ".ts" or ".py" or ".json" => "Apps & Code",
        _ => "Other"
    };
}
