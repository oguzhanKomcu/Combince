using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.Posts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMediaMetadataAndAudience : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "MediaUrl",
                schema: "posts",
                table: "Posts",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                schema: "posts",
                table: "Posts",
                type: "nvarchar(2200)",
                maxLength: 2200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<int>(
                name: "Audience",
                schema: "posts",
                table: "Posts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "DurationSeconds",
                schema: "posts",
                table: "Posts",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MediaHeight",
                schema: "posts",
                table: "Posts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MediaWidth",
                schema: "posts",
                table: "Posts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PlaceholderColor",
                schema: "posts",
                table: "Posts",
                type: "nvarchar(9)",
                maxLength: 9,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ThumbnailUrl",
                schema: "posts",
                table: "Posts",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                schema: "posts",
                table: "Posts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Posts_Author",
                schema: "posts",
                table: "Posts",
                columns: new[] { "UserId", "IsActive", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Posts_Feed",
                schema: "posts",
                table: "Posts",
                columns: new[] { "IsActive", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Posts_Feed_Audience",
                schema: "posts",
                table: "Posts",
                columns: new[] { "IsActive", "Audience", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Posts_Author",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropIndex(
                name: "IX_Posts_Feed",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropIndex(
                name: "IX_Posts_Feed_Audience",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "Audience",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "DurationSeconds",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "MediaHeight",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "MediaWidth",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "PlaceholderColor",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "ThumbnailUrl",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                schema: "posts",
                table: "Posts");

            migrationBuilder.AlterColumn<string>(
                name: "MediaUrl",
                schema: "posts",
                table: "Posts",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(512)",
                oldMaxLength: 512);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                schema: "posts",
                table: "Posts",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(2200)",
                oldMaxLength: 2200);
        }
    }
}
