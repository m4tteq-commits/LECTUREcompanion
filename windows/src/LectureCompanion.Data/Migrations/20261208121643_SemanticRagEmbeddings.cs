using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Data.Migrations
{
    /// <inheritdoc />
    public partial class SemanticRagEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "semantic_embedding",
                table: "rag_chunks",
                type: "BLOB",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "semantic_model_id",
                table: "rag_chunks",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "semantic_embedding",
                table: "rag_chunks");

            migrationBuilder.DropColumn(
                name: "semantic_model_id",
                table: "rag_chunks");
        }
    }
}
