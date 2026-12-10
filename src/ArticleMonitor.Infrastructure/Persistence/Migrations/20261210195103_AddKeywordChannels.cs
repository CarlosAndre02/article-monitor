using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArticleMonitor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKeywordChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KeywordChannels",
                columns: table => new
                {
                    KeywordId = table.Column<int>(type: "int", nullable: false),
                    ChannelId = table.Column<long>(type: "bigint", nullable: false),
                    MinRelevance = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false),
                    StartArticleId = table.Column<long>(type: "bigint", nullable: false),
                    DeliveredThroughArticleId = table.Column<long>(type: "bigint", nullable: false),
                    DigestDeliveredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PausedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PauseReason = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    LinkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KeywordChannels", x => x.KeywordId);
                    table.CheckConstraint("CK_KeywordChannels_MinRelevance", "[MinRelevance] >= 0 AND [MinRelevance] <= 1");
                    table.ForeignKey(
                        name: "FK_KeywordChannels_Keywords_KeywordId",
                        column: x => x.KeywordId,
                        principalTable: "Keywords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KeywordChannels");
        }
    }
}
