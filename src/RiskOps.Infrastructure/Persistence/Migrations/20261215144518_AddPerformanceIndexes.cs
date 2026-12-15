using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiskOps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_ExpiresAt_RevokedAt",
                table: "RefreshTokens",
                columns: new[] { "ExpiresAt", "RevokedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CorrectiveActions_Status_DueDate_IsOverdue",
                table: "CorrectiveActions",
                columns: new[] { "Status", "DueDate", "IsOverdue" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_ExpiresAt_RevokedAt",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_CorrectiveActions_Status_DueDate_IsOverdue",
                table: "CorrectiveActions");
        }
    }
}
