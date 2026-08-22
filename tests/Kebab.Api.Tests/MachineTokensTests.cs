using Kebab.Infrastructure.Auth;

namespace Kebab.Api.Tests;

public sealed class MachineTokensTests
{
    [Fact]
    public void Matching_tokens_are_accepted()
    {
        Assert.True(MachineTokens.Matches("secret-token", "secret-token"));
    }

    [Fact]
    public void A_differing_token_of_the_same_length_is_refused()
    {
        Assert.False(MachineTokens.Matches("secret-token", "secret-tokeX"));
    }

    [Fact]
    public void A_token_of_a_different_length_is_refused()
    {
        Assert.False(MachineTokens.Matches("secret-token", "secret-token-longer"));
        Assert.False(MachineTokens.Matches("secret-token", "short"));
    }

    [Fact]
    public void An_unconfigured_token_never_matches()
    {
        Assert.False(MachineTokens.Matches(null, "anything"));
        Assert.False(MachineTokens.Matches("", "anything"));
        Assert.False(MachineTokens.Matches("", ""));
    }

    [Theory]
    [InlineData("raw-token", "raw-token")]
    [InlineData("Bearer raw-token", "raw-token")]
    [InlineData("bearer raw-token", "raw-token")]
    [InlineData("  Bearer   raw-token  ", "raw-token")]
    public void Presented_extracts_the_bare_token(string header, string expected)
    {
        Assert.Equal(expected, MachineTokens.Presented(header));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Presented_yields_nothing_for_a_blank_header(string? header)
    {
        Assert.Null(MachineTokens.Presented(header));
    }
}
