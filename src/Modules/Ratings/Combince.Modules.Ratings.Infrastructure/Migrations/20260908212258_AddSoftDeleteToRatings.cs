using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.Ratings.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSoftDeleteToRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<double>(
                name: "Score",
                schema: "ratings",
                table: "PostRatings",
                type: "float",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                schema: "ratings",
                table: "PostRatings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "ratings",
                table: "PostRatings",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeletedAt",
                schema: "ratings",
                table: "PostRatings");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "ratings",
                table: "PostRatings");

            migrationBuilder.AlterColumn<int>(
                name: "Score",
                schema: "ratings",
                table: "PostRatings",
                type: "int",
                nullable: false,
                oldClrType: typeof(double),
                oldType: "float");
        }
    }
}
