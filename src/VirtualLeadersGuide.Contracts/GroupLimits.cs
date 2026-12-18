namespace VirtualLeadersGuide.Contracts;

/// <summary>Limits on a Group's fields that Api, Web and the database must all agree on (P7-2, #146).</summary>
/// <remarks>
/// Lives in this project, rather than on Api's <c>Group</c> or Web's form model, so the two sides can't drift
/// apart. This project holds shared domain constants; identity-specific ones stay in
/// <c>VirtualLeadersGuide.Identity.Contracts</c>.
/// </remarks>
public static class GroupLimits
{
    /// <summary>The most characters a Group's Name may hold.</summary>
    /// <remarks>Short on purpose: a Name labels one row of a rotation grid, including on a phone.</remarks>
    public const int NameMaxLength = 50;
}
