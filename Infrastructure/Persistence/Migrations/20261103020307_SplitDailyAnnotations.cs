using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkReportTool.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SplitDailyAnnotations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PercentComplete",
                table: "WorkItemAnnotations");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "WorkItemAnnotations");

            migrationBuilder.CreateTable(
                name: "WorkItemDailyAnnotations",
                columns: table => new
                {
                    WorkItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: true),
                    PercentComplete = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkItemDailyAnnotations", x => new { x.WorkItemId, x.Date });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkItemDailyAnnotations");

            migrationBuilder.AddColumn<int>(
                name: "PercentComplete",
                table: "WorkItemAnnotations",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "WorkItemAnnotations",
                type: "TEXT",
                nullable: true);
        }
    }
}
