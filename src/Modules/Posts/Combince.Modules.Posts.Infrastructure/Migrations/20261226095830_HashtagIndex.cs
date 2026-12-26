using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.Posts.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HashtagIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PostTags",
                schema: "posts",
                columns: table => new
                {
                    Tag = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    PostId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Audience = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PostTags", x => new { x.Tag, x.PostId });
                    table.ForeignKey(
                        name: "FK_PostTags_Posts_PostId",
                        column: x => x.PostId,
                        principalSchema: "posts",
                        principalTable: "Posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PostTags_Post",
                schema: "posts",
                table: "PostTags",
                column: "PostId");

            migrationBuilder.CreateIndex(
                name: "IX_PostTags_Recent",
                schema: "posts",
                table: "PostTags",
                column: "CreatedAt")
                .Annotation("SqlServer:Include", new[] { "Tag", "Audience" });

            // Mevcut gönderilerin etiketlerini dizine aktar (sadece aktif gönderiler, tekrarsız)
            migrationBuilder.Sql(@"
INSERT INTO [posts].[PostTags] ([Tag], [PostId], [CreatedAt], [Audience])
SELECT DISTINCT LEFT(j.[value], 30), p.[Id], p.[CreatedAt], p.[Audience]
FROM [posts].[Posts] p
CROSS APPLY OPENJSON(CASE WHEN ISJSON(p.[Tags]) = 1 THEN p.[Tags] ELSE N'[]' END) j
WHERE p.[IsActive] = 1 AND LEN(j.[value]) > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PostTags",
                schema: "posts");
        }
    }
}
