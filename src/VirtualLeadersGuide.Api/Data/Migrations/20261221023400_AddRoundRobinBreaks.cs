using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VirtualLeadersGuide.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261221023400_AddRoundRobinBreaks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RoundRobinBreaks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoundRobinId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AfterSession = table.Column<int>(type: "int", nullable: false),
                Minutes = table.Column<int>(type: "int", nullable: false),
                Label = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoundRobinBreaks", x => x.Id);
                table.CheckConstraint("CK_RoundRobinBreaks_AfterSession_Min", "[AfterSession] >= 1");
                table.CheckConstraint("CK_RoundRobinBreaks_Label_NotEmpty", "[Label] IS NULL OR TRIM([Label]) <> ''");
                table.CheckConstraint("CK_RoundRobinBreaks_Minutes_Range", "[Minutes] BETWEEN 5 AND 120");
                table.ForeignKey(
                    name: "FK_RoundRobinBreaks_RoundRobins_RoundRobinId",
                    column: x => x.RoundRobinId,
                    principalTable: "RoundRobins",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinBreaks_EventId",
            table: "RoundRobinBreaks",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_RoundRobinBreaks_RoundRobinId_AfterSession",
            table: "RoundRobinBreaks",
            columns: new[] { "RoundRobinId", "AfterSession" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RoundRobinBreaks");
    }
}
