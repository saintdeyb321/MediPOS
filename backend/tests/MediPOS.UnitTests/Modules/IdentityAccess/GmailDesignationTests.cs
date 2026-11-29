using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;

namespace MediPOS.UnitTests.Modules.IdentityAccess;

public sealed class GmailDesignationTests
{
    [Theory]
    [InlineData(" AUX+turno@GMAIL.COM ", "aux+turno@gmail.com")]
    [InlineData("a.ux@gmail.com", "a.ux@gmail.com")]
    [InlineData("aux@googlemail.com", null)]
    [InlineData("aux@other.test", null)]
    [InlineData("aux@gmail.com.other.test", null)]
    public void NormalizeDoesNotGuessAliases(string input, string? expected) =>
        Assert.Equal(expected, GmailDesignation.Normalize(input));

    [Fact]
    public void ClaimsOnlyTheExactVerifiedEmail()
    {
        Assert.Null(GmailDesignation.ClaimEmail(new("sub", "aux@gmail.com", "Aux", false)));
        Assert.Equal("aux+turno@gmail.com", GmailDesignation.ClaimEmail(new("sub", "AUX+turno@gmail.com", "Aux", true)));
        Assert.Null(GmailDesignation.ClaimEmail(new("", "aux@gmail.com", "Aux", true)));
    }
}
