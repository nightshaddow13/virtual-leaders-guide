using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VirtualLeadersGuide.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261218033905_AddRoundRobinSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RoundRobins",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TabId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SubTabId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                SessionMinutes = table.Column<int>(type: "int", nullable: false),
                ChangeoverMinutes = table.Column<int>(type: "int", nullable: false),
                SessionCount = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoundRobins", x => x.Id);
                table.CheckConstraint("CK_RoundRobins_ChangeoverMinutes_Range", "[ChangeoverMinutes] BETWEEN 0 AND 60");
                table.CheckConstraint("CK_RoundRobins_Name_NotEmpty", "[Name] IS NULL OR TRIM([Name]) <> ''");
                table.CheckConstraint("CK_RoundRobins_SessionCount_Range", "[SessionCount] BETWEEN 1 AND 6");
                table.CheckConstraint("CK_RoundRobins_SessionMinutes_Range", "[SessionMinutes] BETWEEN 5 AND 240");
                table.ForeignKey(
                    name: "FK_RoundRobins_SubTabs_SubTabId",
                    column: x => x.SubTabId,
                    principalTable: "SubTabs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_RoundRobins_Tabs_TabId",
                    column: x => x.TabId,
                    principalTable: "Tabs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobins_EventId",
            table: "RoundRobins",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobins_SubTabId",
            table: "RoundRobins",
            column: "SubTabId");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobins_TabOnly",
            table: "RoundRobins",
            column: "TabId",
            unique: true,
            filter: "[SubTabId] IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobins_TabSubTab",
            table: "RoundRobins",
            columns: new[] { "TabId", "SubTabId" },
            unique: true,
            filter: "[SubTabId] IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RoundRobins");
    }
}
