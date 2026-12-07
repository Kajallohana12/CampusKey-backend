using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CampusKey.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCardScanLogOutcome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CardScanLogs_DigitalCards_DigitalCardId",
                table: "CardScanLogs");

            migrationBuilder.DropIndex(
                name: "IX_CardScanLogs_DigitalCardId_CreatedAtUtc",
                table: "CardScanLogs");

            migrationBuilder.AlterColumn<Guid>(
                name: "DigitalCardId",
                table: "CardScanLogs",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "Outcome",
                table: "CardScanLogs",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Valid");

            migrationBuilder.AddColumn<DateTime>(
                name: "TokenIssuedAtUtc",
                table: "CardScanLogs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardScanLogs_DigitalCardId_CreatedAtUtc",
                table: "CardScanLogs",
                columns: new[] { "DigitalCardId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CardScanLogs_Outcome_CreatedAtUtc",
                table: "CardScanLogs",
                columns: new[] { "Outcome", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CardScanLogs_ScannedByUserId_CreatedAtUtc",
                table: "CardScanLogs",
                columns: new[] { "ScannedByUserId", "CreatedAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_CardScanLogs_DigitalCards_DigitalCardId",
                table: "CardScanLogs",
                column: "DigitalCardId",
                principalTable: "DigitalCards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CardScanLogs_DigitalCards_DigitalCardId",
                table: "CardScanLogs");

            migrationBuilder.DropIndex(
                name: "IX_CardScanLogs_DigitalCardId_CreatedAtUtc",
                table: "CardScanLogs");

            migrationBuilder.DropIndex(
                name: "IX_CardScanLogs_Outcome_CreatedAtUtc",
                table: "CardScanLogs");

            migrationBuilder.DropIndex(
                name: "IX_CardScanLogs_ScannedByUserId_CreatedAtUtc",
                table: "CardScanLogs");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "CardScanLogs");

            migrationBuilder.DropColumn(
                name: "TokenIssuedAtUtc",
                table: "CardScanLogs");

            migrationBuilder.AlterColumn<Guid>(
                name: "DigitalCardId",
                table: "CardScanLogs",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: Guid.Empty,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CardScanLogs_DigitalCardId_CreatedAtUtc",
                table: "CardScanLogs",
                columns: new[] { "DigitalCardId", "CreatedAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_CardScanLogs_DigitalCards_DigitalCardId",
                table: "CardScanLogs",
                column: "DigitalCardId",
                principalTable: "DigitalCards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
