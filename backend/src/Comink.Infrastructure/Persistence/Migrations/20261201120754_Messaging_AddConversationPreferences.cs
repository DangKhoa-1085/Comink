using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Messaging_AddConversationPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "hidden_chat_pin_hash",
                table: "user_settings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category",
                table: "conversation_members",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cleared_at",
                table: "conversation_members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_hidden",
                table: "conversation_members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_marked_unread",
                table: "conversation_members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pinned_at",
                table: "conversation_members",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "hidden_chat_pin_hash",
                table: "user_settings");

            migrationBuilder.DropColumn(
                name: "category",
                table: "conversation_members");

            migrationBuilder.DropColumn(
                name: "cleared_at",
                table: "conversation_members");

            migrationBuilder.DropColumn(
                name: "is_hidden",
                table: "conversation_members");

            migrationBuilder.DropColumn(
                name: "is_marked_unread",
                table: "conversation_members");

            migrationBuilder.DropColumn(
                name: "pinned_at",
                table: "conversation_members");
        }
    }
}
