using System.Security.Claims;
using Storefront.Api.Infrastructure;
using Xunit;

namespace Storefront.Api.Tests.Unit;

/// <summary>
/// The audit columns' view of a token. Every caller is <c>[Authorize]</c>, so the
/// fallbacks are unreachable through HTTP and only a direct test can pin them.
/// </summary>
public class ClaimsPrincipalExtensionsTests
{
    [Fact]
    public void ASignedInAdmin_IsRecordedByIdAndName()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "42"), new Claim(ClaimTypes.Name, "gerente")],
            authenticationType: "Bearer"));

        Assert.Equal(42, user.UserId());
        Assert.Equal("gerente", user.UserName());
    }

    [Fact]
    public void AnAnonymousPrincipal_IsRecordedAsUnknownUserZero()
    {
        var nobody = new ClaimsPrincipal();

        Assert.Equal(0, nobody.UserId());
        Assert.Equal("unknown", nobody.UserName());
    }

    [Fact]
    public void ASubjectThatIsNotANumber_IsNotMistakenForAUser()
    {
        // A token minted elsewhere with a GUID subject must not crash the write;
        // it lands on id 0, which no seeded or created user ever has.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "8d0c6a2e-0000-0000-0000-000000000000")],
            authenticationType: "Bearer"));

        Assert.Equal(0, user.UserId());
        Assert.Equal("unknown", user.UserName());
    }
}
