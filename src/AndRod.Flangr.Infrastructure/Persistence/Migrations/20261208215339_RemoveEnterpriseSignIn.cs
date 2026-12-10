using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AndRod.Flangr.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveEnterpriseSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActiveDirectory_Enabled",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_Host",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_Mappings",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_Port",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_SearchBase",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_Security",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_ServiceAccount",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "ActiveDirectory_ServiceAccountPassword",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_Authority",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_ClientId",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_ClientSecret",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_DisplayName",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_Enabled",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_Mappings",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_RoleClaim",
                table: "SignInSettings");

            migrationBuilder.DropColumn(
                name: "Oidc_Scopes",
                table: "SignInSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ActiveDirectory_Enabled",
                table: "SignInSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ActiveDirectory_Host",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ActiveDirectory_Mappings",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "ActiveDirectory_Port",
                table: "SignInSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ActiveDirectory_SearchBase",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ActiveDirectory_Security",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ActiveDirectory_ServiceAccount",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ActiveDirectory_ServiceAccountPassword",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Oidc_Authority",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Oidc_ClientId",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Oidc_ClientSecret",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Oidc_DisplayName",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "Oidc_Enabled",
                table: "SignInSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Oidc_Mappings",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Oidc_RoleClaim",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Oidc_Scopes",
                table: "SignInSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }
    }
}
