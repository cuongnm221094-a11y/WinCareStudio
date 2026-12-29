using System.Text.Json;
using System.Xml.Linq;
using WinCare.Core.Models;
using WinCare.Core.Security;
using WinCare.Core.Services;
using Xunit;

namespace WinCare.Tests;

public sealed class EnginesIntegrationTests
{
    [Fact]
    public void DuplicateFinder_ThreeStageHash_FindsExactDuplicatesAndRecyclesSafely()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), $"wc_dup_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(sandbox);

        try
        {
            var samePayload = new string('A', 20_000);
            var diffPayloadSameSize = new string('A', 10_000) + new string('B', 10_000);

            var orig = Path.Combine(sandbox, "photo_original.jpg");
            var copy1 = Path.Combine(sandbox, "photo_copy_1.jpg");
            var uniqueSameSize = Path.Combine(sandbox, "photo_unique.jpg");

            File.WriteAllText(orig, samePayload);
            File.SetLastWriteTimeUtc(orig, DateTime.UtcNow.AddDays(-5));
            File.WriteAllText(copy1, samePayload);
            File.WriteAllText(uniqueSameSize, diffPayloadSameSize);

            var svc = new DuplicateFinderService(new AuditLogger(Path.Combine(sandbox, "logs")));
            var scan = svc.ScanFolder(sandbox, minFileSizeBytes: 512);

            Assert.Equal(3, scan.TotalFilesScanned);
            Assert.Equal(1, scan.DuplicateGroupsCount);
            Assert.Equal(2, scan.Groups[0].Files.Count);
            Assert.Equal(orig, scan.Groups[0].Files.First(f => f.IsOriginal).Path);

            var dupPaths = scan.Groups[0].Files.Where(f => !f.IsOriginal).Select(f => f.Path).ToList();
            var delRes = svc.MoveDuplicatesToRecycleBin(dupPaths);
            Assert.True(delRes.Success);
            Assert.True(File.Exists(orig));
            Assert.False(File.Exists(copy1));
            Assert.True(File.Exists(uniqueSameSize));
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void StorageAnalyzer_SquarifiedTreemap_ProducesValidNonEmptyGeometry()
    {
        var items = new List<(string, string, string, long, bool)>
        {
            ("Videos", "/v", "Folder", 600_000, true),
            ("Docs", "/d", "Folder", 250_000, true),
            ("Photo.png", "/p.png", "Images", 100_000, false),
            ("Notes.txt", "/n.txt", "Documents", 50_000, false)
        };

        var rects = StorageAnalyzerService.ComputeSquarifiedTreemap(items, 0, 0, 1000, 600, 1_000_000);
        Assert.Equal(4, rects.Count);
        double areaSum = rects.Sum(r => r.Width * r.Height);
        Assert.InRange(areaSum, 599_000, 601_000);
        Assert.All(rects, r =>
        {
            Assert.True(r.Width > 0);
            Assert.True(r.Height > 0);
            Assert.True(r.X >= 0 && r.Y >= 0);
        });
    }

    [Fact]
    public void ItProXmlGenerators_ProduceValidWellFormedXmlAndEscapeInjection()
    {
        var svc = new ItProToolsService(new AuditLogger(Path.Combine(Path.GetTempPath(), $"wc_xml_{Guid.NewGuid():N}")));

        var odtXml = svc.GenerateOfficeOdtXml(new OfficeOdtConfigRequest(
            "ProPlus2024Volume", "PerpetualVL2024", "64", "vi-VN", true, true, true, false, false, false, true, false));
        var odtDoc = XDocument.Parse(odtXml);
        Assert.Equal("Configuration", odtDoc.Root?.Name.LocalName);
        Assert.Contains("VisioPro2024Volume", odtXml);

        var unattendXml = svc.GenerateSafeUnattendXml(new UnattendConfigRequest(
            "PC</Name><Evil/>", "Admin&calc", "en-US", "SE Asia Standard Time", true, true, true, true, true));
        var uaDoc = XDocument.Parse(unattendXml);
        Assert.Equal("unattend", uaDoc.Root?.Name.LocalName);
        Assert.DoesNotContain("<Evil/>", unattendXml);
        Assert.DoesNotContain("DisableAntiSpyware", unattendXml);
    }

    [Fact]
    public async Task RpcDispatcher_EndToEndCoreRoutesSucceed()
    {
        var tempData = Path.Combine(Path.GetTempPath(), $"wc_rpc_{Guid.NewGuid():N}");
        var dispatcher = new RpcDispatcher(tempData);

        try
        {
            var rSnap = await dispatcher.DispatchAsync(new RpcRequest("1", "telemetry.snapshot", null));
            Assert.True(rSnap.Ok);
            Assert.NotNull(rSnap.Result);

            var rTweaks = await dispatcher.DispatchAsync(new RpcRequest("2", "tweaks.list", null));
            Assert.True(rTweaks.Ok);
            var tweaks = Assert.IsAssignableFrom<IReadOnlyList<TweakItem>>(rTweaks.Result);
            // Security invariant: never expose SmartScreen/Defender/UAC disabling tweaks
            Assert.DoesNotContain(tweaks, t => t.Id.Contains("smartscreen", StringComparison.OrdinalIgnoreCase) || t.Id.Contains("uac", StringComparison.OrdinalIgnoreCase));

            var rPrinter = await dispatcher.DispatchAsync(new RpcRequest("3", "rescue.printer709", JsonSerializer.SerializeToElement(new { rollback = false })));
            Assert.True(rPrinter.Ok);

            var rBadKey = await dispatcher.DispatchAsync(new RpcRequest("4", "license.activate", JsonSerializer.SerializeToElement(new { productKey = "BAD & calc.exe" })));
            Assert.True(rBadKey.Ok);
            var op = Assert.IsType<OperationResult>(rBadKey.Result);
            Assert.False(op.Success);

            var rAsk = await dispatcher.DispatchAsync(new RpcRequest("5", "assistant.ask", JsonSerializer.SerializeToElement(new { question = "Ổ C đầy vì Zalo" })));
            Assert.True(rAsk.Ok);
            var reply = Assert.IsType<AssistantReply>(rAsk.Result);
            Assert.Contains("Zalo", reply.AnswerVi);
        }
        finally
        {
            try { if (Directory.Exists(tempData)) Directory.Delete(tempData, true); } catch { }
        }
    }
}
