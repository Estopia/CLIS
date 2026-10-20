using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Clis.Integration.Tests;

public sealed class AccessMigrationTests
{
    [SqlServerFact]
    public async Task Reverting_the_migration_removes_tables_roles_with_members_and_the_schema_and_can_be_reapplied()
    {
        await using var database = await SqlTestDatabase.CreateAsync();
        const string member = "clis_down_probe";
        await database.ExecuteAsync($"CREATE USER [{member}] WITHOUT LOGIN;");
        await database.ExecuteAsync($"ALTER ROLE [clis_access_app] ADD MEMBER [{member}]; ALTER ROLE [clis_access_cleanup] ADD MEMBER [{member}];");

        await using (var context = database.CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("0");
        }

        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM sys.schemas WHERE name = 'access'"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM sys.tables WHERE name IN ('SignInTransaction', 'SessionRecord', 'MembershipGrant', 'MembershipGrantEvent')"));
        Assert.Equal(0, await database.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sys.database_principals WHERE name IN ('clis_access_app', 'clis_access_cleanup') AND type = 'R'"));

        await using (var context = database.CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        Assert.Equal(2, await database.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sys.database_principals WHERE name IN ('clis_access_app', 'clis_access_cleanup') AND type = 'R'"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM sys.database_role_members WHERE member_principal_id = USER_ID('" + member + "')"));
        await database.ExecuteAsync($"DROP USER [{member}];");
    }
}
