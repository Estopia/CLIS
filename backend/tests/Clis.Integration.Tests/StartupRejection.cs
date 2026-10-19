using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Clis.Integration.Tests;

/// <summary>
/// Asserts that host startup is rejected by options validation. WebApplicationFactory's deferred host reads
/// <c>Services</c> while the entry point may already have failed and disposed the host, so the exception it
/// surfaces can be <see cref="ObjectDisposedException"/> instead of the real failure. The validator's own
/// failure is recorded before disposal and is therefore the authoritative signal.
/// </summary>
internal static class StartupRejection
{
    public static T Expect<T>(WebApplicationFactory<Program> factory) where T : Exception
    {
        var recorder = new FailureRecorder();
        var observed = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => Record(services, recorder)));

        Exception? surfaced = null;
        try
        {
            observed.CreateClient();
        }
        catch (Exception exception)
        {
            surfaced = exception;
        }

        Assert.NotNull(surfaced);
        var validation = Assert.IsType<T>(recorder.Failure);
        Assert.True(
            surfaced is T || surfaced is ObjectDisposedException,
            $"Startup surfaced {surfaced.GetType()} instead of {typeof(T)}.");
        return validation;
    }

    private static void Record(IServiceCollection services, FailureRecorder recorder)
    {
        var original = services.Last(descriptor => descriptor.ServiceType == typeof(IStartupValidator));
        if (original.ImplementationType is null)
        {
            throw new InvalidOperationException("The startup validator registration is not a type registration.");
        }

        services.Remove(original);
        services.Add(ServiceDescriptor.Describe(typeof(IStartupValidator),
            provider => new RecordingValidator(
                (IStartupValidator)ActivatorUtilities.CreateInstance(provider, original.ImplementationType), recorder),
            original.Lifetime));
    }

    private sealed class FailureRecorder
    {
        private Exception? failure;
        public Exception? Failure => Volatile.Read(ref failure);
        public void Record(Exception exception) => Volatile.Write(ref failure, exception);
    }

    private sealed class RecordingValidator(IStartupValidator inner, FailureRecorder recorder) : IStartupValidator
    {
        public void Validate()
        {
            try
            {
                inner.Validate();
            }
            catch (Exception exception)
            {
                recorder.Record(exception);
                throw;
            }
        }
    }
}
