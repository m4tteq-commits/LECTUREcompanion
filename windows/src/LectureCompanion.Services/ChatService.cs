using System.Text;
using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Data;
using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Services;

public sealed record ChatCitation(
    string ChunkId,
    string SourceType,
    string SourceId,
    string Title,
    string? Section,
    long? StartMs,
    long? EndMs,
    int? Page,
    string Origin,
    string Snippet,
    string? LectureId,
    string? CourseId);

public sealed record ChatSegment(
    string Text,
    string Origin,
    IReadOnlyList<string> CitationIds);

public sealed record ChatMessageView(
    ChatMessageEntity Message,
    IReadOnlyList<ChatCitation> Citations,
    IReadOnlyList<ChatSegment> Segments);

public sealed record ChatConversationView(
    ChatConversationEntity Conversation,
    int MessageCount);

public sealed record ChatScope(
    string Mode = AiChatModes.All,
    string? LectureId = null,
    string? CourseId = null,
    bool CourseOnly = true);

public sealed record ChatAskRequest(
    string ConversationId,
    string Question,
    ChatScope Scope,
    string? ModelId = null,
    bool IsVoice = false);

public sealed record ChatAskResult(
    ChatMessageView UserMessage,
    ChatMessageView AssistantMessage,
    bool UsedGeneralKnowledge);

/// <summary>Sends a grounded prompt to the local engine. Implementations never use the cloud.</summary>
public interface IChatCompletion
{
    Task<AiChatResult> CompleteAsync(AiChatRequest request, CancellationToken ct = default);
}

public sealed class LocalAiChatCompletion(ILocalAiClient client) : IChatCompletion
{
    public Task<AiChatResult> CompleteAsync(AiChatRequest request, CancellationToken ct = default) =>
        client.ChatAsync(request, ct);
}

public interface IChatService
{
    Task<string> CreateConversationAsync(
        string? title = null,
        ChatScope? scope = null,
        CancellationToken ct = default);
    Task<IReadOnlyList<ChatConversationView>> GetConversationsAsync(
        bool includeArchived = false,
        CancellationToken ct = default);
    Task<ChatConversationView?> GetConversationAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessageView>> GetMessagesAsync(
        string conversationId,
        CancellationToken ct = default);
    Task RenameConversationAsync(string id, string title, CancellationToken ct = default);
    Task SetArchivedAsync(string id, bool archived, CancellationToken ct = default);
    Task DeleteConversationAsync(string id, CancellationToken ct = default);
    Task<ChatAskResult> AskAsync(ChatAskRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default);
    Task<RagIndexStats> GetIndexStatsAsync(CancellationToken ct = default);
    Task<RagRebuildResult> RebuildIndexAsync(CancellationToken ct = default);
}

