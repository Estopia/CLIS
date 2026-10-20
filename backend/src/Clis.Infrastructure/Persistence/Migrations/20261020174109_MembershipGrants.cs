using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Clis.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MembershipGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MembershipGrant",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganisationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LaboratoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Permission = table.Column<int>(type: "int", nullable: false),
                    ValidFromUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ValidUntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MembershipGrant", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MembershipGrantEvent",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<byte>(type: "tinyint", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganisationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LaboratoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Permission = table.Column<int>(type: "int", nullable: false),
                    ActorTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MembershipGrantEvent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MembershipGrantEvent_MembershipGrant_GrantId",
                        column: x => x.GrantId,
                        principalSchema: "access",
                        principalTable: "MembershipGrant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MembershipGrant_RevokedAtUtc",
                schema: "access",
                table: "MembershipGrant",
                column: "RevokedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipGrant_TenantId_ObjectId_OrganisationId_LaboratoryId_Permission",
                schema: "access",
                table: "MembershipGrant",
                columns: new[] { "TenantId", "ObjectId", "OrganisationId", "LaboratoryId", "Permission" },
                unique: true,
                filter: "[RevokedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipGrant_ValidUntilUtc",
                schema: "access",
                table: "MembershipGrant",
                column: "ValidUntilUtc");

            migrationBuilder.CreateIndex(
                name: "IX_MembershipGrantEvent_GrantId_OccurredAtUtc",
                schema: "access",
                table: "MembershipGrantEvent",
                columns: new[] { "GrantId", "OccurredAtUtc" });

            // The roles come from the previous migration. Events are append-only for the API: no UPDATE and no DELETE.
            // Only the cleanup role erases, and only through retention cleanup; it can neither insert nor update.
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE ON OBJECT::[access].[MembershipGrant] TO [clis_access_app];");
            migrationBuilder.Sql("GRANT SELECT, INSERT ON OBJECT::[access].[MembershipGrantEvent] TO [clis_access_app];");
            foreach (var table in new[] { "MembershipGrant", "MembershipGrantEvent" })
            {
                migrationBuilder.Sql($"GRANT SELECT, DELETE ON OBJECT::[access].[{table}] TO [clis_access_cleanup];");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MembershipGrantEvent",
                schema: "access");

            migrationBuilder.DropTable(
                name: "MembershipGrant",
                schema: "access");
        }
    }
}
