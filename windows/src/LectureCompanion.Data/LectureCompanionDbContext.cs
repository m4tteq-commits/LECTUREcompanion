using LectureCompanion.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LectureCompanion.Data;

/// <summary>
/// Local SQLite database for the Windows application. It mirrors the Android
/// Room schema for synchronised entities (same table and column names) and
/// adds Windows-only tables for semesters, attachments, the outbox, conflicts,
/// blob uploads and a per-entity sync trace.
/// </summary>
public sealed class LectureCompanionDbContext(DbContextOptions<LectureCompanionDbContext> options)
    : DbContext(options)
{
    public DbSet<SemesterEntity> Semesters => Set<SemesterEntity>();
    public DbSet<CourseEntity> Courses => Set<CourseEntity>();
    public DbSet<LectureEntity> Lectures => Set<LectureEntity>();
    public DbSet<NoteEntity> Notes => Set<NoteEntity>();
    public DbSet<BookmarkEntity> Bookmarks => Set<BookmarkEntity>();
    public DbSet<RecordingSegmentEntity> RecordingSegments => Set<RecordingSegmentEntity>();
    public DbSet<AttachmentEntity> Attachments => Set<AttachmentEntity>();
    public DbSet<SyncMetaEntity> SyncMeta => Set<SyncMetaEntity>();
    public DbSet<SyncOutboxEntity> SyncOutbox => Set<SyncOutboxEntity>();
    public DbSet<SyncConflictEntity> SyncConflicts => Set<SyncConflictEntity>();
    public DbSet<BlobUploadEntity> BlobUploads => Set<BlobUploadEntity>();
    public DbSet<SyncEventEntity> SyncEvents => Set<SyncEventEntity>();
    public DbSet<AiTranscriptEntity> AiTranscripts => Set<AiTranscriptEntity>();
    public DbSet<AiTranscriptSegmentEntity> AiTranscriptSegments => Set<AiTranscriptSegmentEntity>();
    public DbSet<AiLessonGenerationEntity> AiLessonGenerations => Set<AiLessonGenerationEntity>();
    public DbSet<AiLessonSectionVersionEntity> AiLessonSectionVersions => Set<AiLessonSectionVersionEntity>();
    public DbSet<AiStudyGenerationEntity> AiStudyGenerations => Set<AiStudyGenerationEntity>();
    public DbSet<StudyFlashcardEntity> StudyFlashcards => Set<StudyFlashcardEntity>();
    public DbSet<StudyFlashcardReviewEntity> StudyFlashcardReviews => Set<StudyFlashcardReviewEntity>();
    public DbSet<StudyQuizEntity> StudyQuizzes => Set<StudyQuizEntity>();
    public DbSet<StudyQuizQuestionEntity> StudyQuizQuestions => Set<StudyQuizQuestionEntity>();
    public DbSet<StudyQuizAttemptEntity> StudyQuizAttempts => Set<StudyQuizAttemptEntity>();
    public DbSet<StudyQuizAnswerEntity> StudyQuizAnswers => Set<StudyQuizAnswerEntity>();
    public DbSet<PdfExportEntity> PdfExports => Set<PdfExportEntity>();
    public DbSet<StudyMaterialSyncEntity> StudyMaterialSync => Set<StudyMaterialSyncEntity>();
    public DbSet<RagDocumentEntity> RagDocuments => Set<RagDocumentEntity>();
    public DbSet<RagChunkEntity> RagChunks => Set<RagChunkEntity>();
    public DbSet<ChatConversationEntity> ChatConversations => Set<ChatConversationEntity>();
    public DbSet<ChatMessageEntity> ChatMessages => Set<ChatMessageEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StudyMaterialSyncEntity>(entity =>
        {
            entity.ToTable("study_material_sync");
            entity.HasKey(material => material.Id);
            entity.HasIndex(material => material.LectureId);
        });

        modelBuilder.Entity<SemesterEntity>(entity =>
        {
            entity.ToTable("semesters");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Name).HasColumnName("name").IsRequired();
            entity.Property(e => e.StartsOn).HasColumnName("starts_on");
            entity.Property(e => e.EndsOn).HasColumnName("ends_on");
            entity.Property(e => e.ArchivedAt).HasColumnName("archived_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(e => e.Name);
        });

        modelBuilder.Entity<CourseEntity>(entity =>
        {
            entity.ToTable("courses");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Title).HasColumnName("title").IsRequired();
            entity.Property(e => e.Code).HasColumnName("code");
            entity.Property(e => e.Professor).HasColumnName("professor");
            entity.Property(e => e.Semester).HasColumnName("semester");
            entity.Property(e => e.Tags).HasColumnName("tags");
            entity.Property(e => e.ColorArgb).HasColumnName("color_argb");
            entity.Property(e => e.ArchivedAt).HasColumnName("archived_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.SyncedRev).HasColumnName("synced_rev");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
            entity.HasIndex(e => e.ArchivedAt);
            entity.HasIndex(e => e.Semester);
        });

        modelBuilder.Entity<LectureEntity>(entity =>
        {
            entity.ToTable("lectures");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.CourseId).HasColumnName("course_id");
            entity.Property(e => e.Title).HasColumnName("title").IsRequired();
            entity.Property(e => e.RecordedAt).HasColumnName("recorded_at");
            entity.Property(e => e.DurationMs).HasColumnName("duration_ms");
            entity.Property(e => e.State).HasColumnName("state").HasConversion<string>();
            entity.Property(e => e.Interrupted).HasColumnName("interrupted");
            entity.Property(e => e.ArchivedAt).HasColumnName("archived_at");
            entity.Property(e => e.Tags).HasColumnName("tags");
            entity.Property(e => e.AudioSha256).HasColumnName("audio_sha256");
            entity.Property(e => e.AudioSizeBytes).HasColumnName("audio_size_bytes");
            entity.Property(e => e.AudioMimeType).HasColumnName("audio_mime_type");
            entity.Property(e => e.AudioFilename).HasColumnName("audio_filename");
            entity.Property(e => e.PlaybackPath).HasColumnName("playback_path");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.SyncedRev).HasColumnName("synced_rev");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasOne<CourseEntity>()
                .WithMany()
                .HasForeignKey(e => e.CourseId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(e => e.CourseId);
            entity.HasIndex(e => e.RecordedAt);
            entity.HasIndex(e => e.ArchivedAt);
            entity.HasIndex(e => e.AudioSha256);
        });

        modelBuilder.Entity<NoteEntity>(entity =>
        {
            entity.ToTable("notes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id");
            entity.Property(e => e.Body).HasColumnName("body").IsRequired();
            entity.Property(e => e.TimestampMs).HasColumnName("timestamp_ms");
            entity.Property(e => e.Kind).HasColumnName("kind").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.SyncedRev).HasColumnName("synced_rev");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => e.TimestampMs);
        });

        modelBuilder.Entity<BookmarkEntity>(entity =>
        {
            entity.ToTable("bookmarks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id");
            entity.Property(e => e.Label).HasColumnName("label").IsRequired();
            entity.Property(e => e.Type).HasColumnName("type").IsRequired();
            entity.Property(e => e.TimestampMs).HasColumnName("timestamp_ms");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.SyncedRev).HasColumnName("synced_rev");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => new { e.LectureId, e.TimestampMs });
        });

        modelBuilder.Entity<RecordingSegmentEntity>(entity =>
        {
            entity.ToTable("recording_segments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id");
            entity.Property(e => e.Index).HasColumnName("segment_index");
            entity.Property(e => e.StartMs).HasColumnName("start_ms");
            entity.Property(e => e.EndMs).HasColumnName("end_ms");
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.Sha256).HasColumnName("sha256");
            entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired();
            entity.Property(e => e.State).HasColumnName("state").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.SyncedRev).HasColumnName("synced_rev");
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.LectureId, e.Index }).IsUnique();
        });

        modelBuilder.Entity<AttachmentEntity>(entity =>
        {
            entity.ToTable("attachments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id");
            entity.Property(e => e.Kind).HasColumnName("kind").IsRequired();
            entity.Property(e => e.OriginalFilename).HasColumnName("original_filename").IsRequired();
            entity.Property(e => e.StoredPath).HasColumnName("stored_path").IsRequired();
            entity.Property(e => e.MimeType).HasColumnName("mime_type").IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.Sha256).HasColumnName("sha256").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => e.Sha256);
        });

        modelBuilder.Entity<SyncMetaEntity>(entity =>
        {
            entity.ToTable("sync_meta");
            entity.HasKey(e => e.Key);
            entity.Property(e => e.Key).HasColumnName("key");
            entity.Property(e => e.Value).HasColumnName("value");
        });

        modelBuilder.Entity<SyncOutboxEntity>(entity =>
        {
            entity.ToTable("sync_outbox");
            entity.HasKey(e => e.OpId);
            entity.Property(e => e.OpId).HasColumnName("op_id");
            entity.Property(e => e.EntityType).HasColumnName("entity_type").IsRequired();
            entity.Property(e => e.EntityId).HasColumnName("entity_id").IsRequired();
            entity.Property(e => e.Op).HasColumnName("op").IsRequired();
            entity.Property(e => e.BaseRev).HasColumnName("base_rev");
            entity.Property(e => e.LocalRev).HasColumnName("local_rev");
            entity.Property(e => e.State).HasColumnName("state").IsRequired();
            entity.Property(e => e.Attempts).HasColumnName("attempts");
            entity.Property(e => e.NextAttemptAt).HasColumnName("next_attempt_at");
            entity.Property(e => e.LastError).HasColumnName("last_error");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasIndex(e => new { e.EntityType, e.EntityId }).IsUnique();
            entity.HasIndex(e => new { e.State, e.NextAttemptAt });
        });

        modelBuilder.Entity<SyncConflictEntity>(entity =>
        {
            entity.ToTable("sync_conflicts");
            entity.HasKey(e => new { e.EntityType, e.EntityId });
            entity.Property(e => e.EntityType).HasColumnName("entity_type");
            entity.Property(e => e.EntityId).HasColumnName("entity_id");
            entity.Property(e => e.LocalPayload).HasColumnName("local_payload").IsRequired();
            entity.Property(e => e.ServerPayload).HasColumnName("server_payload");
            entity.Property(e => e.ServerRev).HasColumnName("server_rev");
            entity.Property(e => e.ServerDeleted).HasColumnName("server_deleted");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<BlobUploadEntity>(entity =>
        {
            entity.ToTable("blob_uploads");
            entity.HasKey(e => e.Sha256);
            entity.Property(e => e.Sha256).HasColumnName("sha256");
            entity.Property(e => e.EntityType).HasColumnName("entity_type").IsRequired();
            entity.Property(e => e.EntityId).HasColumnName("entity_id").IsRequired();
            entity.Property(e => e.FilePath).HasColumnName("file_path").IsRequired();
            entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired();
            entity.Property(e => e.MimeType).HasColumnName("mime_type").IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.State).HasColumnName("state").IsRequired();
            entity.Property(e => e.UploadId).HasColumnName("upload_id");
            entity.Property(e => e.Offset).HasColumnName("offset");
            entity.Property(e => e.Attempts).HasColumnName("attempts");
            entity.Property(e => e.NextAttemptAt).HasColumnName("next_attempt_at");
            entity.Property(e => e.LastError).HasColumnName("last_error");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasIndex(e => new { e.State, e.NextAttemptAt });
            entity.HasIndex(e => new { e.EntityType, e.EntityId });
        });

        modelBuilder.Entity<SyncEventEntity>(entity =>
        {
            entity.ToTable("sync_events");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.EntityType).HasColumnName("entity_type").IsRequired();
            entity.Property(e => e.EntityId).HasColumnName("entity_id").IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").IsRequired();
            entity.Property(e => e.Rev).HasColumnName("rev");
            entity.Property(e => e.Detail).HasColumnName("detail");
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at");

            entity.HasIndex(e => new { e.EntityType, e.EntityId, e.OccurredAt });
        });

        modelBuilder.Entity<AiTranscriptEntity>(entity =>
        {
            entity.ToTable("ai_transcripts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.JobId).HasColumnName("job_id").IsRequired();
            entity.Property(e => e.AudioSha256).HasColumnName("audio_sha256");
            entity.Property(e => e.AudioPath).HasColumnName("audio_path");
            entity.Property(e => e.Language).HasColumnName("language").IsRequired();
            entity.Property(e => e.LanguageMode).HasColumnName("language_mode").IsRequired();
            entity.Property(e => e.ModelId).HasColumnName("model_id").IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").IsRequired();
            entity.Property(e => e.Runtime).HasColumnName("runtime");
            entity.Property(e => e.ProcessingMs).HasColumnName("processing_ms");
            entity.Property(e => e.RealTimeFactor).HasColumnName("real_time_factor");
            entity.Property(e => e.SegmentCount).HasColumnName("segment_count");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => e.JobId).IsUnique();
            entity.HasIndex(e => new { e.LectureId, e.Status });
        });

        modelBuilder.Entity<AiTranscriptSegmentEntity>(entity =>
        {
            entity.ToTable("ai_transcript_segments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.TranscriptId).HasColumnName("transcript_id").IsRequired();
            entity.Property(e => e.SegmentIndex).HasColumnName("segment_index");
            entity.Property(e => e.StartMs).HasColumnName("start_ms");
            entity.Property(e => e.EndMs).HasColumnName("end_ms");
            entity.Property(e => e.TextRaw).HasColumnName("text_raw").IsRequired();
            entity.Property(e => e.TextEdited).HasColumnName("text_edited");
            entity.Property(e => e.Confidence).HasColumnName("confidence");
            entity.Property(e => e.Uncertain).HasColumnName("uncertain");
            entity.Property(e => e.Language).HasColumnName("language");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<AiTranscriptEntity>()
                .WithMany()
                .HasForeignKey(e => e.TranscriptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.TranscriptId, e.SegmentIndex }).IsUnique();
            entity.HasIndex(e => new { e.TranscriptId, e.StartMs });
        });

        modelBuilder.Entity<AiLessonGenerationEntity>(entity =>
        {
            entity.ToTable("ai_lesson_generations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.TranscriptId).HasColumnName("transcript_id").IsRequired();
            entity.Property(e => e.JobId).HasColumnName("job_id").IsRequired();
            entity.Property(e => e.ModelId).HasColumnName("model_id").IsRequired();
            entity.Property(e => e.Level).HasColumnName("level").IsRequired();
            entity.Property(e => e.Style).HasColumnName("style").IsRequired();
            entity.Property(e => e.PromptVersion).HasColumnName("prompt_version").IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").IsRequired();
            entity.Property(e => e.DocumentJson).HasColumnName("document_json");
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.LoadMs).HasColumnName("load_ms");
            entity.Property(e => e.ProcessingMs).HasColumnName("processing_ms");
            entity.Property(e => e.FirstTokenMs).HasColumnName("first_token_ms");
            entity.Property(e => e.TokensPerSecond).HasColumnName("tokens_per_second");
            entity.Property(e => e.Passes).HasColumnName("passes");
            entity.Property(e => e.InvalidSourceRefsRemoved).HasColumnName("invalid_source_refs_removed");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<AiTranscriptEntity>()
                .WithMany()
                .HasForeignKey(e => e.TranscriptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => e.JobId).IsUnique();
            entity.HasIndex(e => new { e.LectureId, e.Status });
        });

        modelBuilder.Entity<AiLessonSectionVersionEntity>(entity =>
        {
            entity.ToTable("ai_lesson_section_versions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.GenerationId).HasColumnName("generation_id").IsRequired();
            entity.Property(e => e.SectionKey).HasColumnName("section_key").IsRequired();
            entity.Property(e => e.ContentJson).HasColumnName("content_json");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasOne<AiLessonGenerationEntity>()
                .WithMany()
                .HasForeignKey(e => e.GenerationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.GenerationId, e.SectionKey, e.CreatedAt });
        });

        modelBuilder.Entity<AiStudyGenerationEntity>(entity =>
        {
            entity.ToTable("ai_study_generations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.LessonGenerationId).HasColumnName("lesson_generation_id").IsRequired();
            entity.Property(e => e.JobId).HasColumnName("job_id").IsRequired();
            entity.Property(e => e.Kind).HasColumnName("kind").IsRequired();
            entity.Property(e => e.ModelId).HasColumnName("model_id").IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").IsRequired();
            entity.Property(e => e.Error).HasColumnName("error");
            entity.Property(e => e.Focus).HasColumnName("focus");
            entity.Property(e => e.Difficulty).HasColumnName("difficulty");
            entity.Property(e => e.RequestedCount).HasColumnName("requested_count");
            entity.Property(e => e.ProducedCount).HasColumnName("produced_count");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<AiLessonGenerationEntity>()
                .WithMany()
                .HasForeignKey(e => e.LessonGenerationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => e.JobId).IsUnique();
            entity.HasIndex(e => new { e.LectureId, e.Kind, e.Status });
        });

        modelBuilder.Entity<StudyFlashcardEntity>(entity =>
        {
            entity.ToTable("study_flashcards");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.LessonGenerationId).HasColumnName("lesson_generation_id");
            entity.Property(e => e.StudyGenerationId).HasColumnName("study_generation_id");
            entity.Property(e => e.Question).HasColumnName("question").IsRequired();
            entity.Property(e => e.Answer).HasColumnName("answer").IsRequired();
            entity.Property(e => e.Category).HasColumnName("category").IsRequired();
            entity.Property(e => e.Difficulty).HasColumnName("difficulty");
            entity.Property(e => e.SourceSegmentIdsJson).HasColumnName("source_segment_ids_json").IsRequired();
            entity.Property(e => e.Origin).HasColumnName("origin").IsRequired();
            entity.Property(e => e.IsDifficult).HasColumnName("is_difficult");
            entity.Property(e => e.IsArchived).HasColumnName("is_archived");
            entity.Property(e => e.RepetitionCount).HasColumnName("repetition_count");
            entity.Property(e => e.LapseCount).HasColumnName("lapse_count");
            entity.Property(e => e.ReviewCount).HasColumnName("review_count");
            entity.Property(e => e.CorrectCount).HasColumnName("correct_count");
            entity.Property(e => e.IntervalDays).HasColumnName("interval_days");
            entity.Property(e => e.EaseFactor).HasColumnName("ease_factor");
            entity.Property(e => e.DueAt).HasColumnName("due_at");
            entity.Property(e => e.LastReviewedAt).HasColumnName("last_reviewed_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<AiStudyGenerationEntity>()
                .WithMany()
                .HasForeignKey(e => e.StudyGenerationId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => new { e.LectureId, e.DueAt });
            entity.HasIndex(e => new { e.LectureId, e.IsDifficult });
        });

        modelBuilder.Entity<StudyFlashcardReviewEntity>(entity =>
        {
            entity.ToTable("study_flashcard_reviews");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.FlashcardId).HasColumnName("flashcard_id").IsRequired();
            entity.Property(e => e.Rating).HasColumnName("rating").IsRequired();
            entity.Property(e => e.WasCorrect).HasColumnName("was_correct");
            entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
            entity.Property(e => e.PreviousIntervalDays).HasColumnName("previous_interval_days");
            entity.Property(e => e.NewIntervalDays).HasColumnName("new_interval_days");
            entity.Property(e => e.EaseFactor).HasColumnName("ease_factor");
            entity.Property(e => e.DueAt).HasColumnName("due_at");

            entity.HasOne<StudyFlashcardEntity>()
                .WithMany()
                .HasForeignKey(e => e.FlashcardId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.FlashcardId, e.ReviewedAt });
        });

        modelBuilder.Entity<StudyQuizEntity>(entity =>
        {
            entity.ToTable("study_quizzes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.LessonGenerationId).HasColumnName("lesson_generation_id");
            entity.Property(e => e.StudyGenerationId).HasColumnName("study_generation_id");
            entity.Property(e => e.Title).HasColumnName("title").IsRequired();
            entity.Property(e => e.Category).HasColumnName("category").IsRequired();
            entity.Property(e => e.Source).HasColumnName("source").IsRequired();
            entity.Property(e => e.QuestionCount).HasColumnName("question_count");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<AiStudyGenerationEntity>()
                .WithMany()
                .HasForeignKey(e => e.StudyGenerationId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(e => e.LectureId);
        });

        modelBuilder.Entity<StudyQuizQuestionEntity>(entity =>
        {
            entity.ToTable("study_quiz_questions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.QuizId).HasColumnName("quiz_id").IsRequired();
            entity.Property(e => e.SortOrder).HasColumnName("sort_order");
            entity.Property(e => e.Kind).HasColumnName("kind").IsRequired();
            entity.Property(e => e.Prompt).HasColumnName("prompt").IsRequired();
            entity.Property(e => e.OptionsJson).HasColumnName("options_json");
            entity.Property(e => e.CorrectAnswer).HasColumnName("correct_answer").IsRequired();
            entity.Property(e => e.AcceptedAnswersJson).HasColumnName("accepted_answers_json");
            entity.Property(e => e.Explanation).HasColumnName("explanation");
            entity.Property(e => e.SourceSegmentIdsJson).HasColumnName("source_segment_ids_json").IsRequired();
            entity.Property(e => e.Difficulty).HasColumnName("difficulty");
            entity.Property(e => e.Points).HasColumnName("points");
            entity.Property(e => e.Origin).HasColumnName("origin").IsRequired();

            entity.HasOne<StudyQuizEntity>()
                .WithMany()
                .HasForeignKey(e => e.QuizId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.QuizId, e.SortOrder });
        });

        modelBuilder.Entity<StudyQuizAttemptEntity>(entity =>
        {
            entity.ToTable("study_quiz_attempts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.QuizId).HasColumnName("quiz_id").IsRequired();
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.StartedAt).HasColumnName("started_at");
            entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
            entity.Property(e => e.Score).HasColumnName("score");
            entity.Property(e => e.MaxScore).HasColumnName("max_score");
            entity.Property(e => e.CorrectCount).HasColumnName("correct_count");
            entity.Property(e => e.QuestionCount).HasColumnName("question_count");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasOne<StudyQuizEntity>()
                .WithMany()
                .HasForeignKey(e => e.QuizId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.QuizId, e.StartedAt });
            entity.HasIndex(e => e.LectureId);
        });

        modelBuilder.Entity<StudyQuizAnswerEntity>(entity =>
        {
            entity.ToTable("study_quiz_answers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.AttemptId).HasColumnName("attempt_id").IsRequired();
            entity.Property(e => e.QuestionId).HasColumnName("question_id").IsRequired();
            entity.Property(e => e.AnswerText).HasColumnName("answer_text").IsRequired();
            entity.Property(e => e.IsCorrect).HasColumnName("is_correct");
            entity.Property(e => e.AwardedPoints).HasColumnName("awarded_points");
            entity.Property(e => e.Feedback).HasColumnName("feedback");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasOne<StudyQuizAttemptEntity>()
                .WithMany()
                .HasForeignKey(e => e.AttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.AttemptId, e.QuestionId });
        });

        modelBuilder.Entity<PdfExportEntity>(entity =>
        {
            entity.ToTable("pdf_exports");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.LectureId).HasColumnName("lecture_id").IsRequired();
            entity.Property(e => e.LessonGenerationId).HasColumnName("lesson_generation_id");
            entity.Property(e => e.Template).HasColumnName("template").IsRequired();
            entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired();
            entity.Property(e => e.FilePath).HasColumnName("file_path").IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes");
            entity.Property(e => e.Sha256).HasColumnName("sha256").IsRequired();
            entity.Property(e => e.PageCount).HasColumnName("page_count");
            entity.Property(e => e.OptionsJson).HasColumnName("options_json");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasOne<LectureEntity>()
                .WithMany()
                .HasForeignKey(e => e.LectureId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => new { e.LectureId, e.CreatedAt });
        });

        modelBuilder.Entity<RagDocumentEntity>(entity =>
        {
            entity.ToTable("rag_documents");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.SourceType).HasColumnName("source_type").IsRequired();
            entity.Property(e => e.SourceId).HasColumnName("source_id").IsRequired();
            entity.Property(e => e.LectureId).HasColumnName("lecture_id");
            entity.Property(e => e.CourseId).HasColumnName("course_id");
            entity.Property(e => e.Title).HasColumnName("title").IsRequired();
            entity.Property(e => e.ContentHash).HasColumnName("content_hash");
            entity.Property(e => e.MetadataJson).HasColumnName("metadata_json");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasIndex(e => new { e.SourceType, e.SourceId }).IsUnique();
            entity.HasIndex(e => e.LectureId);
            entity.HasIndex(e => e.CourseId);
        });

        modelBuilder.Entity<RagChunkEntity>(entity =>
        {
            entity.ToTable("rag_chunks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.DocumentId).HasColumnName("document_id").IsRequired();
            entity.Property(e => e.ChunkIndex).HasColumnName("chunk_index");
            entity.Property(e => e.Section).HasColumnName("section");
            entity.Property(e => e.StartMs).HasColumnName("start_ms");
            entity.Property(e => e.EndMs).HasColumnName("end_ms");
            entity.Property(e => e.Page).HasColumnName("page");
            entity.Property(e => e.Text).HasColumnName("text").IsRequired();
            entity.Property(e => e.Origin).HasColumnName("origin").IsRequired();
            entity.Property(e => e.SourceSegmentIdsJson).HasColumnName("source_segment_ids_json");
            entity.Property(e => e.Embedding).HasColumnName("embedding");
            entity.Property(e => e.EmbeddingDim).HasColumnName("embedding_dim");
            entity.Property(e => e.SemanticEmbedding).HasColumnName("semantic_embedding");
            entity.Property(e => e.SemanticModelId).HasColumnName("semantic_model_id");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasOne<RagDocumentEntity>()
                .WithMany()
                .HasForeignKey(e => e.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.DocumentId, e.ChunkIndex }).IsUnique();
            entity.HasIndex(e => e.DocumentId);
        });

        modelBuilder.Entity<ChatConversationEntity>(entity =>
        {
            entity.ToTable("chat_conversations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.Title).HasColumnName("title").IsRequired();
            entity.Property(e => e.IsArchived).HasColumnName("is_archived");
            entity.Property(e => e.ScopeJson).HasColumnName("scope_json");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            entity.HasIndex(e => new { e.IsArchived, e.UpdatedAt });
        });

        modelBuilder.Entity<ChatMessageEntity>(entity =>
        {
            entity.ToTable("chat_messages");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.ConversationId).HasColumnName("conversation_id").IsRequired();
            entity.Property(e => e.Role).HasColumnName("role").IsRequired();
            entity.Property(e => e.Content).HasColumnName("content").IsRequired();
            entity.Property(e => e.CitationsJson).HasColumnName("citations_json");
            entity.Property(e => e.SegmentsJson).HasColumnName("segments_json");
            entity.Property(e => e.Mode).HasColumnName("mode").IsRequired();
            entity.Property(e => e.InsufficientEvidence).HasColumnName("insufficient_evidence");
            entity.Property(e => e.IsVoice).HasColumnName("is_voice");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at");

            entity.HasOne(e => e.Conversation)
                .WithMany()
                .HasForeignKey(e => e.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.ConversationId, e.CreatedAt });
        });
    }

    public static LectureCompanionDbContext Create(string databasePath)
    {
        var options = new DbContextOptionsBuilder<LectureCompanionDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
        return new LectureCompanionDbContext(options);
    }

    public static DbContextOptions<LectureCompanionDbContext> Options(string databasePath) =>
        new DbContextOptionsBuilder<LectureCompanionDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
}
