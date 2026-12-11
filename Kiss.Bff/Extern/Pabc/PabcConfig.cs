namespace Kiss.Bff.Extern.Pabc
{
    /// <summary>
    /// Hardcoded PABC application constants.
    /// </summary>
    public static class PabcConfig
    {
        public const string ApplicationName = "kiss";

        /// <summary>
        /// Claim type in which the original functional roles (from the identity provider) are kept,
        /// after the role claims have been replaced by the PABC application roles. On later calls PABC must
        /// receive the functional roles, not the KISS roles.
        /// </summary>
        public const string FunctionalRoleClaimType = "KISS:FunctionalRole";
        public const string KlantContactMedewerkerZaaktypeFilterRole = "klantcontactmedewerker-zaaktype-filter";
        public const string BeheerderRole = "Beheerder";
        public const string KennisbankRole = "Kennisbank";

        public const string RedacteurRole = "Redacteur";
        public const string KlantcontactmedewerkerRole = "Klantcontactmedewerker";




    }
}
