using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISL.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddListingPublishedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status_PublishedAt",
                table: "Listings",
                columns: new[] { "Status", "PublishedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Listings_Status_PublishedAt",
                table: "Listings");
        }
    }
}
