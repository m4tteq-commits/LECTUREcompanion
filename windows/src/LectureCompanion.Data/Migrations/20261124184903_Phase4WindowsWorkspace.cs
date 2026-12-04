using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase4WindowsWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "deleted_at",
                table: "recording_segments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "rev",
                table: "recording_segments",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "state",
                table: "recording_segments",
                type: "TEXT",
                nullable: false,
                defaultValue: "finalized");

            migrationBuilder.AddColumn<long>(
                name: "synced_rev",
                table: "recording_segments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "updated_at",
                table: "recording_segments",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "notes",
                type: "TEXT",
                nullable: false,
                defaultValue: "quick");

            migrationBuilder.AddColumn<long>(
                name: "synced_rev",
                table: "notes",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "archived_at",
                table: "lectures",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "audio_filename",
                table: "lectures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "audio_mime_type",
                table: "lectures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "audio_sha256",
                table: "lectures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "audio_size_bytes",
                table: "lectures",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "interrupted",
                table: "lectures",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "playback_path",
                table: "lectures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "synced_rev",
                table: "lectures",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tags",
                table: "lectures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "archived_at",
                table: "courses",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "professor",
                table: "courses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "semester",
                table: "courses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "synced_rev",
                table: "courses",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tags",
                table: "courses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "synced_rev",
                table: "bookmarks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "type",
                table: "bookmarks",
                type: "TEXT",
                nullable: false,
                defaultValue: "free_note");

            migrationBuilder.CreateTable(
                name: "attachments",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    kind = table.Column<string>(type: "TEXT", nullable: false),
                    original_filename = table.Column<string>(type: "TEXT", nullable: false),
                    stored_path = table.Column<string>(type: "TEXT", nullable: false),
                    mime_type = table.Column<string>(type: "TEXT", nullable: false),
                    size_bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    sha256 = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachments", x => x.id);
                    table.ForeignKey(
                        name: "FK_attachments_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "blob_uploads",
                columns: table => new
                {
                    sha256 = table.Column<string>(type: "TEXT", nullable: false),
                    entity_type = table.Column<string>(type: "TEXT", nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    file_path = table.Column<string>(type: "TEXT", nullable: false),
                    file_name = table.Column<string>(type: "TEXT", nullable: false),
                    mime_type = table.Column<string>(type: "TEXT", nullable: false),
                    size_bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    state = table.Column<string>(type: "TEXT", nullable: false),
                    upload_id = table.Column<string>(type: "TEXT", nullable: true),
                    offset = table.Column<long>(type: "INTEGER", nullable: false),
                    attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    next_attempt_at = table.Column<long>(type: "INTEGER", nullable: false),
                    last_error = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blob_uploads", x => x.sha256);
                });

            migrationBuilder.CreateTable(
                name: "semesters",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    starts_on = table.Column<long>(type: "INTEGER", nullable: true),
                    ends_on = table.Column<long>(type: "INTEGER", nullable: true),
                    archived_at = table.Column<long>(type: "INTEGER", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_semesters", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sync_conflicts",
                columns: table => new
                {
                    entity_type = table.Column<string>(type: "TEXT", nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    local_payload = table.Column<string>(type: "TEXT", nullable: false),
                    server_payload = table.Column<string>(type: "TEXT", nullable: true),
                    server_rev = table.Column<long>(type: "INTEGER", nullable: false),
                    server_deleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_conflicts", x => new { x.entity_type, x.entity_id });
                });

            migrationBuilder.CreateTable(
                name: "sync_events",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    entity_type = table.Column<string>(type: "TEXT", nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    rev = table.Column<long>(type: "INTEGER", nullable: false),
                    detail = table.Column<string>(type: "TEXT", nullable: true),
                    occurred_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sync_meta",
                columns: table => new
                {
                    key = table.Column<string>(type: "TEXT", nullable: false),
                    value = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_meta", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "sync_outbox",
                columns: table => new
                {
                    op_id = table.Column<string>(type: "TEXT", nullable: false),
                    entity_type = table.Column<string>(type: "TEXT", nullable: false),
                    entity_id = table.Column<string>(type: "TEXT", nullable: false),
                    op = table.Column<string>(type: "TEXT", nullable: false),
                    base_rev = table.Column<long>(type: "INTEGER", nullable: false),
                    local_rev = table.Column<long>(type: "INTEGER", nullable: false),
                    state = table.Column<string>(type: "TEXT", nullable: false),
                    attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    next_attempt_at = table.Column<long>(type: "INTEGER", nullable: false),
                    last_error = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_outbox", x => x.op_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notes_timestamp_ms",
                table: "notes",
                column: "timestamp_ms");

            migrationBuilder.CreateIndex(
                name: "IX_lectures_archived_at",
                table: "lectures",
                column: "archived_at");

            migrationBuilder.CreateIndex(
                name: "IX_lectures_audio_sha256",
                table: "lectures",
                column: "audio_sha256");

            migrationBuilder.CreateIndex(
                name: "IX_courses_archived_at",
                table: "courses",
                column: "archived_at");

            migrationBuilder.CreateIndex(
                name: "IX_courses_semester",
                table: "courses",
                column: "semester");

            migrationBuilder.CreateIndex(
                name: "IX_bookmarks_lecture_id_timestamp_ms",
                table: "bookmarks",
                columns: new[] { "lecture_id", "timestamp_ms" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_lecture_id",
                table: "attachments",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_attachments_sha256",
                table: "attachments",
                column: "sha256");

            migrationBuilder.CreateIndex(
                name: "IX_blob_uploads_entity_type_entity_id",
                table: "blob_uploads",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "IX_blob_uploads_state_next_attempt_at",
                table: "blob_uploads",
                columns: new[] { "state", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "IX_semesters_name",
                table: "semesters",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "IX_sync_events_entity_type_entity_id_occurred_at",
                table: "sync_events",
                columns: new[] { "entity_type", "entity_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_sync_outbox_entity_type_entity_id",
                table: "sync_outbox",
                columns: new[] { "entity_type", "entity_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sync_outbox_state_next_attempt_at",
                table: "sync_outbox",
                columns: new[] { "state", "next_attempt_at" });

            // Local full-text search (FTS5). Kept outside the EF model so the
            // relational model stays portable; triggers keep it in sync.
            migrationBuilder.Sql(
                """
                CREATE VIRTUAL TABLE search_fts USING fts5(
                    entity_type UNINDEXED,
                    entity_id UNINDEXED,
                    title,
                    body,
                    tokenize = 'unicode61 remove_diacritics 2'
                );
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER courses_fts_ai AFTER INSERT ON courses BEGIN
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('course', NEW.id, NEW.title,
                        COALESCE(NEW.code, '') || ' ' || COALESCE(NEW.professor, '') || ' ' ||
                        COALESCE(NEW.semester, '') || ' ' || COALESCE(NEW.tags, ''));
                END;
                CREATE TRIGGER courses_fts_au AFTER UPDATE ON courses BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'course' AND entity_id = NEW.id;
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('course', NEW.id, NEW.title,
                        COALESCE(NEW.code, '') || ' ' || COALESCE(NEW.professor, '') || ' ' ||
                        COALESCE(NEW.semester, '') || ' ' || COALESCE(NEW.tags, ''));
                END;
                CREATE TRIGGER courses_fts_ad AFTER DELETE ON courses BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'course' AND entity_id = OLD.id;
                END;
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER lectures_fts_ai AFTER INSERT ON lectures BEGIN
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('lecture', NEW.id, NEW.title, COALESCE(NEW.tags, ''));
                END;
                CREATE TRIGGER lectures_fts_au AFTER UPDATE ON lectures BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'lecture' AND entity_id = NEW.id;
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('lecture', NEW.id, NEW.title, COALESCE(NEW.tags, ''));
                END;
                CREATE TRIGGER lectures_fts_ad AFTER DELETE ON lectures BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'lecture' AND entity_id = OLD.id;
                END;
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER notes_fts_ai AFTER INSERT ON notes BEGIN
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('note', NEW.id, NEW.body, COALESCE(NEW.kind, ''));
                END;
                CREATE TRIGGER notes_fts_au AFTER UPDATE ON notes BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'note' AND entity_id = NEW.id;
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('note', NEW.id, NEW.body, COALESCE(NEW.kind, ''));
                END;
                CREATE TRIGGER notes_fts_ad AFTER DELETE ON notes BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'note' AND entity_id = OLD.id;
                END;
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER attachments_fts_ai AFTER INSERT ON attachments BEGIN
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('attachment', NEW.id, NEW.original_filename, COALESCE(NEW.kind, ''));
                END;
                CREATE TRIGGER attachments_fts_au AFTER UPDATE ON attachments BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'attachment' AND entity_id = NEW.id;
                    INSERT INTO search_fts(entity_type, entity_id, title, body)
                    VALUES ('attachment', NEW.id, NEW.original_filename, COALESCE(NEW.kind, ''));
                END;
                CREATE TRIGGER attachments_fts_ad AFTER DELETE ON attachments BEGIN
                    DELETE FROM search_fts WHERE entity_type = 'attachment' AND entity_id = OLD.id;
                END;
                """);

            migrationBuilder.Sql(
                """
                INSERT INTO search_fts(entity_type, entity_id, title, body)
                SELECT 'course', id, title,
                    COALESCE(code, '') || ' ' || COALESCE(professor, '') || ' ' ||
                    COALESCE(semester, '') || ' ' || COALESCE(tags, '')
                FROM courses;
                INSERT INTO search_fts(entity_type, entity_id, title, body)
                SELECT 'lecture', id, title, COALESCE(tags, '') FROM lectures;
                INSERT INTO search_fts(entity_type, entity_id, title, body)
                SELECT 'note', id, body, COALESCE(kind, '') FROM notes;
                INSERT INTO search_fts(entity_type, entity_id, title, body)
                SELECT 'attachment', id, original_filename, COALESCE(kind, '') FROM attachments;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS courses_fts_ai;
                DROP TRIGGER IF EXISTS courses_fts_au;
                DROP TRIGGER IF EXISTS courses_fts_ad;
                DROP TRIGGER IF EXISTS lectures_fts_ai;
                DROP TRIGGER IF EXISTS lectures_fts_au;
                DROP TRIGGER IF EXISTS lectures_fts_ad;
                DROP TRIGGER IF EXISTS notes_fts_ai;
                DROP TRIGGER IF EXISTS notes_fts_au;
                DROP TRIGGER IF EXISTS notes_fts_ad;
                DROP TRIGGER IF EXISTS attachments_fts_ai;
                DROP TRIGGER IF EXISTS attachments_fts_au;
                DROP TRIGGER IF EXISTS attachments_fts_ad;
                DROP TABLE IF EXISTS search_fts;
                """);

            migrationBuilder.DropTable(
                name: "attachments");

            migrationBuilder.DropTable(
                name: "blob_uploads");

            migrationBuilder.DropTable(
                name: "semesters");

            migrationBuilder.DropTable(
                name: "sync_conflicts");

            migrationBuilder.DropTable(
                name: "sync_events");

            migrationBuilder.DropTable(
                name: "sync_meta");

            migrationBuilder.DropTable(
                name: "sync_outbox");

            migrationBuilder.DropIndex(
                name: "IX_notes_timestamp_ms",
                table: "notes");

            migrationBuilder.DropIndex(
                name: "IX_lectures_archived_at",
                table: "lectures");

            migrationBuilder.DropIndex(
                name: "IX_lectures_audio_sha256",
                table: "lectures");

            migrationBuilder.DropIndex(
                name: "IX_courses_archived_at",
                table: "courses");

            migrationBuilder.DropIndex(
                name: "IX_courses_semester",
                table: "courses");

            migrationBuilder.DropIndex(
                name: "IX_bookmarks_lecture_id_timestamp_ms",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "recording_segments");

            migrationBuilder.DropColumn(
                name: "rev",
                table: "recording_segments");

            migrationBuilder.DropColumn(
                name: "state",
                table: "recording_segments");

            migrationBuilder.DropColumn(
                name: "synced_rev",
                table: "recording_segments");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "recording_segments");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "notes");

            migrationBuilder.DropColumn(
                name: "synced_rev",
                table: "notes");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "audio_filename",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "audio_mime_type",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "audio_sha256",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "audio_size_bytes",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "interrupted",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "playback_path",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "synced_rev",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "tags",
                table: "lectures");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "professor",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "semester",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "synced_rev",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "tags",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "synced_rev",
                table: "bookmarks");

            migrationBuilder.DropColumn(
                name: "type",
                table: "bookmarks");
        }
    }
}
