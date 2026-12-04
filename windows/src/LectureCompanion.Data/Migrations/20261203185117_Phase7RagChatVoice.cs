using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase7RagChatVoice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "chat_conversations",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    is_archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    scope_json = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_conversations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rag_documents",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    source_type = table.Column<string>(type: "TEXT", nullable: false),
                    source_id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: true),
                    course_id = table.Column<string>(type: "TEXT", nullable: true),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    content_hash = table.Column<string>(type: "TEXT", nullable: true),
                    metadata_json = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rag_documents", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chat_messages",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    conversation_id = table.Column<string>(type: "TEXT", nullable: false),
                    role = table.Column<string>(type: "TEXT", nullable: false),
                    content = table.Column<string>(type: "TEXT", nullable: false),
                    citations_json = table.Column<string>(type: "TEXT", nullable: true),
                    segments_json = table.Column<string>(type: "TEXT", nullable: true),
                    mode = table.Column<string>(type: "TEXT", nullable: false),
                    insufficient_evidence = table.Column<bool>(type: "INTEGER", nullable: false),
                    is_voice = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_messages", x => x.id);
                    table.ForeignKey(
                        name: "FK_chat_messages_chat_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "chat_conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rag_chunks",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    document_id = table.Column<string>(type: "TEXT", nullable: false),
                    chunk_index = table.Column<int>(type: "INTEGER", nullable: false),
                    section = table.Column<string>(type: "TEXT", nullable: true),
                    start_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    end_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    page = table.Column<int>(type: "INTEGER", nullable: true),
                    text = table.Column<string>(type: "TEXT", nullable: false),
                    origin = table.Column<string>(type: "TEXT", nullable: false),
                    source_segment_ids_json = table.Column<string>(type: "TEXT", nullable: true),
                    embedding = table.Column<byte[]>(type: "BLOB", nullable: true),
                    embedding_dim = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rag_chunks", x => x.id);
                    table.ForeignKey(
                        name: "FK_rag_chunks_rag_documents_document_id",
                        column: x => x.document_id,
                        principalTable: "rag_documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_chat_conversations_is_archived_updated_at",
                table: "chat_conversations",
                columns: new[] { "is_archived", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_conversation_id_created_at",
                table: "chat_messages",
                columns: new[] { "conversation_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_rag_chunks_document_id",
                table: "rag_chunks",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "IX_rag_chunks_document_id_chunk_index",
                table: "rag_chunks",
                columns: new[] { "document_id", "chunk_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rag_documents_course_id",
                table: "rag_documents",
                column: "course_id");

            migrationBuilder.CreateIndex(
                name: "IX_rag_documents_lecture_id",
                table: "rag_documents",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_rag_documents_source_type_source_id",
                table: "rag_documents",
                columns: new[] { "source_type", "source_id" },
                unique: true);

            // Local hybrid retrieval: FTS5 is combined with the stored vector
            // in RagIndexService. The virtual table is kept outside the EF model
            // so the relational model stays portable; triggers keep it in sync.
            migrationBuilder.Sql(
                """
                CREATE VIRTUAL TABLE rag_chunks_fts USING fts5(
                    chunk_id UNINDEXED,
                    document_id UNINDEXED,
                    text,
                    tokenize = 'unicode61 remove_diacritics 2'
                );
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER rag_chunks_fts_ai AFTER INSERT ON rag_chunks BEGIN
                    INSERT INTO rag_chunks_fts(chunk_id, document_id, text)
                    VALUES (NEW.id, NEW.document_id, NEW.text);
                END;
                CREATE TRIGGER rag_chunks_fts_au AFTER UPDATE ON rag_chunks BEGIN
                    DELETE FROM rag_chunks_fts WHERE chunk_id = OLD.id;
                    INSERT INTO rag_chunks_fts(chunk_id, document_id, text)
                    VALUES (NEW.id, NEW.document_id, NEW.text);
                END;
                CREATE TRIGGER rag_chunks_fts_ad AFTER DELETE ON rag_chunks BEGIN
                    DELETE FROM rag_chunks_fts WHERE chunk_id = OLD.id;
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS rag_chunks_fts_ai;
                DROP TRIGGER IF EXISTS rag_chunks_fts_au;
                DROP TRIGGER IF EXISTS rag_chunks_fts_ad;
                DROP TABLE IF EXISTS rag_chunks_fts;
                """);

            migrationBuilder.DropTable(
                name: "chat_messages");

            migrationBuilder.DropTable(
                name: "rag_chunks");

            migrationBuilder.DropTable(
                name: "chat_conversations");

            migrationBuilder.DropTable(
                name: "rag_documents");
        }
    }
}
