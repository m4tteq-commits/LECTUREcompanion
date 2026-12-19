using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.Services;

public sealed record StudioEditField(string Key, string Section, string Label, string Value, string Origin)
{
    public ImmutableArray<string> SourceAliases { get; init; } = [];
}
public sealed record StudioEdit(string Key, string Value);

public sealed class StudioDocument
{
    internal StudioDocument(string jobId, int version, StudyGuidePreview preview, ImmutableArray<string> warnings, string? approvedHash = null)
    {
        JobId = jobId;
        Version = version;
        Preview = preview;
        Warnings = warnings;
        AcademicReview = preview.AcademicAssessment;
        IsAcademicallyApproved = AcademicReview.CanApprove && approvedHash == AcademicReview.DocumentSha256;
    }

    public string JobId { get; }
    public int Version { get; }
    public StudyGuideDocumentV2 Document => Preview.Document.Document;
    public ImmutableArray<string> Warnings { get; }
    public IEnumerable<string> GenerationWarnings => Preview.Result.Warnings
        .Concat(Preview.SourceNotices.Select(notice => $"Sursă {notice.Material.Id}: {notice.Code}"));
    internal StudyGuidePreview Preview { get; }
    public StudyGuideAcademicAssessment AcademicReview { get; }
    public bool IsAcademicallyApproved { get; }
    public bool CanPreview => PdfExportService.HasCompleteStudyGuideCoverage(Preview);
    public bool CanPrint => CanPreview && IsAcademicallyApproved;
}

