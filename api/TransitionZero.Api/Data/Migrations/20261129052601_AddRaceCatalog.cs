using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransitionZero.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRaceCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RaceEvents",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Discipline = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Series = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    City = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Country = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DistanceLabel = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EntryType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NextDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NextEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    TypicalMonth = table.Column<int>(type: "int", nullable: false),
                    EntryOpensAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EntryClosesAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    OfficialUrl = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    FeaturedRank = table.Column<int>(type: "int", nullable: true),
                    Source = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    LastVerified = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RaceEvents", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RaceEvents");
        }
    }
}
