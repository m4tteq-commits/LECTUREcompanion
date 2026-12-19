using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Server.Migrations
{
    /// <inheritdoc />
    public partial class As10crResumableStudioSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ai_studio_document_versions_ai_jobs_JobId",
                table: "ai_studio_document_versions");

            migrationBuilder.CreateTable(
                name: "ai_studio_document_shares",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<string>(type: "text", nullable: false),
                    RecipientId = table.Column<string>(type: "text", nullable: false),
                    CourseId = table.Column<string>(type: "text", nullable: false),
                    LectureId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_studio_document_shares", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_studio_document_transfers",
                columns: table => new
                {
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorId = table.Column<string>(type: "text", nullable: false),
                    Length = table.Column<int>(type: "integer", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    Bytes = table.Column<byte[]>(type: "bytea", nullable: false),
                    Offset = table.Column<int>(type: "integer", nullable: false),
                    ExpiresAt = table.Column<long>(type: "bigint", nullable: false),
                    Completed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_studio_document_transfers", x => new { x.DocumentId, x.Id, x.AuthorId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_studio_document_shares");

            migrationBuilder.DropTable(
                name: "ai_studio_document_transfers");

            migrationBuilder.AddForeignKey(
                name: "FK_ai_studio_document_versions_ai_jobs_JobId",
                table: "ai_studio_document_versions",
                column: "JobId",
                principalTable: "ai_jobs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
