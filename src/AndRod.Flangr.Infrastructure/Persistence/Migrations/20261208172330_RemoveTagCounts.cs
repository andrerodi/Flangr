using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AndRod.Flangr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveTagCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TagCount",
                table: "DataSourceVariable");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TagCount",
                table: "DataSourceVariable",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);
        }
    }
}
