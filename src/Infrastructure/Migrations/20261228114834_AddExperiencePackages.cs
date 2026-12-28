using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddExperiencePackages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "experience_packages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItineraryId = table.Column<Guid>(type: "uuid", nullable: false),
                    SegmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperatorId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsWithdrawn = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    WithdrawnAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RequiresUpdate = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    RequiresUpdateReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequiresUpdateSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_experience_packages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_experience_packages_itineraries_ItineraryId",
                        column: x => x.ItineraryId,
                        principalTable: "itineraries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_experience_packages_itinerary_segments_SegmentId",
                        column: x => x.SegmentId,
                        principalTable: "itinerary_segments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "experience_package_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PackageId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    AuthorOperatorId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReviewedByEditorId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OutcomeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_experience_package_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_experience_package_versions_experience_packages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "experience_packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "experience_package_version_items",
                columns: table => new
                {
                    PackageVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_experience_package_version_items", x => new { x.PackageVersionId, x.ProposalId });
                    table.ForeignKey(
                        name: "FK_experience_package_version_items_experience_package_version~",
                        column: x => x.PackageVersionId,
                        principalTable: "experience_package_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_experience_package_version_items_experience_proposals_Propo~",
                        column: x => x.ProposalId,
                        principalTable: "experience_proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_experience_package_version_items_ProposalId",
                table: "experience_package_version_items",
                column: "ProposalId");

            migrationBuilder.CreateIndex(
                name: "IX_experience_package_versions_PackageId_Approved",
                table: "experience_package_versions",
                column: "PackageId",
                unique: true,
                filter: "\"Status\" = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "IX_experience_package_versions_PackageId_Pending",
                table: "experience_package_versions",
                column: "PackageId",
                unique: true,
                filter: "\"Status\" = 'PendingApproval'");

            migrationBuilder.CreateIndex(
                name: "IX_experience_package_versions_PackageId_VersionNumber",
                table: "experience_package_versions",
                columns: new[] { "PackageId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_experience_packages_ItineraryId_SegmentId",
                table: "experience_packages",
                columns: new[] { "ItineraryId", "SegmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_experience_packages_OperatorId",
                table: "experience_packages",
                column: "OperatorId");

            migrationBuilder.CreateIndex(
                name: "IX_experience_packages_SegmentId",
                table: "experience_packages",
                column: "SegmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "experience_package_version_items");

            migrationBuilder.DropTable(
                name: "experience_package_versions");

            migrationBuilder.DropTable(
                name: "experience_packages");
        }
    }
}
