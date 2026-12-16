using System.Text.Json;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Infrastructure;
using Microsoft.Data.Sqlite;

namespace LectureCompanion.LocalAI.Jobs;

public sealed record JobRecord(
    string Id,
    string Kind,
    string State,
    double Progress,
    string Stage,
    string? ModelId,
    string? LectureId,
    string InputJson,
    string? ResultJson,
    string? OutputRef,
    string? CheckpointJson,
    int Attempts,
    string? Error,
    bool PauseRequested,
    bool CancelRequested,
    long CreatedAt,
    long UpdatedAt,
    long? StartedAt,
    long? FinishedAt);

/// <summary>
/// Persistent queue and result store. No prompt or transcript text is written
/// to logs; the payload and result live only in jobs.db on this device.
/// </summary>
public sealed class AiJobStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AiPaths _paths;
    private readonly object _gate = new();
    private readonly string _connectionString;

    public AiJobStore(AiPaths paths)
    {
        _paths = paths;
        if (OperatingSystem.IsLinux())
        {
            foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
                LinuxPrivateFiles.CheckStateFile(paths.JobsDatabase + suffix);
            using var file = new FileStream(paths.JobsDatabase, new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.ReadWrite,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            });
        }
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = paths.JobsDatabase,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true,
            DefaultTimeout = 10,
        }.ToString();
        Initialize();
    }

    public string Enqueue(string kind, string? modelId, string? lectureId, object input) =>
        EnqueueCore(UuidV7.NewId(), kind, modelId, lectureId, input, idempotent: false);

    internal string EnqueueStudyGuide(string id, string modelId, string lectureId, StudyGuideJobInput input) =>
        EnqueueCore(id, AiJobKinds.StudyGuide, modelId, lectureId, input, idempotent: true);

    private string EnqueueCore(string id, string kind, string? modelId, string? lectureId, object input, bool idempotent)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_gate)
        {
            var inputJson = JsonSerializer.Serialize(input, JsonOptions);
            if (idempotent && Get(id) is { } existing)
            {
                if (existing.Kind == kind && existing.ModelId == modelId && existing.LectureId == lectureId &&
                    existing.InputJson == inputJson)
                    return id;
                throw new InvalidOperationException("Identificatorul jobului este deja asociat altei cereri.");
            }

            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO jobs (
                    id, kind, state, progress, stage, model_id, lecture_id, input_json,
                    result_json, output_ref, checkpoint_json, attempts, error,
                    pause_requested, cancel_requested, created_at, updated_at, started_at, finished_at)
                VALUES (
                    $id, $kind, 'queued', 0, 'queued', $model, $lecture, $input,
                    NULL, NULL, NULL, 0, NULL, 0, 0, $created, $created, NULL, NULL);
                """;
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$model", (object?)modelId ?? DBNull.Value);
            command.Parameters.AddWithValue("$lecture", (object?)lectureId ?? DBNull.Value);
            command.Parameters.AddWithValue("$input", inputJson);
            command.Parameters.AddWithValue("$created", now);
            command.ExecuteNonQuery();
        }

        return id;
    }

    public JobRecord? Get(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM jobs WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            using var reader = command.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }
    }

    public IReadOnlyList<JobRecord> List(int limit = 100)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT * FROM jobs
                ORDER BY
                    CASE state WHEN 'running' THEN 0 WHEN 'queued' THEN 1 WHEN 'paused' THEN 2 ELSE 3 END,
                    created_at DESC
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            var list = new List<JobRecord>();
            while (reader.Read())
            {
                list.Add(Map(reader));
            }

            return list;
        }
    }

    public IReadOnlyList<JobRecord> ListActiveInstallJobs()
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT * FROM jobs
                WHERE kind = 'model_install' AND state IN ('queued', 'running', 'paused')
                ORDER BY created_at DESC;
                """;
            using var reader = command.ExecuteReader();
            var list = new List<JobRecord>();
            while (reader.Read())
            {
                list.Add(Map(reader));
            }

            return list;
        }
    }

    public bool HasActiveJobForModel(string modelId)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT COUNT(*) FROM jobs
                WHERE model_id = $model AND state IN ('queued', 'running', 'paused');
                """;
            command.Parameters.AddWithValue("$model", modelId);
            return Convert.ToInt64(command.ExecuteScalar()) > 0;
        }
    }

    public JobRecord? ClaimNext()
    {
        lock (_gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            string? id;
            using (var select = connection.CreateCommand())
            {
                select.Transaction = transaction;
                select.CommandText = """
                    SELECT id FROM jobs
                    WHERE state = 'queued' AND cancel_requested = 0 AND
                        (kind <> $studyGuide OR json_extract(input_json, '$.remoteControlled') IS NOT 1 OR remote_permitted(id))
                    ORDER BY created_at
                    LIMIT 1;
                    """;
                select.Parameters.AddWithValue("$studyGuide", AiJobKinds.StudyGuide);
                id = select.ExecuteScalar() as string;
            }

            if (id is null)
            {
                transaction.Rollback();
                return null;
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText = """
                    UPDATE jobs
                    SET state = 'running', attempts = attempts + 1, started_at = $now,
                        updated_at = $now, finished_at = NULL, error = NULL, stage = 'starting'
                    WHERE id = $id AND state = 'queued';
                    """;
                update.Parameters.AddWithValue("$now", now);
                update.Parameters.AddWithValue("$id", id);
                if (update.ExecuteNonQuery() != 1)
                {
                    transaction.Rollback();
                    return null;
                }
            }

            transaction.Commit();
            return Get(id);
        }
    }

    public void Progress(string id, double progress, string stage)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET progress = $progress, stage = $stage, updated_at = $now
                WHERE id = $id AND state = 'running';
                """;
            command.Parameters.AddWithValue("$progress", Math.Clamp(progress, 0, 1));
            command.Parameters.AddWithValue("$stage", stage);
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void SetCheckpoint(string id, string? checkpointJson)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE jobs SET checkpoint_json = $checkpoint WHERE id = $id;";
            command.Parameters.AddWithValue("$checkpoint", (object?)checkpointJson ?? DBNull.Value);
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void Complete(string id, string? outputRef, string resultJson)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs
                SET state = 'completed', progress = 1, stage = 'completed', result_json = $result,
                    output_ref = $output, error = NULL, finished_at = $now, updated_at = $now,
                    pause_requested = 0, cancel_requested = 0
                WHERE id = $id AND state = 'running';
                """;
            command.Parameters.AddWithValue("$result", resultJson);
            command.Parameters.AddWithValue("$output", (object?)outputRef ?? DBNull.Value);
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    internal bool CanContinueStudyGuide(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT 1 FROM jobs WHERE id = $id AND kind = $kind AND state = 'running'
                    AND pause_requested = 0 AND cancel_requested = 0
                    AND (json_extract(input_json, '$.remoteControlled') IS NOT 1 OR remote_permitted(id));
                """;
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$kind", AiJobKinds.StudyGuide);
            return command.ExecuteScalar() is not null;
        }
    }

    internal bool CompleteStudyGuide(string id, string resultJson)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET state = 'completed', progress = 1, stage = 'ready_for_preview',
                    result_json = $result, output_ref = $output, error = NULL, finished_at = $now, updated_at = $now
                WHERE id = $id AND kind = $kind AND state = 'running' AND pause_requested = 0 AND cancel_requested = 0
                    AND (json_extract(input_json, '$.remoteControlled') IS NOT 1 OR remote_permitted(id));
                """;
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$kind", AiJobKinds.StudyGuide);
            command.Parameters.AddWithValue("$result", resultJson);
            command.Parameters.AddWithValue("$output", $"study-guide:{id}");
            command.Parameters.AddWithValue("$now", Now());
            return command.ExecuteNonQuery() == 1;
        }
    }

    public void Fail(string id, string error)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs
                SET state = 'failed', stage = 'failed', error = $error, finished_at = $now,
                    updated_at = $now
                WHERE id = $id AND state = 'running';
                """;
            command.Parameters.AddWithValue("$error", Truncate(error, 4000));
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void MarkPaused(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs
                SET state = 'paused', stage = 'paused', pause_requested = 0, updated_at = $now
                WHERE id = $id AND state = 'running';
                """;
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void MarkCancelled(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs
                SET state = 'cancelled', stage = 'cancelled', finished_at = $now,
                    updated_at = $now, pause_requested = 0, cancel_requested = 0
                WHERE id = $id AND state IN ('running', 'queued', 'paused');
                """;
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public bool RequestPause(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET pause_requested = 1, updated_at = $now
                WHERE id = $id AND state = 'running';
                """;
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            return command.ExecuteNonQuery() == 1;
        }
    }

    public bool RequestCancel(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET cancel_requested = 1, updated_at = $now
                WHERE id = $id AND state IN ('running', 'queued', 'paused');
                """;
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            return command.ExecuteNonQuery() == 1;
        }
    }

    public bool Resume(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET state = 'queued', stage = 'queued', pause_requested = 0,
                    cancel_requested = 0, finished_at = NULL, updated_at = $now
                WHERE id = $id AND state = 'paused';
                """;
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            return command.ExecuteNonQuery() == 1;
        }
    }

    public bool Retry(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET state = 'queued', stage = 'queued', pause_requested = 0,
                    cancel_requested = 0, finished_at = NULL, error = NULL, progress = 0,
                    updated_at = $now
                WHERE id = $id AND (state = 'failed' OR (state = 'cancelled' AND kind = $studyGuide));
                """;
            command.Parameters.AddWithValue("$studyGuide", AiJobKinds.StudyGuide);
            command.Parameters.AddWithValue("$now", Now());
            command.Parameters.AddWithValue("$id", id);
            return command.ExecuteNonQuery() == 1;
        }
    }

    public void RequeueInterrupted()
    {
        lock (_gate)
        {
            using var connection = Open();
            var now = Now();
            using (var paused = connection.CreateCommand())
            {
                paused.CommandText = """
                    UPDATE jobs SET state = 'paused', stage = 'paused', pause_requested = 0,
                        updated_at = $now WHERE state = 'running' AND pause_requested = 1;
                    """;
                paused.Parameters.AddWithValue("$now", now);
                paused.ExecuteNonQuery();
            }

            using (var cancelled = connection.CreateCommand())
            {
                cancelled.CommandText = """
                    UPDATE jobs SET state = 'cancelled', stage = 'cancelled', finished_at = $now,
                        updated_at = $now, cancel_requested = 0
                    WHERE state IN ('running', 'queued') AND cancel_requested = 1;
                    """;
                cancelled.Parameters.AddWithValue("$now", now);
                cancelled.ExecuteNonQuery();
            }

            using (var requeue = connection.CreateCommand())
            {
                requeue.CommandText = """
                    UPDATE jobs SET state = 'queued', stage = 'queued', updated_at = $now
                    WHERE state = 'running';
                    """;
                requeue.Parameters.AddWithValue("$now", now);
                requeue.ExecuteNonQuery();
            }
        }
    }

    private void Initialize()
    {
        Directory.CreateDirectory(_paths.Root);
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                CREATE TABLE IF NOT EXISTS jobs (
                    id TEXT PRIMARY KEY,
                    kind TEXT NOT NULL,
                    state TEXT NOT NULL,
                    progress REAL NOT NULL DEFAULT 0,
                    stage TEXT NOT NULL DEFAULT '',
                    model_id TEXT,
                    lecture_id TEXT,
                    input_json TEXT NOT NULL,
                    result_json TEXT,
                    output_ref TEXT,
                    checkpoint_json TEXT,
                    attempts INTEGER NOT NULL DEFAULT 0,
                    error TEXT,
                    pause_requested INTEGER NOT NULL DEFAULT 0,
                    cancel_requested INTEGER NOT NULL DEFAULT 0,
                    created_at INTEGER NOT NULL,
                    updated_at INTEGER NOT NULL,
                    started_at INTEGER,
                    finished_at INTEGER
                );
                CREATE INDEX IF NOT EXISTS ix_jobs_state_created ON jobs(state, created_at);
                CREATE INDEX IF NOT EXISTS ix_jobs_model_state ON jobs(model_id, state);
                """;
            command.ExecuteNonQuery();
        }
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        connection.CreateFunction<string, bool>("remote_permitted", HasRemotePermit);
        return connection;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _remotePermits = new();

    internal static bool IsRemoteStudyGuide(JobRecord job) => job.Kind == AiJobKinds.StudyGuide &&
        JsonSerializer.Deserialize<StudyGuideJobInput>(job.InputJson, JsonOptions)?.RemoteControlled == true;

    internal bool HasRemotePermit(string id) => _remotePermits.TryGetValue(id, out var granted) &&
        TimeProvider.System.GetElapsedTime(granted) < TimeSpan.FromSeconds(25);

    internal bool SetRemotePermit(string id, bool allowed)
    {
        lock (_gate)
        {
            if (Get(id) is not { } job || !IsRemoteStudyGuide(job))
                return false;
            if (allowed && job.State is AiJobStates.Queued or AiJobStates.Running)
                _remotePermits[id] = TimeProvider.System.GetTimestamp();
            else
                _remotePermits.TryRemove(id, out _);
            return true;
        }
    }

    internal void HoldRemote(string id)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE jobs SET state = 'queued', stage = 'awaiting_host_lease', updated_at = $now
                WHERE id = $id AND state = 'running' AND pause_requested = 0 AND cancel_requested = 0;
                """;
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$now", Now());
            command.ExecuteNonQuery();
        }
    }

    private static JobRecord Map(SqliteDataReader reader)
    {
        string? Text(string name)
        {
            var ordinal = reader.GetOrdinal(name);
            return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
        }

        long? Int64(string name)
        {
            var ordinal = reader.GetOrdinal(name);
            return reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
        }

        return new JobRecord(
            reader.GetString(reader.GetOrdinal("id")),
            reader.GetString(reader.GetOrdinal("kind")),
            reader.GetString(reader.GetOrdinal("state")),
            reader.GetDouble(reader.GetOrdinal("progress")),
            reader.GetString(reader.GetOrdinal("stage")),
            Text("model_id"),
            Text("lecture_id"),
            reader.GetString(reader.GetOrdinal("input_json")),
            Text("result_json"),
            Text("output_ref"),
            Text("checkpoint_json"),
            reader.GetInt32(reader.GetOrdinal("attempts")),
            Text("error"),
            reader.GetInt32(reader.GetOrdinal("pause_requested")) != 0,
            reader.GetInt32(reader.GetOrdinal("cancel_requested")) != 0,
            reader.GetInt64(reader.GetOrdinal("created_at")),
            reader.GetInt64(reader.GetOrdinal("updated_at")),
            Int64("started_at"),
            Int64("finished_at"));
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
