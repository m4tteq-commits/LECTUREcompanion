using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LectureCompanion.Server.Migrations
{
    /// <inheritdoc />
    public partial class As10aBackendAiQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_course_grants",
                columns: table => new
                {
                    DeviceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CourseId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_course_grants", x => new { x.DeviceId, x.CourseId });
                    table.ForeignKey(
                        name: "FK_ai_course_grants_devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "devices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequesterId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LectureId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestJson = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempt = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<long>(type: "bigint", nullable: false),
                    AvailableAt = table.Column<long>(type: "bigint", nullable: false),
                    HostId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Generation = table.Column<Guid>(type: "uuid", nullable: true),
                    LeaseUntil = table.Column<long>(type: "bigint", nullable: true),
                    Progress = table.Column<int>(type: "integer", nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    ResultSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ResultSizeBytes = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_jobs", x => x.Id);
                    table.CheckConstraint("CK_ai_jobs_state", "\"State\" IN ('queued', 'leased', 'running', 'uploading', 'completed', 'failed', 'cancelled')");
                    table.ForeignKey(
                        name: "FK_ai_jobs_devices_RequesterId",
                        column: x => x.RequesterId,
                        principalTable: "devices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_jobs_HostId_LeaseUntil",
                table: "ai_jobs",
                columns: new[] { "HostId", "LeaseUntil" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_jobs_LeaseUntil",
                table: "ai_jobs",
                column: "LeaseUntil");

            migrationBuilder.CreateIndex(
                name: "IX_ai_jobs_RequesterId_RequestId",
                table: "ai_jobs",
                columns: new[] { "RequesterId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_jobs_State_AvailableAt_CreatedAt",
                table: "ai_jobs",
                columns: new[] { "State", "AvailableAt", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_course_grants");

            migrationBuilder.DropTable(
                name: "ai_jobs");
        }
    }
}
