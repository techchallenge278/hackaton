using fiapX.Api.Data;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.IO.Compression;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql("Host=localhost;Port=5432;Database=fiapxdb;Username=fiapx;Password=fiapx"));
var app = builder.Build();

var baseStorage = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "storage"));
var uploadsDir = Path.Combine(baseStorage, "uploads");
var outputsDir = Path.Combine(baseStorage, "outputs");
var tempDir = Path.Combine(baseStorage, "temp");

Directory.CreateDirectory(uploadsDir);
Directory.CreateDirectory(outputsDir);
Directory.CreateDirectory(tempDir);

app.MapPost("/upload", async (HttpRequest request) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { success = false, message = "Envie multipart/form-data" });

    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("video");

    if (file is null || file.Length == 0)
        return Results.BadRequest(new { success = false, message = "Arquivo 'video' não enviado" });

    var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
    var validExts = new HashSet<string> { ".mp4", ".avi", ".mov", ".mkv", ".wmv", ".flv", ".webm" };

    if (!validExts.Contains(ext))
        return Results.BadRequest(new { success = false, message = "Formato não suportado. Use: mp4, avi, mov, mkv" });

    var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
    var safeName = $"{timestamp}_{Path.GetFileName(file.FileName)}";
    var videoPath = Path.Combine(uploadsDir, safeName);

    await using (var fs = File.Create(videoPath))
        await file.CopyToAsync(fs);

    var result = await ProcessVideoAsync(videoPath, timestamp, tempDir, outputsDir);

    if (result.Success)
    {
        try { File.Delete(videoPath); } catch { /* ignore */ }
    }

    // Retorno em snake_case igual ao Go
    return Results.Ok(new
    {
        success = result.Success,
        message = result.Message,
        zip_path = result.ZipPath,
        frame_count = result.FrameCount,
        images = result.Images
    });
});

app.MapGet("/download/{filename}", (string filename) =>
{
    var fullPath = Path.Combine(outputsDir, Path.GetFileName(filename));
    if (!File.Exists(fullPath))
        return Results.NotFound(new { error = "Arquivo não encontrado" });

    return Results.File(fullPath, "application/zip", fileDownloadName: Path.GetFileName(fullPath));
});

app.MapGet("/api/status", () =>
{
    var files = Directory.EnumerateFiles(outputsDir, "*.zip")
        .Select(f =>
        {
            var info = new FileInfo(f);
            return new
            {
                filename = info.Name,
                size = info.Length,
                created_at = info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
                download_url = $"/download/{info.Name}"
            };
        })
        .OrderByDescending(x => x.created_at)
        .ToList();

    return Results.Ok(new { files, total = files.Count });
});
app.MapGet("/ping", () => Results.Ok("pong"));


app.Run("http://0.0.0.0:8080");

static async Task<ProcessingResult> ProcessVideoAsync(string videoPath, string timestamp, string tempRoot, string outputsDir)
{
    var jobTempDir = Path.Combine(tempRoot, timestamp);
    Directory.CreateDirectory(jobTempDir);

    try
    {
        var framePattern = Path.Combine(jobTempDir, "frame_%04d.png");

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = $"-i \"{videoPath}\" -vf fps=1 -y \"{framePattern}\"",
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi);
        if (proc is null)
            return new ProcessingResult(false, "Falha ao iniciar ffmpeg");

        // (stdout geralmente vem vazio no ffmpeg, mas deixa aqui ok)
        _ = await proc.StandardOutput.ReadToEndAsync();
        var stderr = await proc.StandardError.ReadToEndAsync();

        await proc.WaitForExitAsync();

        if (proc.ExitCode != 0)
            return new ProcessingResult(false, $"Erro no ffmpeg (ExitCode {proc.ExitCode}). Output: {stderr}");

        var frames = Directory.EnumerateFiles(jobTempDir, "*.png").ToList();
        if (frames.Count == 0)
            return new ProcessingResult(false, "Nenhum frame foi extraído do vídeo");

        var zipName = $"frames_{timestamp}.zip";
        var zipPath = Path.Combine(outputsDir, zipName);

        if (File.Exists(zipPath)) File.Delete(zipPath);

        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var frame in frames)
                zip.CreateEntryFromFile(frame, Path.GetFileName(frame), CompressionLevel.Optimal);
        }

        return new ProcessingResult(
            Success: true,
            Message: $"Processamento concluído! {frames.Count} frames extraídos.",
            ZipPath: zipName,
            FrameCount: frames.Count,
            Images: frames.Select(Path.GetFileName).ToArray()
        );
    }
    finally
    {
        try { Directory.Delete(jobTempDir, recursive: true); } catch { /* ignore */ }
    }
}

record ProcessingResult(
    bool Success,
    string Message,
    string? ZipPath = null,
    int? FrameCount = null,
    string[]? Images = null
);
