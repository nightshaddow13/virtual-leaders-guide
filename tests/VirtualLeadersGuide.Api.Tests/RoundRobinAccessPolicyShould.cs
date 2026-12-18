using System.Security.Claims;
using VirtualLeadersGuide.Api.Authorization;
using VirtualLeadersGuide.Identity.Contracts;

namespace VirtualLeadersGuide.Api.Tests;

/// <remarks>
/// Unit coverage for <see cref="RoundRobinAccessPolicy"/>'s claim parsing (P7-6, #150; ADR-0082) - no host, no
/// database; <see cref="RoundRobinsResourceShould"/> covers the same rules end to end over
/// <c>/api/roundRobins</c>. Mirrors <see cref="InfoPageAccessPolicyShould"/>.
/// </remarks>
public class RoundRobinAccessPolicyShould
{
    [Fact]
    public void GrantReadAndWriteOnEveryEvent_WhenTheCallerHoldsAnAdminClaim()
    {
        var policy = new RoundRobinAccessPolicy(PrincipalWith(RoleClaimValue.Format(
            new RoleGrantDto { Id = Guid.NewGuid(), RoleId = RoleIds.Admin, RoleName = RoleNames.Admin })));

        Assert.True(policy.IsAdmin);
        Assert.True(policy.CanRead(Guid.NewGuid()));
        Assert.True(policy.CanWrite(Guid.NewGuid()));
    }

    [Fact]
    public void GrantReadAndWriteOnTheAssignedEvent_WhenTheCallerHoldsAScopedDirectorClaim()
    {
        var eventId = Guid.NewGuid();
        var policy = new RoundRobinAccessPolicy(PrincipalWith(RoleClaimValue.Format(
            new RoleGrantDto { Id = Guid.NewGuid(), RoleId = RoleIds.Director, RoleName = RoleNames.Director, EventId = eventId })));

        Assert.False(policy.IsAdmin);
        Assert.True(policy.CanRead(eventId));
        Assert.True(policy.CanWrite(eventId));
        Assert.False(policy.CanRead(Guid.NewGuid()));
        Assert.False(policy.CanWrite(Guid.NewGuid()));
    }

    [Fact]
    public void GrantNothing_WhenADirectorClaimCarriesNoEventScope()
    {
        var policy = new RoundRobinAccessPolicy(PrincipalWith(RoleNames.Director));

        Assert.False(policy.IsAdmin);
        Assert.Empty(policy.AssignedEventIds);
        Assert.False(policy.CanRead(Guid.NewGuid()));
        Assert.False(policy.CanWrite(Guid.NewGuid()));
    }

    [Fact]
    public void GrantNothing_WhenTheCallerHoldsNoRoleClaims()
    {
        var policy = new RoundRobinAccessPolicy(PrincipalWith());

        Assert.False(policy.IsAdmin);
        Assert.Empty(policy.AssignedEventIds);
        Assert.False(policy.CanRead(Guid.NewGuid()));
        Assert.False(policy.CanWrite(Guid.NewGuid()));
    }

    private static ClaimsPrincipal PrincipalWith(params string[] roleClaims)
    {
        var identity = new ClaimsIdentity(roleClaims.Select(value => new Claim(ClaimTypes.Role, value)));
        return new ClaimsPrincipal(identity);
    }
}
