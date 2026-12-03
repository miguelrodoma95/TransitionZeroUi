using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransitionZero.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRaceResultsDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ResultsDate",
                table: "RaceEvents",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ResultsDate",
                table: "RaceEvents");
        }
    }
}
