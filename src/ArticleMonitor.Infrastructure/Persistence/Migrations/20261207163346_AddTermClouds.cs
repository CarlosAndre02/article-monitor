using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArticleMonitor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTermClouds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CloudGeneratedAt",
                table: "Keywords",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CloudModel",
                table: "Keywords",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FailureReason",
                table: "Keywords",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GenerationAttempts",
                table: "Keywords",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "Keywords",
                type: "datetimeoffset",
                nullable: true);

            // Keywords registered before this migration are due right away.
            migrationBuilder.Sql("UPDATE [Keywords] SET [NextAttemptAt] = [RegisteredAt] WHERE [Status] = 'Pending';");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Keywords",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KeywordTerms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Term = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ComparisonKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: true),
                    KeywordId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KeywordTerms", x => x.Id);
                    table.CheckConstraint("CK_KeywordTerms_NegativeHasNoWeight", "([Kind] = 'Negative' AND [Weight] IS NULL) OR ([Kind] <> 'Negative' AND [Weight] IS NOT NULL)");
                    table.CheckConstraint("CK_KeywordTerms_Weight", "[Weight] >= 0 AND [Weight] <= 1");
                    table.ForeignKey(
                        name: "FK_KeywordTerms_Keywords_KeywordId",
                        column: x => x.KeywordId,
                        principalTable: "Keywords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Keywords_NextAttemptAt",
                table: "Keywords",
                column: "NextAttemptAt",
                filter: "[Status] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_KeywordTerms_KeywordId_ComparisonKey",
                table: "KeywordTerms",
                columns: new[] { "KeywordId", "ComparisonKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KeywordTerms");

            migrationBuilder.DropIndex(
                name: "IX_Keywords_NextAttemptAt",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "CloudGeneratedAt",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "CloudModel",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "FailureReason",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "GenerationAttempts",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Keywords");
        }
    }
}
