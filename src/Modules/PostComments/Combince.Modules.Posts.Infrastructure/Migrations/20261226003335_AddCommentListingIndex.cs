using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Combince.Modules.PostComments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCommentListingIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Comments_Post_Listing",
                schema: "comments",
                table: "Comments",
                columns: new[] { "PostId", "ParentCommentId", "IsActive", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Comments_Post_Listing",
                schema: "comments",
                table: "Comments");
        }
    }
}
