using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArticleMonitor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSourceName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Sources",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            // The Worker copies each module's name at startup; until then, and for a source whose module was
            // removed, the key stands in for it.
            migrationBuilder.Sql("UPDATE [Sources] SET [Name] = [Key];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                table: "Sources");
        }
    }
}