/// <summary>
/// Local chat orchestration: retrieve grounded fragments, ask the engine for a
/// cited answer, validate citation ids, and persist the turn. When the engine is
/// unavailable (or returns nothing usable) the service falls back to a purely
/// extractive answer built from the retrieved course text, never to an invented
/// professor statement. With no evidence it refuses explicitly.
/// </summary>
public sealed class ChatService(
    IDbContextFactory<LectureCompanionDbContext> factory,
    IRagService rag,
    IChatCompletion completion,
    Func<long>? clock = null) : IChatService
{
    public const string DefaultModelId = "qwen2.5-3b-instruct-q4_k_m";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly Func<long> _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public async Task<string> CreateConversationAsync(
        string? title = null,
        ChatScope? scope = null,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = _clock();
        var conversation = new ChatConversationEntity
        {
            Id = UuidV7.NewId(now),
            Title = string.IsNullOrWhiteSpace(title) ? "Conversație nouă" : title.Trim(),
            ScopeJson = scope is null ? null : JsonSerializer.Serialize(scope, JsonOptions),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.ChatConversations.Add(conversation);
        await db.SaveChangesAsync(ct);
        return conversation.Id;
    }

    public async Task<IReadOnlyList<ChatConversationView>> GetConversationsAsync(
        bool includeArchived = false,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conversations = await db.ChatConversations.AsNoTracking()
            .Where(c => includeArchived || !c.IsArchived)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync(ct);
        var counts = await db.ChatMessages.AsNoTracking()
            .GroupBy(m => m.ConversationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, ct);
        return conversations
            .Select(c => new ChatConversationView(c, counts.GetValueOrDefault(c.Id)))
            .ToList();
    }

    public async Task<ChatConversationView?> GetConversationAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conversation = await db.ChatConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return null;
        }

        var count = await db.ChatMessages.CountAsync(m => m.ConversationId == id, ct);
        return new ChatConversationView(conversation, count);
    }

    public async Task<IReadOnlyList<ChatMessageView>> GetMessagesAsync(
        string conversationId,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var messages = await db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(ct);
        return messages.Select(ToView).ToList();
    }

    public async Task RenameConversationAsync(string id, string title, CancellationToken ct = default)
    {
        var trimmed = title?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new ArgumentException("Titlul nu poate fi gol.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var conversation = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == id, ct)
                           ?? throw new InvalidOperationException("Conversația nu există.");
        conversation.Title = trimmed;
        conversation.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task SetArchivedAsync(string id, bool archived, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conversation = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == id, ct)
                           ?? throw new InvalidOperationException("Conversația nu există.");
        conversation.IsArchived = archived;
        conversation.UpdatedAt = _clock();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteConversationAsync(string id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conversation = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return;
        }

        db.ChatConversations.Remove(conversation);
        await db.SaveChangesAsync(ct);
    }

    public async Task<ChatAskResult> AskAsync(ChatAskRequest request, CancellationToken ct = default)
    {
        var question = request.Question?.Trim();
        if (string.IsNullOrWhiteSpace(question))
        {
            throw new ArgumentException("Întrebarea nu poate fi goală.");
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        var conversation = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == request.ConversationId, ct)
                           ?? throw new InvalidOperationException("Conversația nu există.");

        var prior = await db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversation.Id)
            .OrderByDescending(m => m.CreatedAt)
            .Take(8)
            .ToListAsync(ct);
        prior.Reverse();

        // Incremental indexing is hash-based, so this is cheap when nothing
        // changed and catches edits made since the previous question.
        await SafeIndexAsync(request.Scope, ct);

        var query = BuildQuery(question, request.Scope);
        var hits = await rag.SearchAsync(query, ct);
        // RRF scores are tiny by design. Evidence needs a real FTS match or a
        // strong vector score plus at least one shared content token, so a
        // question about an unrelated topic is refused instead of answered from
        // a fragment that only shares stopwords. See RagEvidence.
        var usable = hits
            .Where(h => RagEvidence.IsSupported(question, h))
            .ToList();
        var courseOnly = request.Scope.CourseOnly;
        var allowGeneral = !courseOnly;
        var citations = usable.Select(ToCitation).ToList();
        var history = prior.Select(m => new AiChatHistoryMessage(m.Role, m.Content)).ToList();

        AiChatResult result;
        var usedGeneral = false;
        if (usable.Count == 0)
        {
            if (allowGeneral)
            {
                result = await SafeCompleteAsync(
                    new AiChatRequest(
                        ResolveModel(request.ModelId),
                        question,
                        "ro",
                        request.Scope.Mode,
                        [],
                        history),
                    ct);
                usedGeneral = true;
            }
            else
            {
                result = Refusal(
                    "Nu găsesc informația în materialele tale. Sunt în modul „doar din curs”, " +
                    "așa că nu inventez un răspuns. Reformulează sau selectează alt context.");
            }
        }
        else
        {
            var context = usable.Select(hit => new AiChatContextChunk(
                hit.ChunkId,
                hit.SourceType,
                hit.SourceId,
                hit.LectureId,
                hit.CourseId,
                hit.Title,
                hit.Section,
                hit.StartMs,
                hit.EndMs,
                hit.Page,
                hit.Text,
                hit.Origin,
                hit.Score)).ToList();
            var aiRequest = new AiChatRequest(
                ResolveModel(request.ModelId),
                question,
                "ro",
                request.Scope.Mode,
                context,
                history);
            try
            {
                result = await completion.CompleteAsync(aiRequest, ct);
                if (result.InsufficientEvidence || result.Segments.Count == 0)
                {
                    result = ExtractiveResult(usable);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result = ExtractiveResult(usable);
            }
        }

        var segments = ValidateSegments(result.Segments, usable);
        if (segments.Count == 0 && !string.IsNullOrWhiteSpace(result.AnswerText))
        {
            segments =
            [
                new ChatSegment(
                    result.AnswerText.Trim(),
                    allowGeneral && usable.Count == 0 ? AiChatOrigins.General : AiChatOrigins.Ai,
                    []),
            ];
        }

        if (segments.Count == 0)
        {
            result = Refusal(
                "Nu am putut produce un răspuns verificabil din sursele selectate. " +
                "Încearcă o întrebare mai concretă sau selectează alt context.");
            segments =
            [
                new ChatSegment(result.AnswerText, AiChatOrigins.Verify, []),
            ];
        }

        var answerText = string.Join(" ", segments.Select(s => s.Text)).Trim();
        var usedIds = segments
            .SelectMany(s => s.CitationIds)
            .Where(id => usable.Any(h => h.ChunkId == id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var usedCitations = citations.Where(c => usedIds.Contains(c.ChunkId)).ToList();
        var now = _clock();
        var userMessage = new ChatMessageEntity
        {
            Id = UuidV7.NewId(now),
            ConversationId = conversation.Id,
            Role = "user",
            Content = question,
            Mode = request.Scope.Mode,
            IsVoice = request.IsVoice,
            CreatedAt = now,
        };
        var assistant = new ChatMessageEntity
        {
            Id = UuidV7.NewId(now + 1),
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = answerText,
            CitationsJson = JsonSerializer.Serialize(usedCitations, JsonOptions),
            SegmentsJson = JsonSerializer.Serialize(segments, JsonOptions),
            Mode = request.Scope.Mode,
            InsufficientEvidence = result.InsufficientEvidence,
            CreatedAt = now + 1,
        };
        db.ChatMessages.AddRange(userMessage, assistant);
        if (string.IsNullOrWhiteSpace(conversation.Title) || conversation.Title == "Conversație nouă")
        {
            conversation.Title = AutoTitle(question);
        }

        conversation.UpdatedAt = now + 1;
        await db.SaveChangesAsync(ct);

        return new ChatAskResult(
            ToView(userMessage),
            ToView(assistant),
            usedGeneral);
    }

    public Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default) =>
        rag.SearchAsync(query, ct);

    public Task<RagIndexStats> GetIndexStatsAsync(CancellationToken ct = default) =>
        rag.GetStatsAsync(ct);

    public Task<RagRebuildResult> RebuildIndexAsync(CancellationToken ct = default) =>
        rag.RebuildAsync(ct);

    private async Task SafeIndexAsync(ChatScope scope, CancellationToken ct)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(scope.LectureId))
            {
                await rag.IndexLectureAsync(scope.LectureId!, ct);
            }
            else
            {
                await rag.IndexAllAsync(ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Retrieval can still use the previous index.
        }
    }

    private async Task<AiChatResult> SafeCompleteAsync(AiChatRequest request, CancellationToken ct)
    {
        try
        {
            return await completion.CompleteAsync(request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Refusal(
                "Modelul local nu este disponibil momentan. Întrebarea a fost păstrată, " +
                "dar nu pot genera un răspuns fără surse în acest mod.");
        }
    }

    private static RagQuery BuildQuery(string question, ChatScope scope) => new(
        question,
        string.IsNullOrWhiteSpace(scope.LectureId) ? null : scope.LectureId,
        string.IsNullOrWhiteSpace(scope.CourseId) ? null : scope.CourseId,
        null,
        8);

    private static string ResolveModel(string? modelId) =>
        string.IsNullOrWhiteSpace(modelId) ? DefaultModelId : modelId!;

    private static List<ChatSegment> ValidateSegments(
        IReadOnlyList<AiChatAnswerSegment>? segments,
        IReadOnlyList<RagHit> hits)
    {
        var valid = hits.Select(h => h.ChunkId).ToHashSet(StringComparer.Ordinal);
        var result = new List<ChatSegment>();
        foreach (var segment in segments ?? [])
        {
            var text = segment.Text?.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var ids = (segment.CitationIds ?? [])
                .Where(valid.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var origin = NormalizeOrigin(segment.Origin, ids.Count > 0);
            result.Add(new ChatSegment(text, origin, ids));
        }

        return result;
    }

    private static string NormalizeOrigin(string? origin, bool hasCitations)
    {
        var value = (origin ?? string.Empty).Trim().ToLowerInvariant();
        return value switch
        {
            AiChatOrigins.Course => hasCitations ? AiChatOrigins.Course : AiChatOrigins.Ai,
            AiChatOrigins.Ai => AiChatOrigins.Ai,
            AiChatOrigins.General => AiChatOrigins.General,
            AiChatOrigins.Verify => AiChatOrigins.Verify,
            _ => hasCitations ? AiChatOrigins.Course : AiChatOrigins.Ai,
        };
    }

    private static AiChatResult ExtractiveResult(IReadOnlyList<RagHit> hits)
    {
        var segments = new List<AiChatAnswerSegment>();
        foreach (var hit in hits.Take(4))
        {
            segments.Add(new AiChatAnswerSegment(
                RagText.Truncate(hit.Text, 420),
                hit.Origin,
                [hit.ChunkId]));
        }

        var answer = string.Join(" ", segments.Select(s => s.Text));
        return new AiChatResult(
            DefaultModelId,
            "extractive-v1",
            "local",
            0,
            0,
            null,
            0,
            0,
            null,
            null,
            answer,
            segments,
            segments.SelectMany(s => s.CitationIds).Distinct(StringComparer.Ordinal).ToList(),
            false,
            ["Modelul LLM nu a răspuns; răspunsul este extras direct din fragmentele găsite."]);
    }

    private static AiChatResult Refusal(string message) => new(
        DefaultModelId,
        "refusal-v1",
        "local",
        0,
        0,
        null,
        0,
        0,
        null,
        null,
        message,
        [new AiChatAnswerSegment(message, AiChatOrigins.Verify, [])],
        [],
        true,
        []);

    private static ChatCitation ToCitation(RagHit hit) => new(
        hit.ChunkId,
        hit.SourceType,
        hit.SourceId,
        hit.Title,
        hit.Section,
        hit.StartMs,
        hit.EndMs,
        hit.Page,
        hit.Origin,
        RagText.Truncate(hit.Text, 360),
        hit.LectureId,
        hit.CourseId);

    private static ChatMessageView ToView(ChatMessageEntity message) => new(
        message,
        DeserializeList<ChatCitation>(message.CitationsJson),
        DeserializeList<ChatSegment>(message.SegmentsJson));

    private static List<T> DeserializeList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string AutoTitle(string question)
    {
        var cleaned = StringBuilderQuestion(question);
        return cleaned.Length <= 64 ? cleaned : cleaned[..64].TrimEnd() + "…";
    }

    private static string StringBuilderQuestion(string question)
    {
        var builder = new StringBuilder(question.Length);
        foreach (var ch in question.Trim())
        {
            builder.Append(char.IsControl(ch) ? ' ' : ch);
        }

        return string.Join(' ', builder.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
