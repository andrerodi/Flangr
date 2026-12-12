using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AndRod.Flangr.EnterpriseSignIn.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnterpriseSignInInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EnterpriseSignIn_Settings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActiveDirectory_Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ActiveDirectory_Host = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveDirectory_Port = table.Column<int>(type: "INTEGER", nullable: false),
                    ActiveDirectory_Security = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveDirectory_SearchBase = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveDirectory_ServiceAccount = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveDirectory_ServiceAccountPassword = table.Column<string>(type: "TEXT", nullable: false),
                    ActiveDirectory_Mappings = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Oidc_DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_Authority = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_ClientId = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_ClientSecret = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_Scopes = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_RoleClaim = table.Column<string>(type: "TEXT", nullable: false),
                    Oidc_Mappings = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnterpriseSignIn_Settings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EnterpriseSignIn_Settings");
        }
    }
}
