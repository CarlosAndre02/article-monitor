using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArticleMonitor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddArticleRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Articles_ContentStatus_CollectedAt",
                table: "Articles",
                columns: new[] { "ContentStatus", "CollectedAt" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Articles_ExpiredContent",
                table: "Articles",
                sql: "[ContentStatus] <> 'Expired' OR [Content] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Articles_ContentStatus_CollectedAt",
                table: "Articles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Articles_ExpiredContent",
                table: "Articles");
        }
    }
}
