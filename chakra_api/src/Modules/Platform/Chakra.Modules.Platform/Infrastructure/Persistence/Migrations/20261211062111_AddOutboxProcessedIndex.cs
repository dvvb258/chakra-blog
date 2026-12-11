using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Chakra.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutboxProcessedIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_processed_at",
                schema: "platform",
                table: "outbox_messages",
                column: "processed_at",
                filter: "status = 'Processed'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_processed_at",
                schema: "platform",
                table: "outbox_messages");
        }
    }
}
