using System.Security.Claims;
using Condomix.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Condomix.Api.Auth;

public static class Access
{
    public const string Staff = nameof(Staff), Admin = nameof(Admin), Owner = nameof(Owner);
    public const string CompanyClaim = "company_id", PersonClaim = "person_id";

    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static Guid PersonId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(PersonClaim)!);
}

public class ClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(Access.CompanyClaim, user.CompanyId.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));
        if (user.PersonId is { } person) identity.AddClaim(new Claim(Access.PersonClaim, person.ToString()));
        return identity;
    }
}
