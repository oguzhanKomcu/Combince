using Microsoft.EntityFrameworkCore.Migrations;
using System;
using System.Collections.Frozen;

#nullable disable

namespace Combince.Modules.Social.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSavedPostsTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SavedPosts",
                schema: "social",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PostId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SavedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedPosts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SavedPosts_UserId_PostId",
                schema: "social",
                table: "SavedPosts",
                columns: new[] { "UserId", "PostId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SavedPosts",
                schema: "social");
        }
    }
}






































