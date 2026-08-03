using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImportTrade.Wms.Api.Migrations
{
    /// <inheritdoc />
    public partial class InboxJournalAllDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_inbox_messages_source_external_id",
                table: "inbox_messages");

            migrationBuilder.CreateIndex(
                name: "IX_inbox_messages_source_external_id",
                table: "inbox_messages",
                columns: new[] { "source", "external_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_inbox_messages_source_external_id",
                table: "inbox_messages");

            migrationBuilder.CreateIndex(
                name: "IX_inbox_messages_source_external_id",
                table: "inbox_messages",
                columns: new[] { "source", "external_id" },
                unique: true);
        }
    }
}
