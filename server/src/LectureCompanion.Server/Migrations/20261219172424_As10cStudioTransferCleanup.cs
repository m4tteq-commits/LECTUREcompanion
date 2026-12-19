using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Server.Migrations
{
    /// <inheritdoc />
    public partial class As10cStudioTransferCleanup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ai_studio_document_transfers_AuthorId_ExpiresAt",
                table: "ai_studio_document_transfers",
                columns: new[] { "AuthorId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_studio_document_transfers_ExpiresAt",
                table: "ai_studio_document_transfers",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ai_studio_document_transfers_AuthorId_ExpiresAt",
                table: "ai_studio_document_transfers");

            migrationBuilder.DropIndex(
                name: "IX_ai_studio_document_transfers_ExpiresAt",
                table: "ai_studio_document_transfers");
        }
    }
}
