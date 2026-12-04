using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase5LocalAi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_transcripts",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    job_id = table.Column<string>(type: "TEXT", nullable: false),
                    audio_sha256 = table.Column<string>(type: "TEXT", nullable: true),
                    audio_path = table.Column<string>(type: "TEXT", nullable: true),
                    language = table.Column<string>(type: "TEXT", nullable: false),
                    language_mode = table.Column<string>(type: "TEXT", nullable: false),
                    model_id = table.Column<string>(type: "TEXT", nullable: false),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    runtime = table.Column<string>(type: "TEXT", nullable: true),
                    processing_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    real_time_factor = table.Column<double>(type: "REAL", nullable: true),
                    segment_count = table.Column<int>(type: "INTEGER", nullable: false),
                    error = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_transcripts", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_transcripts_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_lesson_generations",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    transcript_id = table.Column<string>(type: "TEXT", nullable: false),
                    job_id = table.Column<string>(type: "TEXT", nullable: false),
                    model_id = table.Column<string>(type: "TEXT", nullable: false),
                    level = table.Column<string>(type: "TEXT", nullable: false),
                    style = table.Column<string>(type: "TEXT", nullable: false),
                    prompt_version = table.Column<string>(type: "TEXT", nullable: false),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    document_json = table.Column<string>(type: "TEXT", nullable: true),
                    error = table.Column<string>(type: "TEXT", nullable: true),
                    load_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    processing_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    first_token_ms = table.Column<long>(type: "INTEGER", nullable: true),
                    tokens_per_second = table.Column<double>(type: "REAL", nullable: true),
                    passes = table.Column<int>(type: "INTEGER", nullable: false),
                    invalid_source_refs_removed = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_lesson_generations", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_lesson_generations_ai_transcripts_transcript_id",
                        column: x => x.transcript_id,
                        principalTable: "ai_transcripts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ai_lesson_generations_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_transcript_segments",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    transcript_id = table.Column<string>(type: "TEXT", nullable: false),
                    segment_index = table.Column<int>(type: "INTEGER", nullable: false),
                    start_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    end_ms = table.Column<long>(type: "INTEGER", nullable: false),
                    text_raw = table.Column<string>(type: "TEXT", nullable: false),
                    text_edited = table.Column<string>(type: "TEXT", nullable: true),
                    confidence = table.Column<double>(type: "REAL", nullable: true),
                    uncertain = table.Column<bool>(type: "INTEGER", nullable: false),
                    language = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_transcript_segments", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_transcript_segments_ai_transcripts_transcript_id",
                        column: x => x.transcript_id,
                        principalTable: "ai_transcripts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_lesson_section_versions",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    generation_id = table.Column<string>(type: "TEXT", nullable: false),
                    section_key = table.Column<string>(type: "TEXT", nullable: false),
                    content_json = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_lesson_section_versions", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_lesson_section_versions_ai_lesson_generations_generation_id",
                        column: x => x.generation_id,
                        principalTable: "ai_lesson_generations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_lesson_generations_job_id",
                table: "ai_lesson_generations",
                column: "job_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_lesson_generations_lecture_id",
                table: "ai_lesson_generations",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_ai_lesson_generations_lecture_id_status",
                table: "ai_lesson_generations",
                columns: new[] { "lecture_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_lesson_generations_transcript_id",
                table: "ai_lesson_generations",
                column: "transcript_id");

            migrationBuilder.CreateIndex(
                name: "IX_ai_lesson_section_versions_generation_id_section_key_created_at",
                table: "ai_lesson_section_versions",
                columns: new[] { "generation_id", "section_key", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_transcript_segments_transcript_id_segment_index",
                table: "ai_transcript_segments",
                columns: new[] { "transcript_id", "segment_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_transcript_segments_transcript_id_start_ms",
                table: "ai_transcript_segments",
                columns: new[] { "transcript_id", "start_ms" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_transcripts_job_id",
                table: "ai_transcripts",
                column: "job_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_transcripts_lecture_id",
                table: "ai_transcripts",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_ai_transcripts_lecture_id_status",
                table: "ai_transcripts",
                columns: new[] { "lecture_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_lesson_section_versions");

            migrationBuilder.DropTable(
                name: "ai_transcript_segments");

            migrationBuilder.DropTable(
                name: "ai_lesson_generations");

            migrationBuilder.DropTable(
                name: "ai_transcripts");
        }
    }
}
