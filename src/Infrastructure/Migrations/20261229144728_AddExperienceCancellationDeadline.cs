using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddExperienceCancellationDeadline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CancellationDeadlineHours",
                table: "experience_proposals",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_experience_proposals_CancellationDeadlineHours",
                table: "experience_proposals",
                sql: "\"CancellationDeadlineHours\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_experience_proposals_CancellationDeadlineHours",
                table: "experience_proposals");

            migrationBuilder.DropColumn(
                name: "CancellationDeadlineHours",
                table: "experience_proposals");
        }
    }
}
