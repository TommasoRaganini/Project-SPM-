using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCommentModerationToExperienceRating : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CommentHiddenAtUtc",
                table: "experience_ratings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommentModerationReason",
                table: "experience_ratings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCommentHidden",
                table: "experience_ratings",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CommentHiddenAtUtc",
                table: "experience_ratings");

            migrationBuilder.DropColumn(
                name: "CommentModerationReason",
                table: "experience_ratings");

            migrationBuilder.DropColumn(
                name: "IsCommentHidden",
                table: "experience_ratings");
        }
    }
}
