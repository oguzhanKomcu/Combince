using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.Social.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSoftDeleteToSocial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                schema: "social",
                table: "SavedPosts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "social",
                table: "SavedPosts",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeletedAt",
                schema: "social",
                table: "SavedPosts");

            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "social",
                table: "SavedPosts");
        }
    }
}
