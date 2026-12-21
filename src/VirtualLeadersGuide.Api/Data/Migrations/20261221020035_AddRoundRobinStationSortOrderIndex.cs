using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VirtualLeadersGuide.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261221020035_AddRoundRobinStationSortOrderIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinStations_RoundRobinId_SortOrder",
            table: "RoundRobinStations",
            columns: new[] { "RoundRobinId", "SortOrder" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_RoundRobinStations_RoundRobinId_SortOrder",
            table: "RoundRobinStations");
    }
}
