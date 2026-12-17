using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiskOps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImpairmentPermits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ImpairmentPermits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PermitCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    FacilityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SystemAffected = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    FireWatchAssigned = table.Column<bool>(type: "bit", nullable: false),
                    FireWatchOwner = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Precautions = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    ScheduledStartAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpectedRestoreAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActivatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RestoredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RestorationNotes = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RestoredByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImpairmentPermits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImpairmentPermits_Assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImpairmentPermits_Facilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "Facilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ImpairmentPermits_AssetId",
                table: "ImpairmentPermits",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_ImpairmentPermits_FacilityId",
                table: "ImpairmentPermits",
                column: "FacilityId");

            migrationBuilder.CreateIndex(
                name: "IX_ImpairmentPermits_OrganizationId_FacilityId_Status_ExpectedRestoreAt",
                table: "ImpairmentPermits",
                columns: new[] { "OrganizationId", "FacilityId", "Status", "ExpectedRestoreAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ImpairmentPermits_OrganizationId_PermitCode",
                table: "ImpairmentPermits",
                columns: new[] { "OrganizationId", "PermitCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImpairmentPermits");
        }
    }
}
