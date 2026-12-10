using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AndRod.Flangr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveS7PlusAddPluginSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data sources of S7comm-Plus moved to a plugin; delete them first, children before parents.
            migrationBuilder.Sql(
                "DELETE FROM RouteSources WHERE SourceId IN (SELECT Id FROM DataSources WHERE SourceType = 'S7Plus');"
            );
            migrationBuilder.Sql(
                "DELETE FROM DataSourceVariable WHERE DataSourceId IN (SELECT Id FROM DataSources WHERE SourceType = 'S7Plus');"
            );
            migrationBuilder.Sql(
                "DELETE FROM DataSourceConfiguration WHERE DataSourceId IN (SELECT Id FROM DataSources WHERE SourceType = 'S7Plus');"
            );
            migrationBuilder.Sql("DELETE FROM DataSources WHERE SourceType = 'S7Plus';");

            migrationBuilder.DropColumn(
                name: "Host",
                table: "DataSourceConfiguration");

            migrationBuilder.DropColumn(
                name: "MaxPollInterval",
                table: "DataSourceConfiguration");

            migrationBuilder.DropColumn(
                name: "PollInterval",
                table: "DataSourceConfiguration");

            migrationBuilder.DropColumn(
                name: "SecurityMode",
                table: "DataSourceConfiguration");

            migrationBuilder.AddColumn<string>(
                name: "PluginType",
                table: "DataSources",
                type: "TEXT",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PluginType",
                table: "DataSources");

            migrationBuilder.AddColumn<string>(
                name: "Host",
                table: "DataSourceConfiguration",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "MaxPollInterval",
                table: "DataSourceConfiguration",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "PollInterval",
                table: "DataSourceConfiguration",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecurityMode",
                table: "DataSourceConfiguration",
                type: "TEXT",
                nullable: true);
        }
    }
}
