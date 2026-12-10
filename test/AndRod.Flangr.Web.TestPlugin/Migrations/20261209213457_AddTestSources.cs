using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AndRod.Flangr.Web.TestPlugin.Migrations
{
    /// <inheritdoc />
    public partial class AddTestSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TestPlugin_Sources",
                columns: table => new
                {
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Address = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestPlugin_Sources", x => x.SourceId);
                    table.ForeignKey(
                        name: "FK_TestPlugin_Sources_DataSources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "DataSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TestPlugin_Sources");
        }
    }
}
