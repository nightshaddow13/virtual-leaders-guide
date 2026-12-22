using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VirtualLeadersGuide.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261221023216_AddRoundRobinGroupSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RoundRobinGroups",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoundRobinId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoundRobinGroups", x => x.Id);
                table.ForeignKey(
                    name: "FK_RoundRobinGroups_Groups_GroupId",
                    column: x => x.GroupId,
                    principalTable: "Groups",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RoundRobinGroups_RoundRobins_RoundRobinId",
                    column: x => x.RoundRobinId,
                    principalTable: "RoundRobins",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinGroups_EventId",
            table: "RoundRobinGroups",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinGroups_GroupId",
            table: "RoundRobinGroups",
            column: "GroupId");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinGroups_RoundRobinId_GroupId",
            table: "RoundRobinGroups",
            columns: new[] { "RoundRobinId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinGroups_RoundRobinId_SortOrder",
            table: "RoundRobinGroups",
            columns: new[] { "RoundRobinId", "SortOrder" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RoundRobinGroups");
    }
}
