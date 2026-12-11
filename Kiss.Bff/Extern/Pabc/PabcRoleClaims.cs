using System.Security.Claims;

namespace Kiss.Bff.Extern.Pabc
{
    internal static class PabcRoleClaims
    {
        /// <summary>
        /// Replaces the role claims of the identity provider with the KISS roles from PABC. The original roles
        /// are kept as <see cref="PabcConfig.FunctionalRoleClaimType"/>, so that PABC can later still be queried with the
        /// functional roles of the employee.
        /// </summary>
        internal static void Apply(ClaimsIdentity identity, IReadOnlySet<string> kissRoles, IEnumerable<string> knownKissRoles)
        {
            foreach (var roleClaim in identity.Claims.Where(c => c.Type == identity.RoleClaimType).ToList())
            {
                identity.RemoveClaim(roleClaim);

                if (!identity.HasClaim(PabcConfig.FunctionalRoleClaimType, roleClaim.Value))
                {
                    identity.AddClaim(new Claim(PabcConfig.FunctionalRoleClaimType, roleClaim.Value));
                }
            }

            foreach (var role in knownKissRoles)
            {
                if (kissRoles.Contains(role))
                {
                    identity.AddClaim(new Claim(identity.RoleClaimType, role));
                }
            }
        }
    }
}
