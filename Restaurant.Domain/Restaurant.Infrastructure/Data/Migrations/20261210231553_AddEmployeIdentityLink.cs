using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeIdentityLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdentityUserId",
                table: "Employes",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Telephone",
                table: "Employes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employes_Email",
                table: "Employes",
                column: "Email");

            migrationBuilder.CreateIndex(
                name: "IX_Employes_IdentityUserId",
                table: "Employes",
                column: "IdentityUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Employes_Email",
                table: "Employes");

            migrationBuilder.DropIndex(
                name: "IX_Employes_IdentityUserId",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "IdentityUserId",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "Telephone",
                table: "Employes");
        }
    }
}
