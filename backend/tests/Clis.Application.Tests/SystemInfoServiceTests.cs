using Clis.Application.Modules.System;

namespace Clis.Application.Tests;

public sealed class SystemInfoServiceTests
{
    [Fact]
    public void Query_returns_the_fixed_public_bootstrap_metadata()
    {
        var result = new SystemInfoService().GetInfo();

        Assert.Equal("CLIS API", result.Name);
        Assert.Equal("Cloud Laboratory Information System", result.Product);
        Assert.Equal("ok", result.Status);
    }

    [Fact]
    public void Metadata_is_a_value_without_mutable_properties()
    {
        var service = new SystemInfoService();

        Assert.Equal(service.GetInfo(), service.GetInfo());
        Assert.All(typeof(SystemInformation).GetProperties(), property =>
            Assert.Null(property.SetMethod));
    }

    [Fact]
    public void Application_has_no_runtime_infrastructure_dependency()
    {
        var references = typeof(SystemInfoService).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference =>
            reference.Name is not null &&
            (reference.Name.StartsWith("Clis.Infrastructure", StringComparison.Ordinal) ||
             reference.Name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
             reference.Name.StartsWith("Azure.", StringComparison.Ordinal)));
    }
}
