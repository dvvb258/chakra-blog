using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Chakra.Modules.Logging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitLogging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "logging");

            migrationBuilder.CreateTable(
                name: "audit_logs",
                schema: "logging",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    trace_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_id = table.Column<long>(type: "bigint", nullable: true),
                    username = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    action = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    resource = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    request_payload = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    is_success = table.Column<bool>(type: "boolean", nullable: false),
                    error_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    error_message = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    details = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    duration_ms = table.Column<long>(type: "bigint", nullable: false),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_logs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_is_success",
                schema: "logging",
                table: "audit_logs",
                column: "is_success");

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_occurred_at",
                schema: "logging",
                table: "audit_logs",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_trace_id",
                schema: "logging",
                table: "audit_logs",
                column: "trace_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_logs_user_id",
                schema: "logging",
                table: "audit_logs",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_logs",
                schema: "logging");
        }
    }
}
