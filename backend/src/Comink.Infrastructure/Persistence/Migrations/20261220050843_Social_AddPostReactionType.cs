using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Social_AddPostReactionType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reaction_type",
                table: "post_likes",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Like");

            migrationBuilder.CreateIndex(
                name: "ix_post_likes_post_id_created_at_user_id",
                table: "post_likes",
                columns: new[] { "post_id", "created_at", "user_id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_post_likes_post_id_reaction_type_created_at_user_id",
                table: "post_likes",
                columns: new[] { "post_id", "reaction_type", "created_at", "user_id" },
                descending: new[] { false, false, true, true });

            migrationBuilder.AddCheckConstraint(
                name: "ck_post_likes_reaction_type",
                table: "post_likes",
                sql: "reaction_type IN ('Like', 'Love', 'Haha', 'Wow', 'Sad', 'Angry')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_post_likes_post_id_created_at_user_id",
                table: "post_likes");

            migrationBuilder.DropIndex(
                name: "ix_post_likes_post_id_reaction_type_created_at_user_id",
                table: "post_likes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_post_likes_reaction_type",
                table: "post_likes");

            migrationBuilder.DropColumn(
                name: "reaction_type",
                table: "post_likes");
        }
    }
}
