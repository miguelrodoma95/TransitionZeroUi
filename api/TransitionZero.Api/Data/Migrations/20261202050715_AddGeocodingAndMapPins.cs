using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransitionZero.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGeocodingAndMapPins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GeocodeStatus",
                table: "Lodgings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Lodgings",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Lodgings",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GeocodeStatus",
                table: "ItineraryItems",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "ItineraryItems",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "ItineraryItems",
                type: "float",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GeocodeCache",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Query = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: true),
                    Longitude = table.Column<double>(type: "float", nullable: true),
                    FormattedAddress = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GeocodeCache", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GeocodeCache_Query",
                table: "GeocodeCache",
                column: "Query",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GeocodeCache");

            migrationBuilder.DropColumn(
                name: "GeocodeStatus",
                table: "Lodgings");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Lodgings");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Lodgings");

            migrationBuilder.DropColumn(
                name: "GeocodeStatus",
                table: "ItineraryItems");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "ItineraryItems");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "ItineraryItems");
        }
    }
}
