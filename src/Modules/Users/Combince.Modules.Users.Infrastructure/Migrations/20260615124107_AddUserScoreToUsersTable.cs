using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.Users.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUserScoreToUsersTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "UserScore",
                schema: "users",
                table: "Users",
                type: "float",
                nullable: false,
                defaultValue: 0.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UserScore",
                schema: "users",
                table: "Users");
        }
    }
}
