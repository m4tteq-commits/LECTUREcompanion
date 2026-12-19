using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.Services;

public sealed record StudioShareRecipient(string Id, string Name, bool HasCourseGrant, bool Eligible);
public sealed record StudioShareOptions(string CourseId, string CourseTitle, StudioShareRecipient[] Recipients);

public sealed class StudioDocumentSync(IAppPaths paths, StudyGuideDraftService drafts, ISettingsService settings, ISecretStore secrets)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1, 1);
    private string Root => Path.Combine(paths.RootDirectory, "remote-ai-worker");

    public async Task<StudioShareOptions> GetShareOptionsAsync(StudioDocument document, string course, ISyncService sync,
        CancellationToken ct)
    {
        var (client, _, _) = await ConnectShareAsync(sync, ct);
        using var api = client;
        return await api.GetShareOptionsAsync(Guid.Parse(document.JobId), course,
            document.Preview.SourceContext!.Snapshot.LectureId, ct);
    }

    public async Task ShareAsync(StudioDocument document, string recipient, string course, ISyncService sync, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var job = Guid.Parse(document.JobId);
            var directory = DirectoryFor(job);
            var path = Path.Combine(directory, "document-sync.json");
            var (client, origin, device) = await ConnectShareAsync(sync, ct);
            using var api = client;
            var identity = new Identity(course, document.Preview.SourceContext!.Snapshot.LectureId, origin.Authority, device, recipient);
            if (File.Exists(path) && await ReadAsync<Identity>(path, ct) != identity)
                throw new InvalidOperationException("Destinatarul sau identitatea existentă a documentului diferă.");
            var history = await drafts.HistoryAsync(document.JobId, ct);
            await api.ShareDocumentAsync(job, recipient, course, identity.LectureId, ct);
            Directory.CreateDirectory(directory);
            if (!File.Exists(path))
                await WriteAsync(path, identity, ct);
            var queued = Versions(directory).LastOrDefault();
            var lastVersion = -1;
            if (queued is not null)
            {
                using var previous = JsonDocument.Parse((await ReadAsync<Pending>(queued, ct)).Payload);
                lastVersion = previous.RootElement.GetProperty("documentVersion").GetInt32();
            }
            foreach (var item in history.Where(item => item.Version > lastVersion))
                await StageCore(item, null, identity, directory, ct);
            await FlushDocumentAsync(api, job, directory, ct);
        }
        finally { gate.Release(); }
    }

    private async Task<(AiHostQueueClient Api, Uri Origin, string Device)> ConnectShareAsync(ISyncService sync, CancellationToken ct)
    {
        var prefs = await settings.LoadAsync(ct);
        if (prefs.OfflineOnly || !prefs.ServerReadableDisclosureAccepted ||
            ServerAddressParser.Parse(prefs.ServerUrl) is not ServerAddressResult.Valid { Secure: true } server)
            throw new InvalidOperationException("Conexiunea HTTPS către backend nu este disponibilă.");
        var origin = new Uri(ServerAddressParser.WithPort(server.BaseUrl, prefs.ServerPort));
        var overview = await sync.GetOverviewAsync(ct);
        var token = await secrets.LoadAsync("device-token", ct);
        if (!overview.Paired || overview.DeviceId is not { } device || token is null)
            throw new InvalidOperationException("Împerechează laptopul cu backendul.");
        var api = new AiHostQueueClient(origin, token, prefs.TlsCaPin);
        try
        {
            if (!await api.IsHostAsync(device, ct))
                throw new InvalidOperationException("Laptopul nu este înregistrat ca AI Host.");
            return (api, origin, device);
        }
        catch
        {
            api.Dispose();
            throw;
        }
    }

    internal async Task StageInitialAsync(AiHostLease lease, StudyGuidePreview preview, string origin, string device, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var directory = DirectoryFor(lease.Job.JobId);
            var identity = new Identity(lease.Request.CourseId, lease.Request.LectureId, origin, device);
            var identityPath = Path.Combine(directory, "document-sync.json");
            if (!File.Exists(identityPath))
                await WriteAsync(identityPath, identity, ct);
            if (!Versions(directory).Any())
                await StageCore(new StudioDocument(lease.Job.JobId.ToString("D"), 0, preview, []), null, identity, directory, ct);
        }
        finally { gate.Release(); }
    }

    public async Task StageAsync(StudioDocument document, PdfExportResult? pdf, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var directory = DirectoryFor(Guid.Parse(document.JobId));
            var identityPath = Path.Combine(directory, "document-sync.json");
            if (File.Exists(identityPath))
                await StageCore(document, pdf, await ReadAsync<Identity>(identityPath, ct), directory, ct);
        }
        finally { gate.Release(); }
    }

    public async Task<StudioDocument> ImportAndroidEditsAsync(StudioDocument local, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var job = Guid.Parse(local.JobId);
            var directory = DirectoryFor(job);
            var metadata = Path.Combine(directory, "document-sync.json");
            if (!File.Exists(metadata) || Versions(directory).Any(path => !File.Exists(path + ".sent")))
                throw new InvalidOperationException("Documentul trebuie sincronizat înainte de a prelua editările.");
            var identity = await ReadAsync<Identity>(metadata, ct);
            var prefs = await settings.LoadAsync(ct);
            if (prefs.OfflineOnly || !prefs.ServerReadableDisclosureAccepted ||
                ServerAddressParser.Parse(prefs.ServerUrl) is not ServerAddressResult.Valid { Secure: true } server)
                throw new InvalidOperationException("Conexiunea HTTPS către backend nu este disponibilă.");
            var origin = new Uri(ServerAddressParser.WithPort(server.BaseUrl, prefs.ServerPort));
            if (origin.Authority != identity.Origin)
                throw new InvalidOperationException("Documentul aparține altui backend.");
            var token = await secrets.LoadAsync("device-token", ct) ??
                throw new InvalidOperationException("Împerechează dispozitivul.");
            using var api = new AiHostQueueClient(origin, token, prefs.TlsCaPin);
            if (!await api.IsHostAsync(identity.Device, ct))
                throw new InvalidOperationException("Identitatea AI Host nu corespunde documentului.");
            var history = new Dictionary<Guid, JsonElement>();
            var cursor = 0;
            int count;
            do
            {
                var page = await api.DocumentHistoryAsync(job, cursor, ct);
                count = page.GetArrayLength();
                foreach (var header in page.EnumerateArray())
                {
                    history.Add(header.GetProperty("version_id").GetGuid(), header);
                    cursor = header.GetProperty("revision").GetInt32();
                }
            } while (count == 100);
            var head = history.LastOrDefault(v => !v.Value.GetProperty("conflict").GetBoolean()).Key;
            var current = head;
            var edits = new Dictionary<string, string>(StringComparer.Ordinal);
            while (current != Guid.Empty)
            {
                var response = await api.ReadDocumentAsync(job, current, ct);
                var raw = response.GetProperty("payload").GetString()!;
                if (StudyGuideSourceFragment.HashText(raw) != response.GetProperty("sha256").GetString())
                    throw new InvalidDataException("Hash-ul versiunii sincronizate este invalid.");
                using var document = JsonDocument.Parse(raw);
                var payload = document.RootElement;
                if (payload.TryGetProperty("assessment", out var assessment))
                {
                    if (assessment.GetProperty("documentSha256").GetString() != local.AcademicReview.DocumentSha256)
                        throw new InvalidOperationException("Versiunea Windows a divergat. Rezolvă conflictul înainte de aplicare.");
                    break;
                }
                foreach (var edit in payload.GetProperty("edits").EnumerateArray())
                    edits.TryAdd(edit.GetProperty("key").GetString()!, edit.GetProperty("value").GetString()!);
                current = history[current].GetProperty("parent_id").GetGuid();
            }
            if (edits.Count == 0)
                throw new InvalidOperationException("Nu există editări Android de aplicat în versiunea curentă.");
            var updated = await drafts.SaveAsync(local, edits.Select(edit => new StudioEdit(edit.Key, edit.Value)), ct);
            if (updated.Version == local.Version)
                throw new InvalidOperationException("Editările Android coincid cu textul local.");
            await StageCore(updated, null, identity, directory, ct, head);
            return updated;
        }
        finally { gate.Release(); }
    }

    internal async Task FlushAsync(AiHostQueueClient api, string origin, string device, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (!Directory.Exists(Root))
                return;
            foreach (var directory in Directory.EnumerateDirectories(Root))
            {
                if (!Guid.TryParseExact(Path.GetFileName(directory), "D", out var job))
                    continue;
                var identityPath = Path.Combine(directory, "document-sync.json");
                if (!File.Exists(identityPath))
                    continue;
                var identity = await ReadAsync<Identity>(identityPath, ct);
                if (identity.Origin == origin && identity.Device == device)
                    await FlushDocumentAsync(api, job, directory, ct);
            }
        }
        finally { gate.Release(); }
    }

    private static async Task FlushDocumentAsync(AiHostQueueClient api, Guid job, string directory, CancellationToken ct)
    {
        foreach (var path in Versions(directory))
        {
            if (File.Exists(path + ".sent"))
                continue;
            var entry = await ReadAsync<Pending>(path, ct);
            try
            {
                var receipt = await api.PublishDocumentAsync(job, entry.VersionId, entry.ParentId, entry.Payload,
                    StudyGuideSourceFragment.HashText(entry.Payload), entry.PdfSha256, entry.Pdf, ct);
                await WriteAsync(path + ".sent", receipt, ct);
            }
            catch (AiHostQueueException error) when (error.Status == System.Net.HttpStatusCode.NotFound)
            {
                break;
            }
        }
    }

    private async Task StageCore(StudioDocument document, PdfExportResult? pdf, Identity identity, string directory, CancellationToken ct,
        Guid? parentOverride = null)
    {
        byte[]? pdfBytes = null;
        if (pdf is not null)
        {
            if (!document.CanPrint || !pdf.Verified || pdf.SizeBytes is < 1 or > 12_000_000)
                throw new InvalidDataException("PDF-ul nu este eligibil pentru sincronizare.");
            pdfBytes = await File.ReadAllBytesAsync(pdf.FilePath, ct);
            if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pdfBytes)) != pdf.Sha256)
                throw new InvalidDataException("PDF-ul a fost modificat după export.");
        }
        var snapshot = document.Preview.SourceContext!.Snapshot;
        var payload = JsonSerializer.Serialize(new
        {
            contractVersion = 1, documentId = document.JobId, jobId = document.JobId,
            identity.CourseId, identity.LectureId, documentVersion = document.Version,
            snapshotSha256 = snapshot.Sha256, snapshot, document.Preview.SourceContext.Materials,
            document.Preview.SourceContext.Plan, document = StudyGuideDraftService.Envelope(document.Preview),
            fields = drafts.Fields(document), assessment = document.AcademicReview, document.Warnings, document.GenerationWarnings,
            academicStatus = document.IsAcademicallyApproved ? "approved" :
                !document.CanPreview || !document.AcademicReview.CanApprove ? "blocked" : document.Version == 0 ? "draft" : "review",
            document.CanPrint, pdf = pdf is null ? null : new { sha256 = pdf.Sha256, bytes = pdf.SizeBytes, pdf.PageCount, pdf.FileName },
        }, Json);
        var versions = Versions(directory).ToArray();
        var parent = versions.Length == 0 ? null : await ReadAsync<Pending>(versions[^1], ct);
        if (parent?.Payload == payload && parent.PdfSha256 == pdf?.Sha256)
            return;
        var sequence = (versions.Length + 1).ToString("D10", CultureInfo.InvariantCulture);
        await WriteAsync(Path.Combine(directory, $"doc-{sequence}.json"),
            new Pending(Guid.NewGuid(), parentOverride ?? parent?.VersionId, payload, pdf?.Sha256, pdfBytes), ct);
    }

    private string DirectoryFor(Guid job) => Path.Combine(Root, job.ToString("D"));
    private static IEnumerable<string> Versions(string directory) =>
        Directory.EnumerateFiles(directory, "doc-*.json").Order(StringComparer.Ordinal);

    private static async Task<T> ReadAsync<T>(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return (await JsonSerializer.DeserializeAsync<T>(stream, Json, ct))!;
    }

    private static async Task WriteAsync<T>(string path, T value, CancellationToken ct)
    {
        var temp = path + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, value, Json, ct);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }

    private sealed record Identity(string CourseId, string LectureId, string Origin, string Device, string? Recipient = null);
    private sealed record Pending(Guid VersionId, Guid? ParentId, string Payload, string? PdfSha256, byte[]? Pdf);
}
