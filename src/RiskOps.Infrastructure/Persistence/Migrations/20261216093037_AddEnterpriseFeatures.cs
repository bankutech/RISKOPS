using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiskOps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEnterpriseFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NextScheduledDate",
                table: "Inspections",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecurrenceIntervalDays",
                table: "Inspections",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SpawnedNextInspectionId",
                table: "Inspections",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TemplateId",
                table: "Inspections",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DependsOnActionId",
                table: "CorrectiveActions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EscalationPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tier1MaxDays = table.Column<int>(type: "int", nullable: false),
                    Tier2MaxDays = table.Column<int>(type: "int", nullable: false),
                    ReminderLeadDays = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EscalationPolicies", x => x.Id);
                    table.CheckConstraint("CK_EscalationPolicies_Reminder", "[ReminderLeadDays] BETWEEN 0 AND 30");
                    table.CheckConstraint("CK_EscalationPolicies_Tier1", "[Tier1MaxDays] BETWEEN 1 AND 180");
                    table.CheckConstraint("CK_EscalationPolicies_Tier2", "[Tier2MaxDays] > [Tier1MaxDays] AND [Tier2MaxDays] <= 365");
                    table.ForeignKey(
                        name: "FK_EscalationPolicies_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InspectionTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    InspectionType = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InspectionTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NotificationPreferences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InspectionAssignmentsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    ActionAssignmentsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    EscalationAlertsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AnnouncementsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationPreferences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificationPreferences_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Severity = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    LinkUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notifications_AspNetUsers_RecipientUserId",
                        column: x => x.RecipientUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InspectionTemplateItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    Prompt = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InspectionTemplateItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InspectionTemplateItems_InspectionTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "InspectionTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Inspections_SpawnedNextInspectionId",
                table: "Inspections",
                column: "SpawnedNextInspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_Inspections_TemplateId",
                table: "Inspections",
                column: "TemplateId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Inspections_Recurrence",
                table: "Inspections",
                sql: "[RecurrenceIntervalDays] IS NULL OR [RecurrenceIntervalDays] BETWEEN 7 AND 365");

            migrationBuilder.CreateIndex(
                name: "IX_CorrectiveActions_DependsOnActionId",
                table: "CorrectiveActions",
                column: "DependsOnActionId");

            migrationBuilder.CreateIndex(
                name: "IX_EscalationPolicies_OrganizationId",
                table: "EscalationPolicies",
                column: "OrganizationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InspectionTemplateItems_OrganizationId_TemplateId_SortOrder",
                table: "InspectionTemplateItems",
                columns: new[] { "OrganizationId", "TemplateId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_InspectionTemplateItems_TemplateId",
                table: "InspectionTemplateItems",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionTemplates_OrganizationId_IsActive_InspectionType",
                table: "InspectionTemplates",
                columns: new[] { "OrganizationId", "IsActive", "InspectionType" });

            migrationBuilder.CreateIndex(
                name: "IX_InspectionTemplates_OrganizationId_Name",
                table: "InspectionTemplates",
                columns: new[] { "OrganizationId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationPreferences_OrganizationId_UserId",
                table: "NotificationPreferences",
                columns: new[] { "OrganizationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationPreferences_UserId",
                table: "NotificationPreferences",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_OrganizationId_RecipientUserId_IsRead_CreatedAt",
                table: "Notifications",
                columns: new[] { "OrganizationId", "RecipientUserId", "IsRead", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RecipientUserId",
                table: "Notifications",
                column: "RecipientUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_CorrectiveActions_CorrectiveActions_DependsOnActionId",
                table: "CorrectiveActions",
                column: "DependsOnActionId",
                principalTable: "CorrectiveActions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Inspections_InspectionTemplates_TemplateId",
                table: "Inspections",
                column: "TemplateId",
                principalTable: "InspectionTemplates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Inspections_Inspections_SpawnedNextInspectionId",
                table: "Inspections",
                column: "SpawnedNextInspectionId",
                principalTable: "Inspections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CorrectiveActions_CorrectiveActions_DependsOnActionId",
                table: "CorrectiveActions");

            migrationBuilder.DropForeignKey(
                name: "FK_Inspections_InspectionTemplates_TemplateId",
                table: "Inspections");

            migrationBuilder.DropForeignKey(
                name: "FK_Inspections_Inspections_SpawnedNextInspectionId",
                table: "Inspections");

            migrationBuilder.DropTable(
                name: "EscalationPolicies");

            migrationBuilder.DropTable(
                name: "InspectionTemplateItems");

            migrationBuilder.DropTable(
                name: "NotificationPreferences");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropTable(
                name: "InspectionTemplates");

            migrationBuilder.DropIndex(
                name: "IX_Inspections_SpawnedNextInspectionId",
                table: "Inspections");

            migrationBuilder.DropIndex(
                name: "IX_Inspections_TemplateId",
                table: "Inspections");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Inspections_Recurrence",
                table: "Inspections");

            migrationBuilder.DropIndex(
                name: "IX_CorrectiveActions_DependsOnActionId",
                table: "CorrectiveActions");

            migrationBuilder.DropColumn(
                name: "NextScheduledDate",
                table: "Inspections");

            migrationBuilder.DropColumn(
                name: "RecurrenceIntervalDays",
                table: "Inspections");

            migrationBuilder.DropColumn(
                name: "SpawnedNextInspectionId",
                table: "Inspections");

            migrationBuilder.DropColumn(
                name: "TemplateId",
                table: "Inspections");

            migrationBuilder.DropColumn(
                name: "DependsOnActionId",
                table: "CorrectiveActions");
        }
    }
}
