using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.PostComments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLikeCountToComments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LikeCount",
                schema: "comments",
                table: "Comments",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LikeCount",
                schema: "comments",
                table: "Comments");
        }
    }
}