/// <summary>Local revisions of a validated job, bound to its original snapshot and coverage ledger.</summary>
public sealed class StudyGuideDraftService(StudyGuideWorkflow workflow, IAppPaths paths)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _save = new(1, 1);

    private sealed record DraftFile(int Version, string SnapshotHash, string Envelope, ImmutableArray<string> Warnings, string? ApprovedHash = null);
    private sealed record Binding(StudioEditField Field, JsonNode Parent, string Property, JsonObject? Attribution);

    public async Task<StudioDocument> OpenAsync(string jobId, CancellationToken ct = default)
    {
        var preview = await workflow.ReadAsync(jobId, ct) ?? throw new InvalidOperationException("Documentul nu este finalizat.");
        var file = await ReadAsync(jobId, ct);
        if (file is null)
            return new(jobId, 0, preview, []);
        if (file.SnapshotHash != preview.Document.Document.SourceSnapshotHash)
            throw new InvalidDataException("Editarea salvată aparține altui snapshot.");
        return new(jobId, file.Version, Revalidate(preview, JsonNode.Parse(file.Envelope)!.AsObject()), file.Warnings, file.ApprovedHash);
    }

    internal async Task<IReadOnlyList<StudioDocument>> HistoryAsync(string jobId, CancellationToken ct)
    {
        await _save.WaitAsync(ct);
        try
        {
            var basis = await workflow.ReadAsync(jobId, ct) ?? throw new InvalidDataException("Rezultatul original lipsește.");
            var target = PathFor(jobId);
            var entries = new SortedDictionary<int, StudioDocument> { [0] = new(jobId, 0, basis, []) };
            if (Directory.Exists(target + ".history"))
                foreach (var path in Directory.EnumerateFiles(target + ".history", "*.json"))
                    await AddAsync(path);
            if (File.Exists(target))
                await AddAsync(target);
            return entries.Values.ToArray();

            async Task AddAsync(string path)
            {
                var saved = JsonSerializer.Deserialize<DraftFile>(await File.ReadAllTextAsync(path, ct), Json)
                    ?? throw new InvalidDataException("Versiunea istorică nu poate fi citită.");
                if (saved.SnapshotHash != basis.Document.Document.SourceSnapshotHash)
                    throw new InvalidDataException("Versiunea istorică aparține altui snapshot.");
                entries[saved.Version] = new(jobId, saved.Version,
                    Revalidate(basis, JsonNode.Parse(saved.Envelope)!.AsObject()), saved.Warnings, saved.ApprovedHash);
            }
        }
        finally { _save.Release(); }
    }

    public Task<StudioDocument> ApproveAcademicReviewAsync(StudioDocument document, CancellationToken ct = default)
    {
        if (!document.CanPreview || !document.AcademicReview.CanApprove)
            throw new InvalidDataException("Corectează problemele academice blocante și verifică acoperirea surselor.");
        if (document.IsAcademicallyApproved)
            return Task.FromResult(document);
        return StoreAsync(document, document.Preview, document.Warnings, ct, document.AcademicReview.DocumentSha256);
    }

    public static string? DiagramPreview(StudyGuideDiagram diagram) => DiagramSvgRenderer.Render(diagram);

    public IReadOnlyList<StudioEditField> Fields(StudioDocument document) =>
        Bindings(Envelope(document.Preview)["wire"]!.AsObject()).Select(binding =>
        {
            var field = binding.Field;
            return !document.IsAcademicallyApproved && document.AcademicReview.Findings.Any(finding =>
                ("/" + field.Key).StartsWith(finding.Path + "/", StringComparison.Ordinal) || "/" + field.Key == finding.Path)
                ? field with { Origin = field.Origin.Length == 0 ? "De verificat" : field.Origin + " · De verificat" }
                : field;
        }).ToArray();

    public async Task<StudioDocument> SaveAsync(StudioDocument document, IEnumerable<StudioEdit> edits, CancellationToken ct = default)
    {
        var envelope = Envelope(document.Preview);
        var bindings = Bindings(envelope["wire"]!.AsObject()).ToDictionary(binding => binding.Field.Key, StringComparer.Ordinal);
        var warnings = document.Warnings.ToBuilder();
        var changed = false;
        foreach (var edit in edits)
        {
            if (!bindings.TryGetValue(edit.Key, out var item))
                throw new InvalidDataException("Câmpul editat nu există în această versiune.");
            if (item.Field.Value == edit.Value)
                continue;
            changed = true;
            if (item.Parent is JsonArray array)
                array[int.Parse(item.Property, System.Globalization.CultureInfo.InvariantCulture)] = edit.Value;
            else
                item.Parent[item.Property] = edit.Value;
            if (item.Attribution is { } provenance &&
                (provenance["origin"]?.GetValue<string>() == "course" || provenance["sourceAliases"] is JsonArray { Count: > 0 }))
            {
                if (provenance["origin"] is not null)
                    provenance["origin"] = "ai";
                provenance["sourceAliases"] = new JsonArray();
                var warning = $"Editezi conținutul atribuit unei surse în „{item.Field.Section}”. Citarea a fost retrasă.";
                if (!warnings.Contains(warning))
                    warnings.Add(warning);
            }
        }
        if (!changed)
            return document;
        return await StoreAsync(document, Revalidate(document.Preview, envelope), warnings.ToImmutable(), ct);
    }

    public async Task<StudioDocument> ApplyChapterAsync(StudioDocument document, string regeneratedJobId, string chapterId,
        CancellationToken ct = default)
    {
        var proposal = await workflow.ReadAsync(regeneratedJobId, ct) ??
            throw new InvalidOperationException("Propunerea de capitol nu este finalizată.");
        if (proposal.Result.ParentJobId != document.JobId || proposal.Result.RevisedChapterId != chapterId ||
            proposal.Document.Document.SourceSnapshotHash != document.Document.SourceSnapshotHash)
            throw new InvalidDataException("Propunerea nu corespunde capitolului și snapshot-ului.");
        var envelope = Envelope(document.Preview);
        var current = envelope["wire"]!.AsObject();
        var revised = Envelope(proposal)["wire"]!.AsObject();
        var chapters = current["chapters"]!.AsArray();
        var target = chapters.OfType<JsonObject>().Single(chapter => chapter["id"]!.GetValue<string>() == chapterId);
        var replacement = revised["chapters"]!.AsArray().OfType<JsonObject>()
            .Single(chapter => chapter["id"]!.GetValue<string>() == chapterId);
        // Keep existing edited artifacts and all other chapters. Import a new artifact only if the replacement needs it.
        foreach (var (key, reference) in new[] { ("tables", "tableId"), ("diagrams", "diagramId") })
        {
            var assets = current[key]!.AsArray();
            foreach (var block in replacement["blocks"]!.AsArray().OfType<JsonObject>())
                if (block[reference]?.GetValue<string>() is { } id &&
                    !assets.OfType<JsonObject>().Any(asset => asset["id"]?.GetValue<string>() == id))
                    assets.Add(revised[key]!.AsArray().OfType<JsonObject>()
                        .Single(asset => asset["id"]?.GetValue<string>() == id).DeepClone());
        }
        chapters[chapters.IndexOf(target)] = replacement.DeepClone();
        return await StoreAsync(document, Revalidate(document.Preview, envelope),
            document.Warnings.Add($"Capitolul {chapterId} a fost actualizat prin confirmare explicită."), ct);
    }

    private static StudyGuidePreview Revalidate(StudyGuidePreview basis, JsonObject envelope)
    {
        var pinned = basis.SourceContext ?? throw new InvalidDataException("Snapshot indisponibil.");
        var result = StudyGuideContract.ReadV2(envelope.ToJsonString(Json), pinned.Snapshot, pinned.Plan);
        if (result.Value is not { } valid)
        {
            var issue = result.Issues[0];
            throw new InvalidDataException($"Editarea nu poate fi salvată. {issue.Stage} · {issue.Path} · {issue.Code}");
        }
        return basis with { Document = valid };
    }

    private async Task<StudioDocument> StoreAsync(StudioDocument document, StudyGuidePreview edited,
        ImmutableArray<string> warnings, CancellationToken ct, string? approvedHash = null)
    {
        await _save.WaitAsync(ct);
        try
        {
            if ((await ReadAsync(document.JobId, ct))?.Version is { } latest ? latest != document.Version : document.Version != 0)
                throw new InvalidOperationException("Documentul a fost salvat din alt editor. Redeschide ultima versiune.");
            var next = document.Version + 1;
            var target = PathFor(document.JobId);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target))
            {
                var history = target + ".history";
                Directory.CreateDirectory(history);
                var archive = Path.Combine(history, $"{document.Version:D10}.json");
                if (!File.Exists(archive))
                    File.Copy(target, archive, overwrite: false);
            }
            var temp = target + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(new DraftFile(next,
                    edited.Document.Document.SourceSnapshotHash, StudyGuideContract.Serialize(edited.Document), warnings, approvedHash), Json), ct);
                ct.ThrowIfCancellationRequested();
                File.Move(temp, target, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }
            return new(document.JobId, next, edited, warnings, approvedHash);
        }
        finally
        {
            _save.Release();
        }
    }

    private async Task<DraftFile?> ReadAsync(string jobId, CancellationToken ct)
    {
        var file = PathFor(jobId);
        return File.Exists(file) ? JsonSerializer.Deserialize<DraftFile>(await File.ReadAllTextAsync(file, ct), Json)
            ?? throw new InvalidDataException("Editarea locală este invalidă.") : null;
    }

    private string PathFor(string jobId)
    {
        if (!Guid.TryParseExact(jobId, "D", out _))
            throw new ArgumentException("ID de job invalid.", nameof(jobId));
        return Path.Combine(paths.RootDirectory, "ai-studio", "drafts", jobId.ToLowerInvariant() + ".json");
    }

    internal static JsonObject Envelope(StudyGuidePreview preview) =>
        JsonNode.Parse(StudyGuideContract.Serialize(preview.Document))!.AsObject();

    private static IEnumerable<Binding> Bindings(JsonObject wire)
    {
        yield return new(new("title", "Document", "Titlu", wire["title"]!.GetValue<string>(), ""), wire, "title", null);
        foreach (var (key, section) in new[]
        {
            ("executiveSummary","Rezumat"), ("learningObjectives","Obiective"), ("keyPoints","Idei-cheie"),
            ("definitions","Definiții"), ("formulas","Formule"), ("examples","Exemple"), ("tables","Tabele"),
            ("diagrams","Diagrame"), ("conclusions","Concluzii"), ("glossary","Glosar"), ("uncertain","De verificat")
        })
            foreach (var binding in Walk(wire[key]!, key, section, null, "", null))
                yield return binding;
        foreach (var (chapter, index) in wire["chapters"]!.AsArray().OfType<JsonObject>().Select((chapter, i) => (chapter, i)))
        {
            var label = $"{chapter["order"]}. {chapter["title"]!.GetValue<string>()}";
            foreach (var binding in Walk(chapter, $"chapters/{index}", label, null, "", null))
                yield return binding;
        }
    }

    private static IEnumerable<Binding> Walk(JsonNode node, string key, string section, JsonObject? owner,
        string name, JsonNode? parent)
    {
        if (node is JsonValue value)
        {
            if (parent is not null && value.TryGetValue<string>(out var text) && text is not null)
            {
                var origin = owner?["origin"]?.GetValue<string>() switch
                {
                    "course" => "Din curs",
                    "ai" => "Explicație AI",
                    _ => section == "De verificat" ? section : ""
                };
                var aliases = owner?["sourceAliases"]?.AsArray().Select(alias => alias!.GetValue<string>()).ToImmutableArray() ?? [];
                yield return new(new(key, section, Label(key, name), text, origin) { SourceAliases = aliases }, parent, name, owner);
            }
            yield break;
        }
        if (node is JsonArray array)
        {
            for (var index = 0; index < array.Count; index++)
                if (array[index] is { } child)
                    foreach (var binding in Walk(child, $"{key}/{index}", section, owner,
                        index.ToString(System.Globalization.CultureInfo.InvariantCulture), array))
                        yield return binding;
        }
        else if (node is JsonObject obj)
        {
            var attributed = obj["origin"] is not null || obj.ContainsKey("reason") ? obj : owner;
            foreach (var (property, child) in obj)
            {
                if (child is null || property is "id" or "type" or "level" or "order" or "origin" or "sourceAliases" or
                    "kind" or "tableId" or "diagramId")
                    continue;
                foreach (var binding in Walk(child, $"{key}/{property}", section, attributed, property, obj))
                    yield return binding;
            }
        }
    }

    private static string Label(string key, string property)
    {
        var parts = key.Split('/');
        for (var i = 0; i + 2 < parts.Length; i++)
            if (parts[i] == "rows" && int.TryParse(parts[i + 1], out var row) && int.TryParse(parts[i + 2], out var col))
                return $"Rând {row + 1} · Coloană {col + 1}";
        return property switch
        {
            "title" => "Titlu", "text" => "Text", "intro" => "Introducere", "name" => "Denumire",
            "context" => "Context", "explanation" => "Explicație", "term" => "Termen", "definition" => "Definiție",
            "latex" => "LaTeX", "plainText" => "Formulă afișată", "meaning" => "Semnificație", "symbol" => "Simbol",
            "unit" => "Unitate", "conditions" => "Condiții", "altText" => "Descrierea diagramei", "label" => "Etichetă",
            "from" => "Nod de plecare", "to" => "Nod de sosire", "caption" => "Descrierea tabelului",
            "reason" => "Motiv", "result" => "Rezultat",
            _ => key.Contains("/columns/", StringComparison.Ordinal) ? $"Antet {int.Parse(property) + 1}" :
                key.Contains("/steps/", StringComparison.Ordinal) ? $"Pas {int.Parse(property) + 1}" : "Conținut"
        };
    }
}
