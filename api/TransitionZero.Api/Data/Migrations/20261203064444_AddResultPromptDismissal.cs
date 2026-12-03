using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TransitionZero.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddResultPromptDismissal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResultPromptDismissedAt",
                table: "Trips",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ResultPromptDismissedAt",
                table: "Trips");
        }
    }
}
