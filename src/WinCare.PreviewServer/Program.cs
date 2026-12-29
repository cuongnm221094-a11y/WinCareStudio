using System.Text.Json;
using Microsoft.Extensions.FileProviders;
using WinCare.Core.Models;
using WinCare.Core.Services;

var builder = WebApplication.CreateBuilder(args);
var port = Environment.GetEnvironmentVariable("WINCARE_PORT") ?? "5178";
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

var app = builder.Build();
var dispatcher = new RpcDispatcher();

// Locate src/ui folder relative to repo root or executable directory
string uiDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "ui"));
if (!Directory.Exists(uiDir))
{
    var candidate = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "src", "ui"));
    if (Directory.Exists(candidate)) uiDir = candidate;
    else
    {
        var candidate2 = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ui"));
        if (Directory.Exists(candidate2)) uiDir = candidate2;
    }
}

app.UseDefaultFiles(new DefaultFilesOptions
{
    FileProvider = new PhysicalFileProvider(uiDir)
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uiDir),
    ServeUnknownFileTypes = false
});

app.MapPost("/api/rpc", async (HttpContext ctx) =>
{
    var req = await JsonSerializer.DeserializeAsync<RpcRequest>(ctx.Request.Body, RpcDispatcher.JsonOptions);
    if (req == null)
    {
        return Results.BadRequest(new RpcResponse("0", false, Error: "Invalid JSON-RPC payload."));
    }

    if (req.Method == "ui.setThemeMode")
    {
        return Results.Json(new RpcResponse(req.Id, true, new { applied = true }), RpcDispatcher.JsonOptions);
    }

    var resp = await dispatcher.DispatchAsync(req, ctx.RequestAborted);
    return Results.Json(resp, RpcDispatcher.JsonOptions);
});

app.MapGet("/api/health", () => Results.Json(new { status = "ok", version = UpdateVerifierService.CurrentVersion }));

Console.WriteLine($"WinCare Studio Preview Server running at http://127.0.0.1:{port} (UI: {uiDir})");
app.Run();
