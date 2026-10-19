using Clis.Application.Access;

namespace Clis.Application.Tests;

public sealed class AccessDigestTests
{
    [Fact]
    public void Lowercase_sha256_hex_is_valid() =>
        Assert.True(AccessDigest.IsValid(new string('a', 32) + new string('0', 32)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    public void Missing_or_short_values_are_invalid(string? value) => Assert.False(AccessDigest.IsValid(value));

    [Fact]
    public void Uppercase_non_hex_and_overlong_values_are_invalid()
    {
        Assert.False(AccessDigest.IsValid(new string('A', 64)));
        Assert.False(AccessDigest.IsValid(new string('g', 64)));
        Assert.False(AccessDigest.IsValid(new string('a', 65)));
        Assert.False(AccessDigest.IsValid(new string('a', 63) + "/"));
    }

    [Fact]
    public void Lifetimes_match_the_spec() =>
        Assert.Equal((TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)),
            (AccessLifetimes.Transaction, AccessLifetimes.Session));
}
