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

            // Adding the deployed identities to these roles is a separately approved environment step.
            // The API store never deletes (it revokes by UPDATE); only the cleanup role may delete, and it can neither write nor insert.
            migrationBuilder.Sql("IF DATABASE_PRINCIPAL_ID('clis_access_app') IS NULL CREATE ROLE [clis_access_app];");
            migrationBuilder.Sql("IF DATABASE_PRINCIPAL_ID('clis_access_cleanup') IS NULL CREATE ROLE [clis_access_cleanup];");
            foreach (var table in new[] { "SignInTransaction", "SessionRecord" })
            {
                migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE ON OBJECT::[access].[{table}] TO [clis_access_app];");
                migrationBuilder.Sql($"GRANT SELECT, DELETE ON OBJECT::[access].[{table}] TO [clis_access_cleanup];");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A role with members cannot be dropped, so the members are removed first.
            migrationBuilder.Sql("""
                DECLARE @sql nvarchar(max) = N'';
                SELECT @sql += N'ALTER ROLE ' + QUOTENAME(r.name) + N' DROP MEMBER ' + QUOTENAME(m.name) + N';'
                FROM sys.database_role_members AS rm
                JOIN sys.database_principals AS r ON r.principal_id = rm.role_principal_id
                JOIN sys.database_principals AS m ON m.principal_id = rm.member_principal_id
                WHERE r.name IN (N'clis_access_app', N'clis_access_cleanup');
                EXEC sys.sp_executesql @sql;
                """);
            migrationBuilder.Sql("DROP ROLE IF EXISTS [clis_access_app];");
            migrationBuilder.Sql("DROP ROLE IF EXISTS [clis_access_cleanup];");

            migrationBuilder.DropTable(
                name: "SessionRecord",
                schema: "access");

            migrationBuilder.DropTable(
                name: "SignInTransaction",
                schema: "access");

            migrationBuilder.DropSchema(
                name: "access");
        }
    }
}
