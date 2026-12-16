using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using LectureCompanion.Core.Domain;
using LectureCompanion.LocalAI.Jobs;

namespace LectureCompanion.LocalAI.Models;

public sealed record InstalledModelManifest(
    string Id,
    string Role,
    string DisplayName,
    string License,
    string LicenseUrl,
    string SourceUrl,
    string Repository,
    string Language,
    string Quantization,
    long TotalSizeBytes,
    IReadOnlyList<AiModelFile> Files,
    string PrimaryFile,
    long InstalledAt);

public sealed record ModelInstallProgress(long DownloadedBytes, long TotalBytes, string FileName, int FileIndex, int FileCount);

/// <summary>
/// Installs only allowlisted catalogue entries. Downloads are resumable .part
/// files, verified by exact size and SHA-256 before the atomic move.
/// </summary>
public sealed class ModelManager(AiPaths paths, ILogger<ModelManager> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private static readonly HttpClient Http = CreateHttpClient();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public IReadOnlyList<AiModelInfo> List(AiJobStore jobs)
    {
        var active = jobs.ListActiveInstallJobs();
        var imports = Directory.EnumerateDirectories(paths.ModelsDirectory, "local-*")
            .Select(Path.GetFileName)
            .OfType<string>()
            .Select(Find)
            .OfType<CatalogModel>();
        return ModelCatalog.All.Concat(imports).Select(model =>
        {
            var status = GetStatus(model, out var progress, out var error);
            var activeJob = active.FirstOrDefault(j =>
                string.Equals(j.ModelId, model.Id, StringComparison.OrdinalIgnoreCase));
            if (activeJob is not null && status != "installed")
            {
                status = activeJob.State == AiJobStates.Running ? "downloading" : "queued";
                progress = activeJob.Progress;
                error = activeJob.Error;
            }

            var manifest = TryReadManifest(model.Id);
            return new AiModelInfo(
                model.Id,
                model.Role,
                model.DisplayName,
                model.Description,
                model.License,
                model.LicenseUrl,
                model.SourceUrl,
                model.Repository,
                model.Language,
                model.Quantization,
                model.TotalSizeBytes,
                model.Files,
                model.PrimaryFile,
                model.MinRamMb,
                model.MinVramMb,
                model.Profile,
                status,
                progress,
                error,
                status == "installed" ? paths.ModelDirectory(model.Id) : null,
                manifest?.InstalledAt,
                status == "installed");
        }).ToList();
    }

    public string GetStatus(CatalogModel model, out double? progress, out string? error)
    {
        error = null;
        progress = null;
        var dir = paths.ModelDirectory(model.Id);
        var manifest = TryReadManifest(model.Id);
        if (manifest is not null && FilesPresent(model))
        {
            progress = 1;
            return "installed";
        }

        if (!paths.IsInsideModels(dir) || !Directory.Exists(dir))
        {
            return "not_installed";
        }

        var parts = Directory.EnumerateFiles(dir, "*.part", SearchOption.TopDirectoryOnly).ToList();
        if (parts.Count > 0)
        {
            var written = parts.Sum(p => new FileInfo(p).Length);
            var complete = model.Files.Where(f => File.Exists(Path.Combine(dir, f.Name)))
                .Sum(f => f.SizeBytes);
            var total = Math.Max(1, model.TotalSizeBytes);
            progress = Math.Clamp((written + complete) / (double)total, 0, 0.999);
            return "partial";
        }

        return "not_installed";
    }

    public bool IsInstalled(string modelId)
    {
        var model = Find(modelId);
        return model is not null && FilesPresent(model) && TryReadManifest(model.Id) is not null;
    }

    public string ResolvePrimaryPath(string modelId)
    {
        var model = Find(modelId)
                    ?? throw new InvalidOperationException($"Modelul '{modelId}' nu este în catalog.");
        if (!IsInstalled(modelId))
        {
            throw new InvalidOperationException($"Modelul '{model.DisplayName}' nu este instalat complet.");
        }

        var path = Path.Combine(paths.ModelDirectory(model.Id), model.PrimaryPath);
        if (!paths.IsInsideModels(path) || !File.Exists(path))
        {
            throw new InvalidOperationException($"Fișierul principal al modelului '{model.DisplayName}' lipsește.");
        }

        return path;
    }

    public async Task InstallAsync(
        string modelId,
        Func<ModelInstallProgress, CancellationToken, Task> onProgress,
        CancellationToken ct)
    {
        var model = ModelCatalog.Find(modelId)
                    ?? throw new InvalidOperationException($"Modelul '{modelId}' nu este în catalog.");
        if (IsInstalled(modelId))
        {
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            EnsureFreeSpace(model.TotalSizeBytes);
            var dir = paths.ModelDirectory(model.Id);
            RequireModelPath(dir);
            Directory.CreateDirectory(dir);
            long completedBytes = 0;
            var totalBytes = model.TotalSizeBytes;

            for (var i = 0; i < model.Files.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var file = model.Files[i];
                var target = Path.Combine(dir, file.Name);
                RequireModelPath(target);
                if (await IsFileVerifiedAsync(target, file, ct))
                {
                    logger.LogInformation("Model file already verified: {Model}/{File}", model.Id, file.Name);
                    completedBytes += file.SizeBytes;
                    await onProgress(new ModelInstallProgress(completedBytes, totalBytes, file.Name, i, model.Files.Count), ct);
                    continue;
                }

                await DownloadFileAsync(model, file, target, completedBytes, totalBytes, i, onProgress, ct);
                completedBytes += file.SizeBytes;
            }

            foreach (var file in model.Files)
            {
                var target = Path.Combine(dir, file.Name);
                RequireModelPath(target);
                if (!await IsFileVerifiedAsync(target, file, ct))
                {
                    throw new InvalidOperationException($"Verificarea SHA-256 a eșuat pentru {file.Name}.");
                }
            }

            var manifest = new InstalledModelManifest(
                model.Id,
                model.Role,
                model.DisplayName,
                model.License,
                model.LicenseUrl,
                model.SourceUrl,
                model.Repository,
                model.Language,
                model.Quantization,
                model.TotalSizeBytes,
                model.Files,
                model.PrimaryFile,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var manifestPath = paths.ModelManifest(model.Id);
            var temp = manifestPath + ".tmp";
            RequireModelPath(manifestPath);
            RequireModelPath(temp);
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(manifest, JsonOptions), ct);
            File.Move(temp, manifestPath, overwrite: true);
            logger.LogInformation("Model installed: {Model} ({Bytes} bytes)", model.Id, model.TotalSizeBytes);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Delete(string modelId)
    {
        var model = Find(modelId)
                    ?? throw new InvalidOperationException($"Modelul '{modelId}' nu este în catalog.");
        var dir = paths.ModelDirectory(model.Id);
        if (!paths.IsInsideModels(dir))
        {
            throw new InvalidOperationException("Calea modelului este în afara directorului de modele.");
        }

        if (!paths.IsInsideModels(dir) || !Directory.Exists(dir))
        {
            return;
        }

        var pending = new Stack<string>();
        pending.Push(dir);
        while (pending.TryPop(out var parent))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(parent))
            {
                RequireModelPath(entry);
                if (Directory.Exists(entry) && (File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0)
                    pending.Push(entry);
            }
        }

        Directory.Delete(dir, recursive: true);
        logger.LogInformation("Model deleted: {Model}", model.Id);
    }

    public CatalogModel? Find(string id)
    {
        var catalogModel = ModelCatalog.Find(id);
        if (catalogModel is not null || !Regex.IsMatch(id ?? "", @"\Alocal-[0-9a-f]{32}\z"))
        {
            return catalogModel;
        }

        var manifest = TryReadManifest(id!);
        if (manifest is null || manifest.Id != id || manifest.Files is not { Count: > 0 } ||
            manifest.Files.Any(file => file is null || string.IsNullOrWhiteSpace(file.Name) ||
                Path.GetFileName(file.Name) != file.Name || file.Name.Contains(':') || file.Name is "." or ".."))
        {
            return null;
        }

        return new CatalogModel(manifest.Id, manifest.Role, manifest.DisplayName, "Model importat local",
            manifest.License, "", "", "", manifest.Language, manifest.Quantization, 0, 0, "local", manifest.Files);
    }

    public async Task<string> ImportAsync(AiModelImportRequest request, CancellationToken ct)
    {
        var extension = request.Role switch
        {
            AiModelRoles.Asr => ".bin",
            AiModelRoles.Llm or AiModelRoles.Embedding => ".gguf",
            AiModelRoles.Tts => ".onnx",
            _ => throw new ArgumentException("Alege un rol valid pentru model."),
        };
        if (string.IsNullOrWhiteSpace(request.Path) || !Path.IsPathFullyQualified(request.Path) ||
            !Path.GetExtension(request.Path).Equals(extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Selectează un fișier local {extension} compatibil cu rolul ales.");
        }

        var source = new FileInfo(request.Path);
        var sources = FindImportFiles(source, extension);
        if (sources.Any(file => !file.Exists || file.Length < 16))
        {
            throw new ArgumentException("Lipsește un fișier al modelului sau fișierul este incomplet.");
        }

        var name = string.IsNullOrWhiteSpace(request.DisplayName)
            ? Path.GetFileNameWithoutExtension(source.Name)
            : request.DisplayName.Trim();
        if (name.Length > 160)
        {
            throw new ArgumentException("Numele modelului poate avea cel mult 160 de caractere.");
        }

        var id = $"local-{Guid.NewGuid():N}";
        var stage = Path.Combine(paths.ModelsDirectory, $".import-{id}");
        RequireModelPath(stage);
        await _gate.WaitAsync(ct);
        try
        {
            EnsureFreeSpace(sources.Sum(file => file.Length));
            Directory.CreateDirectory(stage);
            var files = new List<AiModelFile>(sources.Count);
            foreach (var file in sources)
            {
                await using var input = File.OpenRead(file.FullName);
                await ValidateImportFileAsync(input, extension, file.Name, ct);
                input.Position = 0;
                var target = Path.Combine(stage, file.Name);
                await using (var output = File.Create(target))
                {
                    await input.CopyToAsync(output, ct);
                }
                await using var copied = File.OpenRead(target);
                var sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(copied, ct));
                files.Add(new AiModelFile(file.Name, copied.Length, sha));
            }

            var manifest = new InstalledModelManifest(id, request.Role, name, "Furnizată de autorul modelului",
                "", "", "", "", extension.TrimStart('.'), files.Sum(f => f.SizeBytes), files, files[0].Name,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await File.WriteAllTextAsync(Path.Combine(stage, "model.json"), JsonSerializer.Serialize(manifest, JsonOptions), ct);
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage, paths.ModelDirectory(id));
            return id;
        }
        finally
        {
            try
            {
                if (Directory.Exists(stage))
                {
                    Directory.Delete(stage, recursive: true);
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    private static IReadOnlyList<FileInfo> FindImportFiles(FileInfo source, string extension)
    {
        if (extension == ".onnx")
        {
            return [source, new FileInfo(source.FullName + ".json")];
        }

        var split = Regex.Match(source.Name, @"\A(.+)-[0-9]{5}-of-([0-9]{5})\.gguf\z", RegexOptions.IgnoreCase);
        if (extension != ".gguf" || !split.Success)
        {
            return [source];
        }

        var count = int.Parse(split.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (count is < 2 or > 100)
        {
            throw new ArgumentException("Numărul de părți GGUF nu este valid.");
        }

        return Enumerable.Range(1, count).Select(i => new FileInfo(
            Path.Combine(source.DirectoryName!, $"{split.Groups[1].Value}-{i:00000}-of-{count:00000}{source.Extension}"))).ToList();
    }

    private static async Task ValidateImportFileAsync(Stream input, string extension, string name, CancellationToken ct)
    {
        if (extension == ".onnx")
        {
            if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                using var config = await JsonDocument.ParseAsync(input, cancellationToken: ct);
                var root = config.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("audio", out var audio) ||
                    audio.ValueKind != JsonValueKind.Object || !audio.TryGetProperty("sample_rate", out var rate) ||
                    rate.ValueKind != JsonValueKind.Number || !rate.TryGetInt32(out var hz) || hz <= 0 ||
                    !root.TryGetProperty("phoneme_id_map", out var phonemes) || phonemes.ValueKind != JsonValueKind.Object)
                {
                    throw new ArgumentException("Fișierul .onnx.json nu este o configurație Piper validă.");
                }
            }
            return;
        }

        var header = new byte[4];
        await input.ReadExactlyAsync(header, ct);
        var valid = extension == ".bin"
            ? header.AsSpan().SequenceEqual("lmgg"u8)
            : header.AsSpan().SequenceEqual("GGUF"u8);
        if (!valid)
        {
            throw new ArgumentException($"Antetul fișierului „{name}” nu corespunde formatului ales.");
        }
    }

    private void RequireModelPath(string path)
    {
        if (!paths.IsInsideModels(path))
            throw new InvalidOperationException("Calea modelului nu este în directorul permis.");
    }

    public InstalledModelManifest? TryReadManifest(string modelId)
    {
        try
        {
            var path = paths.ModelManifest(modelId);
            if (!paths.IsInsideModels(path) || !File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<InstalledModelManifest>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private bool FilesPresent(CatalogModel model)
    {
        var dir = paths.ModelDirectory(model.Id);
        return model.Files.All(f =>
        {
            var file = new FileInfo(Path.Combine(dir, f.Name));
            return paths.IsInsideModels(file.FullName) && file.Exists && file.Length == f.SizeBytes;
        });
    }

    private async Task DownloadFileAsync(
        CatalogModel model,
        AiModelFile file,
        string target,
        long completedBytes,
        long totalBytes,
        int fileIndex,
        Func<ModelInstallProgress, CancellationToken, Task> onProgress,
        CancellationToken ct)
    {
        var part = target + ".part";
        RequireModelPath(part);
        var existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > file.SizeBytes)
        {
            File.Delete(part);
            existing = 0;
        }

        if (existing == file.SizeBytes)
        {
            if (await IsFileVerifiedAsync(part, file, ct))
            {
                File.Move(part, target, overwrite: true);
                return;
            }

            File.Delete(part);
            existing = 0;
        }

        var url = $"https://huggingface.co/{model.Repository}/resolve/main/{file.Name}?download=true";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0)
        {
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existing, null);
        }

        logger.LogInformation(
            "Download start: {Model}/{File} offset={Offset} expected={Size}",
            model.Id,
            file.Name,
            existing,
            file.SizeBytes);

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable && existing == file.SizeBytes)
        {
            if (await IsFileVerifiedAsync(part, file, ct))
            {
                File.Move(part, target, overwrite: true);
                return;
            }
        }

        response.EnsureSuccessStatusCode();
        var append = existing > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent;
        if (!append)
        {
            existing = 0;
        }

        await using (var output = new FileStream(
                         part,
                         append ? FileMode.Append : FileMode.Create,
                         FileAccess.Write,
                         FileShare.None,
                         bufferSize: 1024 * 1024,
                         useAsync: true))
        {
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[1024 * 1024];
            var downloaded = existing;
            var lastReport = DateTimeOffset.UtcNow;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                downloaded += read;
                var now = DateTimeOffset.UtcNow;
                if (now - lastReport >= TimeSpan.FromMilliseconds(500))
                {
                    lastReport = now;
                    await onProgress(
                        new ModelInstallProgress(
                            completedBytes + downloaded,
                            totalBytes,
                            file.Name,
                            fileIndex,
                            model.Files.Count),
                        ct);
                }
            }
        }

        var length = new FileInfo(part).Length;
        if (length != file.SizeBytes)
        {
            throw new InvalidOperationException(
                $"Descărcarea {file.Name} are {length} bytes, așteptat {file.SizeBytes}.");
        }

        if (!await IsFileVerifiedAsync(part, file, ct))
        {
            File.Delete(part);
            throw new InvalidOperationException($"SHA-256 nu corespunde pentru {file.Name}; fișierul parțial a fost șters.");
        }

        File.Move(part, target, overwrite: true);
        logger.LogInformation("Download verified: {Model}/{File}", model.Id, file.Name);
    }

    private async Task<bool> IsFileVerifiedAsync(string path, AiModelFile expected, CancellationToken ct)
    {
        if (!paths.IsInsideModels(path) || !File.Exists(path))
        {
            return false;
        }

        var info = new FileInfo(path);
        if (info.Length != expected.SizeBytes)
        {
            return false;
        }

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 1024,
            useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant() == expected.Sha256;
    }

    private void EnsureFreeSpace(long sizeBytes)
    {
        var drive = new DriveInfo(Path.GetPathRoot(paths.ModelsDirectory)!);
        var needed = sizeBytes + (long)(sizeBytes * 0.1) + 512L * 1024 * 1024;
        if (drive.AvailableFreeSpace < needed)
        {
            throw new InvalidOperationException(
                $"Spațiu insuficient: sunt necesari aproximativ {needed / 1024 / 1024} MB, liberi {drive.AvailableFreeSpace / 1024 / 1024} MB.");
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(30),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        };
        var client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LectureCompanion-LocalAI/0.5");
        return client;
    }
}
