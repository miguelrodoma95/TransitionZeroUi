using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransitionZero.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackerSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackerEntries_UserId",
                table: "TrackerEntries");

            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "TrackerEntries",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "TrackerEntries",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreationOrder",
                table: "TrackerEntries",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("SqlServer:Identity", "1, 1");

            migrationBuilder.AddColumn<string>(
                name: "Discipline",
                table: "TrackerEntries",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EntryType",
                table: "TrackerEntries",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RaceEndDate",
                table: "TrackerEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RaceName",
                table: "TrackerEntries",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RaceStartDate",
                table: "TrackerEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TypicalMonth",
                table: "TrackerEntries",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackerEntries_UserId_RaceId",
                table: "TrackerEntries",
                columns: new[] { "UserId", "RaceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackerEntries_UserId_RaceId",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "City",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "CreationOrder",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "Discipline",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "EntryType",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "RaceEndDate",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "RaceName",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "RaceStartDate",
                table: "TrackerEntries");

            migrationBuilder.DropColumn(
                name: "TypicalMonth",
                table: "TrackerEntries");

            migrationBuilder.CreateIndex(
                name: "IX_TrackerEntries_UserId",
                table: "TrackerEntries",
                column: "UserId");
        }
    }
}
