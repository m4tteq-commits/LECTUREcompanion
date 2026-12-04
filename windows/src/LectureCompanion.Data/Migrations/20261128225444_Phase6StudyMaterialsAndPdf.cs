using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase6StudyMaterialsAndPdf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_study_generations",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    lesson_generation_id = table.Column<string>(type: "TEXT", nullable: false),
                    job_id = table.Column<string>(type: "TEXT", nullable: false),
                    kind = table.Column<string>(type: "TEXT", nullable: false),
                    model_id = table.Column<string>(type: "TEXT", nullable: false),
                    status = table.Column<string>(type: "TEXT", nullable: false),
                    error = table.Column<string>(type: "TEXT", nullable: true),
                    focus = table.Column<string>(type: "TEXT", nullable: true),
                    difficulty = table.Column<string>(type: "TEXT", nullable: true),
                    requested_count = table.Column<int>(type: "INTEGER", nullable: false),
                    produced_count = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_study_generations", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_study_generations_ai_lesson_generations_lesson_generation_id",
                        column: x => x.lesson_generation_id,
                        principalTable: "ai_lesson_generations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ai_study_generations_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pdf_exports",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    lesson_generation_id = table.Column<string>(type: "TEXT", nullable: true),
                    template = table.Column<string>(type: "TEXT", nullable: false),
                    file_name = table.Column<string>(type: "TEXT", nullable: false),
                    file_path = table.Column<string>(type: "TEXT", nullable: false),
                    size_bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    sha256 = table.Column<string>(type: "TEXT", nullable: false),
                    page_count = table.Column<int>(type: "INTEGER", nullable: false),
                    options_json = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pdf_exports", x => x.id);
                    table.ForeignKey(
                        name: "FK_pdf_exports_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "study_flashcards",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    lesson_generation_id = table.Column<string>(type: "TEXT", nullable: true),
                    study_generation_id = table.Column<string>(type: "TEXT", nullable: true),
                    question = table.Column<string>(type: "TEXT", nullable: false),
                    answer = table.Column<string>(type: "TEXT", nullable: false),
                    category = table.Column<string>(type: "TEXT", nullable: false),
                    difficulty = table.Column<int>(type: "INTEGER", nullable: false),
                    source_segment_ids_json = table.Column<string>(type: "TEXT", nullable: false),
                    origin = table.Column<string>(type: "TEXT", nullable: false),
                    is_difficult = table.Column<bool>(type: "INTEGER", nullable: false),
                    is_archived = table.Column<bool>(type: "INTEGER", nullable: false),
                    repetition_count = table.Column<int>(type: "INTEGER", nullable: false),
                    lapse_count = table.Column<int>(type: "INTEGER", nullable: false),
                    review_count = table.Column<int>(type: "INTEGER", nullable: false),
                    correct_count = table.Column<int>(type: "INTEGER", nullable: false),
                    interval_days = table.Column<double>(type: "REAL", nullable: false),
                    ease_factor = table.Column<double>(type: "REAL", nullable: false),
                    due_at = table.Column<long>(type: "INTEGER", nullable: false),
                    last_reviewed_at = table.Column<long>(type: "INTEGER", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_study_flashcards", x => x.id);
                    table.ForeignKey(
                        name: "FK_study_flashcards_ai_study_generations_study_generation_id",
                        column: x => x.study_generation_id,
                        principalTable: "ai_study_generations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_study_flashcards_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "study_quizzes",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    lesson_generation_id = table.Column<string>(type: "TEXT", nullable: true),
                    study_generation_id = table.Column<string>(type: "TEXT", nullable: true),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    category = table.Column<string>(type: "TEXT", nullable: false),
                    source = table.Column<string>(type: "TEXT", nullable: false),
                    question_count = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false),
                    updated_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_study_quizzes", x => x.id);
                    table.ForeignKey(
                        name: "FK_study_quizzes_ai_study_generations_study_generation_id",
                        column: x => x.study_generation_id,
                        principalTable: "ai_study_generations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_study_quizzes_lectures_lecture_id",
                        column: x => x.lecture_id,
                        principalTable: "lectures",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "study_flashcard_reviews",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    flashcard_id = table.Column<string>(type: "TEXT", nullable: false),
                    rating = table.Column<string>(type: "TEXT", nullable: false),
                    was_correct = table.Column<bool>(type: "INTEGER", nullable: false),
                    reviewed_at = table.Column<long>(type: "INTEGER", nullable: false),
                    previous_interval_days = table.Column<double>(type: "REAL", nullable: false),
                    new_interval_days = table.Column<double>(type: "REAL", nullable: false),
                    ease_factor = table.Column<double>(type: "REAL", nullable: false),
                    due_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_study_flashcard_reviews", x => x.id);
                    table.ForeignKey(
                        name: "FK_study_flashcard_reviews_study_flashcards_flashcard_id",
                        column: x => x.flashcard_id,
                        principalTable: "study_flashcards",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "study_quiz_attempts",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    quiz_id = table.Column<string>(type: "TEXT", nullable: false),
                    lecture_id = table.Column<string>(type: "TEXT", nullable: false),
                    started_at = table.Column<long>(type: "INTEGER", nullable: false),
                    completed_at = table.Column<long>(type: "INTEGER", nullable: true),
                    score = table.Column<double>(type: "REAL", nullable: false),
                    max_score = table.Column<double>(type: "REAL", nullable: false),
                    correct_count = table.Column<int>(type: "INTEGER", nullable: false),
                    question_count = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_study_quiz_attempts", x => x.id);
                    table.ForeignKey(
                        name: "FK_study_quiz_attempts_study_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalTable: "study_quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "study_quiz_questions",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    quiz_id = table.Column<string>(type: "TEXT", nullable: false),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    kind = table.Column<string>(type: "TEXT", nullable: false),
                    prompt = table.Column<string>(type: "TEXT", nullable: false),
                    options_json = table.Column<string>(type: "TEXT", nullable: true),
                    correct_answer = table.Column<string>(type: "TEXT", nullable: false),
                    accepted_answers_json = table.Column<string>(type: "TEXT", nullable: true),
                    explanation = table.Column<string>(type: "TEXT", nullable: true),
                    source_segment_ids_json = table.Column<string>(type: "TEXT", nullable: false),
                    difficulty = table.Column<int>(type: "INTEGER", nullable: false),
                    points = table.Column<double>(type: "REAL", nullable: false),
                    origin = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_study_quiz_questions", x => x.id);
                    table.ForeignKey(
                        name: "FK_study_quiz_questions_study_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalTable: "study_quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "study_quiz_answers",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", nullable: false),
                    attempt_id = table.Column<string>(type: "TEXT", nullable: false),
                    question_id = table.Column<string>(type: "TEXT", nullable: false),
                    answer_text = table.Column<string>(type: "TEXT", nullable: false),
                    is_correct = table.Column<bool>(type: "INTEGER", nullable: false),
                    awarded_points = table.Column<double>(type: "REAL", nullable: false),
                    feedback = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_study_quiz_answers", x => x.id);
                    table.ForeignKey(
                        name: "FK_study_quiz_answers_study_quiz_attempts_attempt_id",
                        column: x => x.attempt_id,
                        principalTable: "study_quiz_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_study_generations_job_id",
                table: "ai_study_generations",
                column: "job_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_study_generations_lecture_id",
                table: "ai_study_generations",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_ai_study_generations_lecture_id_kind_status",
                table: "ai_study_generations",
                columns: new[] { "lecture_id", "kind", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_study_generations_lesson_generation_id",
                table: "ai_study_generations",
                column: "lesson_generation_id");

            migrationBuilder.CreateIndex(
                name: "IX_pdf_exports_lecture_id",
                table: "pdf_exports",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_pdf_exports_lecture_id_created_at",
                table: "pdf_exports",
                columns: new[] { "lecture_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_study_flashcard_reviews_flashcard_id_reviewed_at",
                table: "study_flashcard_reviews",
                columns: new[] { "flashcard_id", "reviewed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_study_flashcards_lecture_id",
                table: "study_flashcards",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_study_flashcards_lecture_id_due_at",
                table: "study_flashcards",
                columns: new[] { "lecture_id", "due_at" });

            migrationBuilder.CreateIndex(
                name: "IX_study_flashcards_lecture_id_is_difficult",
                table: "study_flashcards",
                columns: new[] { "lecture_id", "is_difficult" });

            migrationBuilder.CreateIndex(
                name: "IX_study_flashcards_study_generation_id",
                table: "study_flashcards",
                column: "study_generation_id");

            migrationBuilder.CreateIndex(
                name: "IX_study_quiz_answers_attempt_id_question_id",
                table: "study_quiz_answers",
                columns: new[] { "attempt_id", "question_id" });

            migrationBuilder.CreateIndex(
                name: "IX_study_quiz_attempts_lecture_id",
                table: "study_quiz_attempts",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_study_quiz_attempts_quiz_id_started_at",
                table: "study_quiz_attempts",
                columns: new[] { "quiz_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "IX_study_quiz_questions_quiz_id_sort_order",
                table: "study_quiz_questions",
                columns: new[] { "quiz_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_study_quizzes_lecture_id",
                table: "study_quizzes",
                column: "lecture_id");

            migrationBuilder.CreateIndex(
                name: "IX_study_quizzes_study_generation_id",
                table: "study_quizzes",
                column: "study_generation_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pdf_exports");

            migrationBuilder.DropTable(
                name: "study_flashcard_reviews");

            migrationBuilder.DropTable(
                name: "study_quiz_answers");

            migrationBuilder.DropTable(
                name: "study_quiz_questions");

            migrationBuilder.DropTable(
                name: "study_flashcards");

            migrationBuilder.DropTable(
                name: "study_quiz_attempts");

            migrationBuilder.DropTable(
                name: "study_quizzes");

            migrationBuilder.DropTable(
                name: "ai_study_generations");
        }
    }
}
