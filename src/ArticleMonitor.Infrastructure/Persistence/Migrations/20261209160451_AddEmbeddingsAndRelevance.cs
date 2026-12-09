using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArticleMonitor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmbeddingsAndRelevance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The new scoring rule's version scores every keyword again from the start, which deletes these rows
            // anyway; without them, the new columns need no values.
            migrationBuilder.Sql("DELETE FROM [ArticleKeywordScores];");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArticleKeywordScores_Value",
                table: "ArticleKeywordScores");

            migrationBuilder.RenameColumn(
                name: "Value",
                table: "ArticleKeywordScores",
                newName: "Lexical");

            migrationBuilder.AddColumn<SqlVector<float>>(
                name: "Embedding",
                table: "Keywords",
                type: "vector(256)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmbeddingModel",
                table: "Keywords",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Semantic",
                table: "ArticleKeywordScores",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Relevance",
                table: "ArticleKeywordScores",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "ArticleEmbeddings",
                columns: table => new
                {
                    ArticleId = table.Column<long>(type: "bigint", nullable: false),
                    Vector = table.Column<SqlVector<float>>(type: "vector(256)", nullable: false),
                    Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArticleEmbeddings", x => x.ArticleId);
                    table.ForeignKey(
                        name: "FK_ArticleEmbeddings_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalTable: "Articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArticleKeywordScores_Lexical",
                table: "ArticleKeywordScores",
                sql: "[Lexical] >= 0.05 AND [Lexical] <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArticleKeywordScores_Relevance",
                table: "ArticleKeywordScores",
                sql: "[Relevance] >= 0 AND [Relevance] <= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArticleKeywordScores_Semantic",
                table: "ArticleKeywordScores",
                sql: "[Semantic] >= 0 AND [Semantic] <= 1");

            migrationBuilder.CreateIndex(
                name: "IX_ArticleEmbeddings_Model_ArticleId",
                table: "ArticleEmbeddings",
                columns: new[] { "Model", "ArticleId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Scores of the relevance rule are not lexical-only scores: the older rule computes them again.
            migrationBuilder.Sql("DELETE FROM [ArticleKeywordScores];");

            migrationBuilder.DropTable(
                name: "ArticleEmbeddings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArticleKeywordScores_Lexical",
                table: "ArticleKeywordScores");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArticleKeywordScores_Relevance",
                table: "ArticleKeywordScores");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArticleKeywordScores_Semantic",
                table: "ArticleKeywordScores");

            migrationBuilder.DropColumn(
                name: "Embedding",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "EmbeddingModel",
                table: "Keywords");

            migrationBuilder.DropColumn(
                name: "Semantic",
                table: "ArticleKeywordScores");

            migrationBuilder.DropColumn(
                name: "Relevance",
                table: "ArticleKeywordScores");

            migrationBuilder.RenameColumn(
                name: "Lexical",
                table: "ArticleKeywordScores",
                newName: "Value");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArticleKeywordScores_Value",
                table: "ArticleKeywordScores",
                sql: "[Value] >= 0.05 AND [Value] <= 1");
        }
    }
}
