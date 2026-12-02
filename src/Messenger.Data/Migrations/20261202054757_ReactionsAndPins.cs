using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Messenger.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReactionsAndPins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "pinned_at",
                table: "conversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pinned_by_id",
                table: "conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "pinned_message_id",
                table: "conversations",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "message_reactions",
                columns: table => new
                {
                    message_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    emoji = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_reactions", x => new { x.message_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_message_reactions_messages_message_id",
                        column: x => x.message_id,
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_message_reactions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_conversations_pinned_by_id",
                table: "conversations",
                column: "pinned_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_conversations_pinned_message_id",
                table: "conversations",
                column: "pinned_message_id");

            migrationBuilder.CreateIndex(
                name: "ix_message_reactions_user_id",
                table: "message_reactions",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_conversations_messages_pinned_message_id",
                table: "conversations",
                column: "pinned_message_id",
                principalTable: "messages",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_conversations_users_pinned_by_id",
                table: "conversations",
                column: "pinned_by_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_conversations_messages_pinned_message_id",
                table: "conversations");

            migrationBuilder.DropForeignKey(
                name: "fk_conversations_users_pinned_by_id",
                table: "conversations");

            migrationBuilder.DropTable(
                name: "message_reactions");

            migrationBuilder.DropIndex(
                name: "ix_conversations_pinned_by_id",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "ix_conversations_pinned_message_id",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "pinned_at",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "pinned_by_id",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "pinned_message_id",
                table: "conversations");
        }
    }
}
