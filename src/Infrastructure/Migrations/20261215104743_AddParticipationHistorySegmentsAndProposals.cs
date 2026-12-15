using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddParticipationHistorySegmentsAndProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "itinerary_participation_history",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItineraryId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousStatus = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    NewStatus = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EditorId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_itinerary_participation_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_itinerary_participation_history_itineraries_ItineraryId",
                        column: x => x.ItineraryId,
                        principalTable: "itineraries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "itinerary_segments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItineraryId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromStopId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToStopId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_itinerary_segments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_itinerary_segments_itineraries_ItineraryId",
                        column: x => x.ItineraryId,
                        principalTable: "itineraries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_itinerary_segments_itinerary_stops_FromStopId",
                        column: x => x.FromStopId,
                        principalTable: "itinerary_stops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_itinerary_segments_itinerary_stops_ToStopId",
                        column: x => x.ToStopId,
                        principalTable: "itinerary_stops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "experience_proposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItineraryId = table.Column<Guid>(type: "uuid", nullable: false),
                    SegmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperatorId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    PricingType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: true),
                    SourceProposalId = table.Column<Guid>(type: "uuid", nullable: true),
                    CopiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_experience_proposals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_experience_proposals_experience_proposals_SourceProposalId",
                        column: x => x.SourceProposalId,
                        principalTable: "experience_proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_experience_proposals_itineraries_ItineraryId",
                        column: x => x.ItineraryId,
                        principalTable: "itineraries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_experience_proposals_itinerary_segments_SegmentId",
                        column: x => x.SegmentId,
                        principalTable: "itinerary_segments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_experience_proposals_ItineraryId_SegmentId",
                table: "experience_proposals",
                columns: new[] { "ItineraryId", "SegmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_experience_proposals_OperatorId",
                table: "experience_proposals",
                column: "OperatorId");

            migrationBuilder.CreateIndex(
                name: "IX_experience_proposals_SegmentId",
                table: "experience_proposals",
                column: "SegmentId");

            migrationBuilder.CreateIndex(
                name: "IX_experience_proposals_SourceProposalId",
                table: "experience_proposals",
                column: "SourceProposalId");

            migrationBuilder.CreateIndex(
                name: "IX_itinerary_participation_history_ItineraryId_ChangedAtUtc",
                table: "itinerary_participation_history",
                columns: new[] { "ItineraryId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_itinerary_segments_FromStopId",
                table: "itinerary_segments",
                column: "FromStopId");

            migrationBuilder.CreateIndex(
                name: "IX_itinerary_segments_ItineraryId_Position",
                table: "itinerary_segments",
                columns: new[] { "ItineraryId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_itinerary_segments_ToStopId",
                table: "itinerary_segments",
                column: "ToStopId");

            migrationBuilder.Sql(
                """
                INSERT INTO itinerary_segments ("Id", "ItineraryId", "FromStopId", "ToStopId", "Position")
                SELECT
                    gen_random_uuid(),
                    s1."ItineraryId",
                    s1."Id",
                    s2."Id",
                    s1.rn::integer
                FROM (
                    SELECT "Id", "ItineraryId",
                           ROW_NUMBER() OVER (PARTITION BY "ItineraryId" ORDER BY "Position", "Id") AS rn
                    FROM itinerary_stops
                ) s1
                JOIN (
                    SELECT "Id", "ItineraryId",
                           ROW_NUMBER() OVER (PARTITION BY "ItineraryId" ORDER BY "Position", "Id") AS rn
                    FROM itinerary_stops
                ) s2 ON s1."ItineraryId" = s2."ItineraryId" AND s2.rn = s1.rn + 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "experience_proposals");

            migrationBuilder.DropTable(
                name: "itinerary_participation_history");

            migrationBuilder.DropTable(
                name: "itinerary_segments");
        }
    }
}
