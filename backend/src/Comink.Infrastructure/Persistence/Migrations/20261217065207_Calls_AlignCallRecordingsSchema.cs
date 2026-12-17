using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Calls_AlignCallRecordingsSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_call_recordings_asp_net_users_started_by",
                table: "call_recordings");

            migrationBuilder.DropColumn(
                name: "file_url",
                table: "call_recordings");

            migrationBuilder.DropColumn(
                name: "format",
                table: "call_recordings");

            migrationBuilder.RenameColumn(
                name: "started_by",
                table: "call_recordings",
                newName: "started_by_user_id");

            migrationBuilder.RenameIndex(
                name: "ix_call_recordings_started_by",
                table: "call_recordings",
                newName: "ix_call_recordings_started_by_user_id");

            migrationBuilder.AlterColumn<string>(
                name: "storage_path",
                table: "call_recordings",
                type: "character varying(512)",
                maxLength: 512,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.AlterColumn<string>(
                name: "egress_id",
                table: "call_recordings",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120);

            migrationBuilder.AddColumn<string>(
                name: "audio_url",
                table: "call_recordings",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "fk_call_recordings_asp_net_users_started_by_user_id",
                table: "call_recordings",
                column: "started_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_call_recordings_asp_net_users_started_by_user_id",
                table: "call_recordings");

            migrationBuilder.DropColumn(
                name: "audio_url",
                table: "call_recordings");

            migrationBuilder.RenameColumn(
                name: "started_by_user_id",
                table: "call_recordings",
                newName: "started_by");

            migrationBuilder.RenameIndex(
                name: "ix_call_recordings_started_by_user_id",
                table: "call_recordings",
                newName: "ix_call_recordings_started_by");

            migrationBuilder.AlterColumn<string>(
                name: "storage_path",
                table: "call_recordings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(512)",
                oldMaxLength: 512);

            migrationBuilder.AlterColumn<string>(
                name: "egress_id",
                table: "call_recordings",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(128)",
                oldMaxLength: 128);

            migrationBuilder.AddColumn<string>(
                name: "file_url",
                table: "call_recordings",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "format",
                table: "call_recordings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "mp4");

            migrationBuilder.AddForeignKey(
                name: "fk_call_recordings_asp_net_users_started_by",
                table: "call_recordings",
                column: "started_by",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
