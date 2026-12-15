using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Messaging_AddE2eeKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_messages_content_length",
                table: "messages");

            migrationBuilder.AddColumn<bool>(
                name: "is_encrypted",
                table: "messages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_encrypted",
                table: "media_assets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "conversation_e2ee_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_version = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wrapped_key = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    wrap_iv = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sender_public_key_jwk = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation_e2ee_keys", x => x.id);
                    table.CheckConstraint("ck_conversation_e2ee_keys_version", "key_version >= 1");
                    table.ForeignKey(
                        name: "fk_conversation_e2ee_keys_asp_net_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conversation_e2ee_keys_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_conversation_e2ee_keys_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_e2ee_keys",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    public_key_jwk = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    encrypted_private_key = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: false),
                    key_salt = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key_iv = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kdf_iterations = table.Column<int>(type: "integer", nullable: false),
                    key_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_e2ee_keys", x => x.user_id);
                    table.CheckConstraint("ck_user_e2ee_keys_kdf_iterations", "kdf_iterations >= 100000");
                    table.ForeignKey(
                        name: "fk_user_e2ee_keys_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_messages_content_length",
                table: "messages",
                sql: "content IS NULL OR char_length(content) <= 24000");

            migrationBuilder.CreateIndex(
                name: "ix_conversation_e2ee_keys_conversation_id_key_version_user_id",
                table: "conversation_e2ee_keys",
                columns: new[] { "conversation_id", "key_version", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_conversation_e2ee_keys_conversation_id_user_id",
                table: "conversation_e2ee_keys",
                columns: new[] { "conversation_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_conversation_e2ee_keys_created_by",
                table: "conversation_e2ee_keys",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_conversation_e2ee_keys_user_id",
                table: "conversation_e2ee_keys",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conversation_e2ee_keys");

            migrationBuilder.DropTable(
                name: "user_e2ee_keys");

            migrationBuilder.DropCheckConstraint(
                name: "ck_messages_content_length",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "is_encrypted",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "is_encrypted",
                table: "media_assets");

            migrationBuilder.AddCheckConstraint(
                name: "ck_messages_content_length",
                table: "messages",
                sql: "content IS NULL OR char_length(content) <= 4000");
        }
    }
}
