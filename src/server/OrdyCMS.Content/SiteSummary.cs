namespace OrdyCMS.Content.Contracts;

public sealed record SiteSummary(
    Guid PublicId,
    string Code,
    string Name,
    string LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    string? ActiveName,
    IReadOnlyList<SiteNode> Nodes,
    IReadOnlyList<SiteNode>? ActiveNodes);

public sealed record SiteInstance(
    Guid PublicId,
    string Name,
    string Domain,
    string Version,
    string TypeVersion,
    string? ActiveVersion);
