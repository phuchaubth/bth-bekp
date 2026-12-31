using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmrAutomaticSending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ConsentSignatures_FormId",
                table: "ConsentSignatures");

            migrationBuilder.DropIndex(
                name: "IX_ConsentForms_CompletedAtUtc",
                table: "ConsentForms");

            migrationBuilder.AddColumn<bool>(
                name: "Automatic",
                table: "EmrSubmissions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DocumentTypeId",
                table: "EmrSubmissions",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EncounterNo",
                table: "EmrSubmissions",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextAttemptAtUtc",
                table: "EmrSubmissions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RemovedAtUtc",
                table: "EmrSubmissions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_CompletedAtUtc",
                table: "OutpatientAssessments",
                column: "CompletedAtUtc",
                filter: "[CompletedAtUtc] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "Status", "Kind", "DepartmentId", "PatientId", "EncounterNo", "CompletedByUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_ReopenedAtUtc",
                table: "OutpatientAssessments",
                column: "ReopenedAtUtc",
                filter: "[ReopenedAtUtc] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "Status", "CompletedAtUtc", "DepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmrSubmissions_EncounterNo",
                table: "EmrSubmissions",
                column: "EncounterNo",
                filter: "[EncounterNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmrSubmissions_Status_NextAttemptAtUtc",
                table: "EmrSubmissions",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentSignatures_FormId",
                table: "ConsentSignatures",
                column: "FormId")
                .Annotation("SqlServer:Include", new[] { "Role", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentForms_CompletedAtUtc",
                table: "ConsentForms",
                column: "CompletedAtUtc",
                filter: "[CompletedAtUtc] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "DepartmentId", "CreatedByUserId", "Status", "TemplateId", "PatientId", "EncounterNo" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutpatientAssessments_CompletedAtUtc",
                table: "OutpatientAssessments");

            migrationBuilder.DropIndex(
                name: "IX_OutpatientAssessments_ReopenedAtUtc",
                table: "OutpatientAssessments");

            migrationBuilder.DropIndex(
                name: "IX_EmrSubmissions_EncounterNo",
                table: "EmrSubmissions");

            migrationBuilder.DropIndex(
                name: "IX_EmrSubmissions_Status_NextAttemptAtUtc",
                table: "EmrSubmissions");

            migrationBuilder.DropIndex(
                name: "IX_ConsentSignatures_FormId",
                table: "ConsentSignatures");

            migrationBuilder.DropIndex(
                name: "IX_ConsentForms_CompletedAtUtc",
                table: "ConsentForms");

            migrationBuilder.DropColumn(
                name: "Automatic",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "DocumentTypeId",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "EncounterNo",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "RemovedAtUtc",
                table: "EmrSubmissions");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentSignatures_FormId",
                table: "ConsentSignatures",
                column: "FormId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentForms_CompletedAtUtc",
                table: "ConsentForms",
                column: "CompletedAtUtc",
                filter: "[CompletedAtUtc] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "DepartmentId", "CreatedByUserId" });
        }
    }
}
