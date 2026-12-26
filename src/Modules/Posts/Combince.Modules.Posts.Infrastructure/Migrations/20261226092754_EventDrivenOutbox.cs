using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.Posts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EventDrivenOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CommentCount",
                schema: "posts",
                table: "Posts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "RatingSummaryAt",
                schema: "posts",
                table: "Posts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InboxMessages",
                schema: "posts",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Consumer = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxMessages", x => new { x.MessageId, x.Consumer });
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                schema: "posts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    Error = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Pending",
                schema: "posts",
                table: "OutboxMessages",
                column: "OccurredAt",
                filter: "[ProcessedAt] IS NULL");
            // Mevcut veride yorum sayacını bir kez doldur (bundan sonra CommentCreated/CommentDeleted olaylarıyla güncellenir).
            // Yeni kurulumda comments şeması henüz yoksa atlanır.
            migrationBuilder.Sql(@"IF OBJECT_ID(N'[comments].[Comments]') IS NOT NULL
EXEC(N'UPDATE p SET p.CommentCount = (SELECT COUNT(*) FROM [comments].[Comments] c WHERE c.PostId = p.Id AND c.IsActive = 1) FROM [posts].[Posts] p');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InboxMessages",
                schema: "posts");

            migrationBuilder.DropTable(
                name: "OutboxMessages",
                schema: "posts");

            migrationBuilder.DropColumn(
                name: "CommentCount",
                schema: "posts",
                table: "Posts");

            migrationBuilder.DropColumn(
                name: "RatingSummaryAt",
                schema: "posts",
                table: "Posts");
        }
    }
}
