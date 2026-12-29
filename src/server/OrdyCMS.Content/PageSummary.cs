namespace OrdyCMS.Content.Contracts;

public sealed record PageSummary(
    Guid PublicId,
    string Code,
    string Name,
    string LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    string? ActiveName,
    IReadOnlyList<PageSlot> Slots,
    IReadOnlyList<PageSlot>? ActiveSlots);
