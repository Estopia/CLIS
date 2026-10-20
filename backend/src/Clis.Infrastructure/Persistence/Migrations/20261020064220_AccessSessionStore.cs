using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Clis.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccessSessionStore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "access");

            migrationBuilder.CreateTable(
                name: "SessionRecord",
                schema: "access",
                columns: table => new
                {
                    Digest = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Ciphertext = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    Nonce = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    Tag = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    WrappedKey = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    KeyVersion = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionRecord", x => x.Digest);
                });

            migrationBuilder.CreateTable(
                name: "SignInTransaction",
                schema: "access",
                columns: table => new
                {
                    Digest = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RetentionExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SessionDigest = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: true),
                    Ciphertext = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    Nonce = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    Tag = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    WrappedKey = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    KeyVersion = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SignInTransaction", x => x.Digest);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SessionRecord_ExpiresAtUtc",
                schema: "access",
                table: "SessionRecord",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SignInTransaction_RetentionExpiresAtUtc",
                schema: "access",
                table: "SignInTransaction",
                column: "RetentionExpiresAtUtc");

            // Adding the deployed identity to this role is a separately approved environment step.
            migrationBuilder.Sql("IF DATABASE_PRINCIPAL_ID('clis_access_app') IS NULL CREATE ROLE [clis_access_app];");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[access] TO [clis_access_app];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP ROLE IF EXISTS [clis_access_app];");

            migrationBuilder.DropTable(
                name: "SessionRecord",
                schema: "access");

            migrationBuilder.DropTable(
                name: "SignInTransaction",
                schema: "access");
        }
    }
}
