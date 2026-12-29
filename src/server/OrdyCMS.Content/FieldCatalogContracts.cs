namespace OrdyCMS.Content.Contracts;

public sealed record FieldSummary(
    Guid PublicId,
    string Code,
    string LatestVersion,
    string? ActiveVersion,
    string ActiveSequence,
    FieldDefinition Latest,
    FieldDefinition? Active);

public sealed record FieldVersion(string Version, DateTime CreatedAt, FieldDefinition Definition);

public sealed record CreateFieldVersionRequest(
    string BaseVersion,
    string ExpectedLatestVersion,
    FieldDefinition Definition);

public sealed record FieldTarget(string Id, int Level, string Name, string Code);

public sealed record StaticFieldItem(Guid PublicId, string Name);

public sealed record FieldUsage(
    Guid ModelPublicId,
    string ModelCode,
    string Version,
    string TypeCode,
    string Label,
    string FieldCode,
    string FieldVersion,
    string OwnerTypeCode,
    string[] Path);
