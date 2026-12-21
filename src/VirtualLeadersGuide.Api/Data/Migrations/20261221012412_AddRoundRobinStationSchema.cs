using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VirtualLeadersGuide.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261221012412_AddRoundRobinStationSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RoundRobinStations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoundRobinId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoundRobinStations", x => x.Id);
                table.ForeignKey(
                    name: "FK_RoundRobinStations_RoundRobins_RoundRobinId",
                    column: x => x.RoundRobinId,
                    principalTable: "RoundRobins",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RoundRobinStations_Sections_SectionId",
                    column: x => x.SectionId,
                    principalTable: "Sections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinStations_EventId",
            table: "RoundRobinStations",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinStations_RoundRobinId_SectionId",
            table: "RoundRobinStations",
            columns: new[] { "RoundRobinId", "SectionId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinStations_SectionId",
            table: "RoundRobinStations",
            column: "SectionId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RoundRobinStations");
    }
}
