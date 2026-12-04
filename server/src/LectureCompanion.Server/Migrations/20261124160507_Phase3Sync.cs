using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LectureCompanion.Server.Migrations
{
    /// <inheritdoc />
    public partial class Phase3Sync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "change_seq",
                table: "sync_entities",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AlterColumn<string>(
                name: "id",
                table: "pairing_codes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "app_version",
                table: "pairing_codes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approved_at",
                table: "pairing_codes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "denied_at",
                table: "pairing_codes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "device_id",
                table: "pairing_codes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "device_name",
                table: "pairing_codes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "device_platform",
                table: "pairing_codes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "label",
                table: "pairing_codes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "redeemed_at",
                table: "pairing_codes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scopes",
                table: "pairing_codes",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "secret_hash",
                table: "pairing_codes",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "pairing_codes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "id",
                table: "devices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "app_version",
                table: "devices",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paired_at",
                table: "devices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scopes",
                table: "devices",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "token_prefix",
                table: "devices",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "created_by_device_id",
                table: "blobs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "filename",
                table: "blobs",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "blob_uploads",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    mime_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    filename = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    offset = table.Column<long>(type: "bigint", nullable: false),
                    temp_path = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blob_uploads", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    response_json = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_records", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "processed_operations",
                columns: table => new
                {
                    op_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    rev = table.Column<long>(type: "bigint", nullable: false),
                    change_seq = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_processed_operations", x => x.op_id);
                });

            migrationBuilder.CreateTable(
                name: "sync_changes",
                columns: table => new
                {
                    change_seq = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    entity_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    op = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    rev = table.Column<long>(type: "bigint", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: true),
                    deleted = table.Column<bool>(type: "boolean", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_changes", x => x.change_seq);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sync_entities_change_seq",
                table: "sync_entities",
                column: "change_seq");

            migrationBuilder.CreateIndex(
                name: "IX_pairing_codes_code_hash",
                table: "pairing_codes",
                column: "code_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pairing_codes_status",
                table: "pairing_codes",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_blob_uploads_device_id_sha256_status",
                table: "blob_uploads",
                columns: new[] { "device_id", "sha256", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_blob_uploads_expires_at",
                table: "blob_uploads",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_created_at",
                table: "idempotency_records",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_processed_operations_created_at",
                table: "processed_operations",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_sync_changes_changed_at",
                table: "sync_changes",
                column: "changed_at");

            migrationBuilder.CreateIndex(
                name: "IX_sync_changes_entity_type_entity_id",
                table: "sync_changes",
                columns: new[] { "entity_type", "entity_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "blob_uploads");

            migrationBuilder.DropTable(
                name: "idempotency_records");

            migrationBuilder.DropTable(
                name: "processed_operations");

            migrationBuilder.DropTable(
                name: "sync_changes");

            migrationBuilder.DropIndex(
                name: "IX_sync_entities_change_seq",
                table: "sync_entities");

            migrationBuilder.DropIndex(
                name: "IX_pairing_codes_code_hash",
                table: "pairing_codes");

            migrationBuilder.DropIndex(
                name: "IX_pairing_codes_status",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "change_seq",
                table: "sync_entities");

            migrationBuilder.DropColumn(
                name: "app_version",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "approved_at",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "denied_at",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "device_id",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "device_name",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "device_platform",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "label",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "redeemed_at",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "scopes",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "secret_hash",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "status",
                table: "pairing_codes");

            migrationBuilder.DropColumn(
                name: "app_version",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "paired_at",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "scopes",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "token_prefix",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "created_by_device_id",
                table: "blobs");

            migrationBuilder.DropColumn(
                name: "filename",
                table: "blobs");

            migrationBuilder.AlterColumn<string>(
                name: "id",
                table: "pairing_codes",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "id",
                table: "devices",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);
        }
    }
}
