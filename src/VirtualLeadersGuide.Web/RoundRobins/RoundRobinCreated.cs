namespace VirtualLeadersGuide.Web.RoundRobins;

/// <summary>What the create dialog closes with once the Round Robin exists (P7-6, #150; P7-18, #247).</summary>
/// <param name="Id">The new Round Robin's id.</param>
/// <param name="BreaksNotSaved">How many of the Breaks added in the dialog Api refused after the Round Robin was made - normally 0.</param>
public sealed record RoundRobinCreated(Guid Id, int BreaksNotSaved);
