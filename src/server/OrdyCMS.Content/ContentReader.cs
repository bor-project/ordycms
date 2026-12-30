using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed class ContentReader : IContentReader
{
    private readonly IDbContextFactory<ContentDbContext> _databaseFactory;
    private readonly ContentOptions _options;

    /// <summary>
    /// ctor
    /// </summary>
    public ContentReader(IDbContextFactory<ContentDbContext> databaseFactory, IOptions<ContentOptions> options)
    {
        _databaseFactory = databaseFactory;
        _options = options.Value;
    }

    public async Task<ContentPage<ModelSummaryDto>> ListModelsAsync(string? after, int limit, CancellationToken cancellationToken)
    {
        ValidateLimit(limit);
        var cursor = after is null ? 0L : ContentIdentifiers.NonNegative(after, nameof(after));
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var widgets = WidgetReader.Models(database).Select(model => model.Id);
        var pages = PageReader.Models(database).Select(model => model.Id);
        var sites = SiteReader.Models(database).Select(model => model.Id);
        var rows = await FieldStore.Schemas(database)
            .Where(model => model.Id > cursor && !widgets.Contains(model.Id) && !pages.Contains(model.Id) && !sites.Contains(model.Id))
            .OrderBy(model => model.Id)
            .Take(limit + 1)
            .Select(model => new
            {
                model.Id,
                model.PublicId,
                model.Code,
                LatestVersion = model.ModelVersions.Select(version => (long?)version.Version).Max(),
                ActiveVersion = model.ModelActivations.OrderByDescending(activation => activation.Sequence)
                    .Select(activation => activation.ModelVersion == null ? (long?)null : activation.ModelVersion.Version)
                    .FirstOrDefault(),
                ActiveSequence = model.ModelActivations.Select(activation => (long?)activation.Sequence).Max() ?? 0L
            })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var hasMore = rows.Length > limit;
        var visible = hasMore ? rows[..limit] : rows;
        var items = visible.Select(model => new ModelSummaryDto(
            ContentIdentifiers.Format(model.Id), model.PublicId, model.Code,
            FormatNullable(model.LatestVersion), FormatNullable(model.ActiveVersion),
            ContentIdentifiers.Format(model.ActiveSequence))).ToArray();
        return new ContentPage<ModelSummaryDto>(items, hasMore ? ContentIdentifiers.Format(visible[^1].Id) : null);
    }

    public async Task<ContentPage<ModelVersionDto>> ListModelVersionsAsync(
        Guid publicId, string? before, int limit, CancellationToken cancellationToken)
    {
        ValidateLimit(limit);
        var cursor = before is null ? default(long?) : ContentIdentifiers.Positive(before, nameof(before));
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var modelId = await FindModelAsync(database, publicId, cancellationToken).ConfigureAwait(false);
        var rows = await database.ModelVersions.AsNoTracking()
            .Where(version => version.ModelDefinitionId == modelId && (cursor == null || version.Version < cursor))
            .OrderByDescending(version => version.Version)
            .Take(limit + 1)
            .Select(version => new { version.Id, version.Version, version.CreatedAt })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var hasMore = rows.Length > limit;
        var visible = hasMore ? rows[..limit] : rows;
        var items = visible.Select(version => new ModelVersionDto(
            ContentIdentifiers.Format(version.Id), ContentIdentifiers.Format(version.Version), version.CreatedAt)).ToArray();
        return new ContentPage<ModelVersionDto>(items, hasMore ? ContentIdentifiers.Format(visible[^1].Version) : null);
    }

    public async Task<ModelSchemaDto> GetModelVersionAsync(string id, CancellationToken cancellationToken)
    {
        var modelVersionId = ContentIdentifiers.Positive(id, nameof(id));
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await ReadModelVersionAsync(database, modelVersionId, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<ModelSchemaDto> ReadModelVersionAsync(
        ContentDbContext database,
        long modelVersionId,
        CancellationToken cancellationToken)
    {
        var model = await FieldStore.SchemaVersions(database)
            .Where(version => version.Id == modelVersionId)
            .Select(version => new { version.Id, version.Version, version.ModelDefinition.PublicId })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw NotFound("The model version was not found.");
        var ids = new[] { modelVersionId };
        var types = await ReadTypesAsync(database, ids, cancellationToken).ConfigureAwait(false);
        var result = types.GetValueOrDefault(modelVersionId) ?? [];
        var designer = await DesignStore.ReadDesignAsync<Designer>(database, model.Id, cancellationToken).ConfigureAwait(false);
        var version = ContentIdentifiers.Format(model.Version);
        var id = ContentIdentifiers.Format(modelVersionId);
        return new ModelSchemaDto(id, model.PublicId, version, result, designer);
    }

    internal static async Task<Dictionary<long, TypeSchemaDto[]>> ReadTypesAsync(
        ContentDbContext database,
        long[] modelVersionIds,
        CancellationToken cancellationToken)
    {
        var types = await database.ModelTypes.AsNoTracking()
            .Where(binding => modelVersionIds.Contains(binding.ModelVersionId))
            .OrderBy(binding => binding.TypeDefinition.Code)
            .Select(binding => new
            {
                binding.ModelVersionId,
                binding.TypeDefinition.Id,
                binding.TypeDefinition.Code,
                Kind = binding.TypeDefinition.ValueKindCode,
                ItemTypeId = binding.TypeDefinition.ArrayDefinitionTypeDefinition == null
                    ? (long?)null : binding.TypeDefinition.ArrayDefinitionTypeDefinition.ItemTypeId,
                HasEnumeration = binding.TypeDefinition.TypeEnumeration != null
            })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var typeIds = types.Select(type => type.Id).Distinct().ToArray();
        var properties = await database.PropertyDefinitions.AsNoTracking()
            .Where(property => typeIds.Contains(property.OwnerTypeId))
            .OrderBy(property => property.Code)
            .Select(property => new
            {
                property.Id, property.OwnerTypeId, property.Code, property.ValueTypeId, property.IsRequired
            })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var propertyIds = properties.Select(property => property.Id).ToArray();
        var typeConstraints = await database.TypeConstraints.AsNoTracking()
            .Where(constraint => typeIds.Contains(constraint.TypeDefinitionId))
            .OrderBy(constraint => constraint.ConstraintCode)
            .Select(constraint => new ConstraintRow(constraint.TypeDefinitionId, constraint.ConstraintCode, constraint.ArgumentValueId))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var propertyConstraints = await database.PropertyConstraints.AsNoTracking()
            .Where(constraint => propertyIds.Contains(constraint.PropertyDefinitionId))
            .OrderBy(constraint => constraint.ConstraintCode)
            .Select(constraint => new ConstraintRow(constraint.PropertyDefinitionId, constraint.ConstraintCode, constraint.ArgumentValueId))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var enumeration = await database.EnumerationItems.AsNoTracking()
            .Where(item => typeIds.Contains(item.TypeDefinitionId))
            .OrderBy(item => item.Position)
            .Select(item => new { item.TypeDefinitionId, item.LiteralValueId })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var literalIds = typeConstraints.Select(constraint => constraint.ArgumentId)
            .Concat(propertyConstraints.Select(constraint => constraint.ArgumentId))
            .Concat(enumeration.Select(item => item.LiteralValueId))
            .Distinct().ToArray();
        var literals = await ReadLiteralsAsync(database, literalIds, cancellationToken).ConfigureAwait(false);
        var typeRules = typeConstraints.ToLookup(constraint => constraint.OwnerId);
        var propertyRules = propertyConstraints.ToLookup(constraint => constraint.OwnerId);
        var propertiesByOwner = properties.ToLookup(property => property.OwnerTypeId);
        var enumerationByType = enumeration.ToLookup(item => item.TypeDefinitionId);
        var result = types.Select(type =>
        {
            var id = ContentIdentifiers.Format(type.Id);
            var members = propertiesByOwner[type.Id].Select(property =>
            {
                var propertyId = ContentIdentifiers.Format(property.Id);
                var valueTypeId = ContentIdentifiers.Format(property.ValueTypeId);
                var constraints = Constraints(propertyRules[property.Id]);
                return new PropertySchemaDto(propertyId, property.Code, valueTypeId, property.IsRequired, constraints);
            }).ToArray();
            var itemTypeId = FormatNullable(type.ItemTypeId);
            var rules = Constraints(typeRules[type.Id]);
            var enumeration = type.HasEnumeration
                ? enumerationByType[type.Id].Select(item => literals[item.LiteralValueId]).ToArray()
                : null;
            var schema = new TypeSchemaDto(id, type.Code, type.Kind, members, itemTypeId, rules, enumeration);
            return (type.ModelVersionId, Schema: schema);
        });
        return result.GroupBy(item => item.ModelVersionId, item => item.Schema)
            .ToDictionary(group => group.Key, group => group.ToArray());

        ConstraintDto[] Constraints(IEnumerable<ConstraintRow> rows)
        {
            return rows.Select(row => new ConstraintDto(row.Code, literals[row.ArgumentId])).ToArray();
        }
    }

    public async Task<IReadOnlyList<SharedAreaDto>> ListSharedAreasAsync(string id, CancellationToken token)
    {
        var modelId = ContentIdentifiers.Positive(id, nameof(id));
        await using var database = await _databaseFactory.CreateDbContextAsync(token).ConfigureAwait(false);
        var rows = await database.RevisionLayouts.AsNoTracking()
            .Where(layout => layout.SharedType != null && layout.ContentRevision.ContentItem.ContentRemoval == null && layout.ContentRevision.ModelVersionId == modelId)
            .OrderBy(layout => layout.Name).ThenByDescending(layout => layout.ContentRevision.Version)
            .Select(layout => new
            {
                layout.Name,
                layout.SharedType,
                layout.ContentRevision.ContentItem.PublicId,
                layout.ContentRevision.Version,
                layout.ContentRevisionId,
                Active = layout.ContentRevision.ContentItem.ContentActivations.OrderByDescending(entry => entry.Sequence)
                    .Select(entry => entry.ContentRevisionId).FirstOrDefault()
            }).ToArrayAsync(token).ConfigureAwait(false);
        return rows.Select(row =>
        {
            var version = ContentIdentifiers.Format(row.Version);
            var active = row.Active == row.ContentRevisionId;
            return new SharedAreaDto(row.PublicId, version, row.Name!, row.SharedType!, active);
        }).ToArray();
    }

    public async Task<ContentPage<ContentItemDto>> ListItemsAsync(
        string? after,
        int limit,
        CancellationToken cancellationToken,
        bool sitesOnly = false)
    {
        ValidateLimit(limit);
        var cursor = after is null ? 0L : ContentIdentifiers.NonNegative(after, nameof(after));
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var count = limit + 1;
        var scope = database.ContentItems.AsNoTracking().Where(item => item.ContentRemoval == null && item.Id > cursor);
        if (sitesOnly)
        {
            scope = scope.Where(item => item.ContentRevisions.Any(row =>
                row.ModelVersion.ModelDefinition.Code.StartsWith("ordy_type_site_") ||
                row.ModelVersion.ModelDefinition.Code.StartsWith(SiteSchema.Prefix)));
        }
        var query = scope.OrderBy(item => item.Id).Take(count);
        var rows = await ItemRows(query).ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var visible = rows.Length > limit ? rows[..limit] : rows;
        var items = visible.Select(ToItemDto).ToArray();
        var next = rows.Length > limit ? ContentIdentifiers.Format(visible[^1].Id) : null;
        return new ContentPage<ContentItemDto>(items, next);
    }

    public async Task<ContentItemDto> GetItemAsync(Guid publicId, CancellationToken cancellationToken)
    {
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var query = database.ContentItems.AsNoTracking().Where(item => item.ContentRemoval == null && item.PublicId == publicId);
        var item = await ItemRows(query).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw NotFound("The content item was not found.");
        return ToItemDto(item);
    }

    internal static IQueryable<ItemRow> ItemRows(IQueryable<ContentItem> items) =>
        items.Select(item => new ItemRow
        {
            Id = item.Id,
            PublicId = item.PublicId,
            Latest = item.ContentRevisions.OrderByDescending(revision => revision.Version)
                .Select(revision => new Heading
                {
                    Version = revision.Version,
                    TypeVersion = revision.ModelVersion.Version,
                    SiteName = (revision.ModelVersion.ModelDefinition.Code.StartsWith(SiteSchema.Prefix) || revision.ModelVersion.ModelDefinition.Code.StartsWith("ordy_type_site_"))
                        ? revision.ContentRoot!.RootValue.ObjectMemberObjectValues
                            .Where(member => member.PropertyDefinition.Code == "site_name")
                            .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault()
                        : null,
                    Domain = (revision.ModelVersion.ModelDefinition.Code.StartsWith(SiteSchema.Prefix) || revision.ModelVersion.ModelDefinition.Code.StartsWith("ordy_type_site_"))
                        ? revision.ContentRoot!.RootValue.ObjectMemberObjectValues
                            .Where(member => member.PropertyDefinition.Code == "domain")
                            .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value).FirstOrDefault()
                        : null,
                    IsStatic = revision.StaticInstance != null,
                    SharedType = revision.RevisionLayout!.SharedType,
                    Name = revision.RevisionLayout.Name ?? revision.ContentRoot!.RootValue.ObjectMemberObjectValues
                        .Where(member => (member.PropertyDefinition.Code == "title" || member.PropertyDefinition.Code == "name")
                            && member.MemberValue.LiteralValue!.LiteralText != null
                            && member.MemberValue.LiteralValue.LiteralText.Value.Trim() != "")
                        .OrderByDescending(member => member.PropertyDefinition.Code == "title")
                        .Select(member => member.MemberValue.LiteralValue!.LiteralText!.Value.Trim().Substring(0, 160))
                        .FirstOrDefault()
                }).FirstOrDefault(),
            ActiveVersion = item.ContentActivations.OrderByDescending(activation => activation.Sequence)
                .Select(activation => activation.ContentRevision == null ? (long?)null : activation.ContentRevision.Version)
                .FirstOrDefault(),
            ActiveSequence = item.ContentActivations.Select(activation => (long?)activation.Sequence).Max() ?? 0L
        });

    private static ContentItemDto ToItemDto(ItemRow item)
    {
        var id = ContentIdentifiers.Format(item.Id);
        var version = FormatNullable(item.Latest?.Version);
        var active = FormatNullable(item.ActiveVersion);
        var sequence = ContentIdentifiers.Format(item.ActiveSequence);
        var name = item.Latest?.Name;
        var shared = item.Latest?.SharedType;
        var siteName = item.Latest?.SiteName;
        var domain = item.Latest?.Domain;
        var isStatic = item.Latest?.IsStatic == true;
        return new ContentItemDto(id, item.PublicId, version, active, sequence, name, shared, siteName, domain, isStatic);
    }

    internal sealed record Heading
    {
        public long Version { get; init; }
        public string? Name { get; init; }
        public string? SharedType { get; init; }
        public string? SiteName { get; init; }
        public string? Domain { get; init; }
        public bool IsStatic { get; init; }
        public long TypeVersion { get; init; }
    }

    internal sealed record ItemRow
    {
        public long Id { get; init; }
        public Guid PublicId { get; init; }
        public Heading? Latest { get; init; }
        public long? ActiveVersion { get; init; }
        public long ActiveSequence { get; init; }
    }

    public async Task<ContentPage<ContentRevisionDto>> ListRevisionsAsync(
        Guid publicId, string? before, int limit, CancellationToken cancellationToken)
    {
        ValidateLimit(limit);
        var cursor = before is null ? default(long?) : ContentIdentifiers.Positive(before, nameof(before));
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var itemId = await FindItemAsync(database, publicId, cancellationToken).ConfigureAwait(false);
        var rows = await RevisionRows(database.ContentRevisions.AsNoTracking()
                .Where(revision => revision.ContentItemId == itemId && (cursor == null || revision.Version < cursor))
                .OrderByDescending(revision => revision.Version).Take(limit + 1))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var hasMore = rows.Length > limit;
        var visible = hasMore ? rows[..limit] : rows;
        return new ContentPage<ContentRevisionDto>(visible.Select(ToRevisionDto).ToArray(),
            hasMore ? ContentIdentifiers.Format(visible[^1].Version) : null);
    }

    public async Task<ContentRevisionDto> GetRevisionAsync(Guid publicId, string version, CancellationToken cancellationToken)
    {
        var number = ContentIdentifiers.Positive(version, nameof(version));
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var row = await RevisionRows(database.ContentRevisions.AsNoTracking()
                .Where(revision => revision.ContentItem.ContentRemoval == null && revision.ContentItem.PublicId == publicId && revision.Version == number))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw NotFound("The content revision was not found.");
        var layout = await DesignStore.ReadLayoutAsync<LayoutDto>(database, row.Id, cancellationToken).ConfigureAwait(false);
        return ToRevisionDto(row) with { Layout = layout };
    }

    public async Task<IReadOnlyList<ContentValueDto>> GetValuesAsync(
        Guid publicId, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        if (ids is null || ids.Count == 0 || ids.Count > _options.MaxValuesPerBatch)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                $"A value batch must contain between 1 and {_options.MaxValuesPerBatch} identifiers.");
        }
        var valueIds = ids.Select(id => ContentIdentifiers.Positive(id, nameof(ids))).ToArray();
        if (valueIds.Distinct().Count() != valueIds.Length)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Value identifiers must be distinct.");
        }
        await using var database = await _databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var itemId = await FindItemAsync(database, publicId, cancellationToken).ConfigureAwait(false);
        var values = await database.DataValues.AsNoTracking()
            .Where(value => valueIds.Contains(value.Id) && value.ContentRevision.ContentItemId == itemId)
            .Select(value => new
            {
                value.Id,
                value.TypeDefinitionId,
                value.LiteralValueId,
                InstanceId = (Guid?)value.InstanceReference!.TargetContentItem.PublicId
            })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        if (values.Length != valueIds.Length)
        {
            throw NotFound("One or more content values were not found.");
        }
        var members = await database.ObjectMembers.AsNoTracking()
            .Where(member => valueIds.Contains(member.ObjectValueId))
            .OrderBy(member => member.PropertyDefinition.Code)
            .Select(member => new
            {
                member.ObjectValueId, member.PropertyDefinitionId, member.PropertyDefinition.Code, member.MemberValueId
            })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var items = await database.ArrayItems.AsNoTracking()
            .Where(item => valueIds.Contains(item.ArrayValueId))
            .OrderBy(item => item.Position)
            .Select(item => new { item.ArrayValueId, item.Position, item.ItemValueId })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var literalIds = values.Where(value => value.LiteralValueId.HasValue)
            .Select(value => value.LiteralValueId!.Value).Distinct().ToArray();
        var literals = await ReadLiteralsAsync(database, literalIds, cancellationToken).ConfigureAwait(false);
        var targets = values.Where(value => value.InstanceId.HasValue)
            .Select(value => value.InstanceId!.Value).Distinct().ToArray();
        var instances = await StaticInstanceReader.ResolveAsync(database, targets, cancellationToken).ConfigureAwait(false);
        var membersByOwner = members.ToLookup(member => member.ObjectValueId);
        var itemsByOwner = items.ToLookup(item => item.ArrayValueId);
        var results = values.ToDictionary(value => value.Id, value =>
        {
            var id = ContentIdentifiers.Format(value.Id);
            var type = ContentIdentifiers.Format(value.TypeDefinitionId);
            var literal = value.LiteralValueId is { } literalId ? literals[literalId] : null;
            var properties = membersByOwner[value.Id].Select(member =>
            {
                var propertyId = ContentIdentifiers.Format(member.PropertyDefinitionId);
                var childId = ContentIdentifiers.Format(member.MemberValueId);
                return new ObjectMemberDto(propertyId, member.Code, childId);
            }).ToArray();
            var children = itemsByOwner[value.Id].Select(item =>
            {
                var childId = ContentIdentifiers.Format(item.ItemValueId);
                return new ArrayItemDto(item.Position, childId);
            }).ToArray();
            var target = value.InstanceId is { } instanceId ? instances.GetValueOrDefault(instanceId) : null;
            return new ContentValueDto(id, type, literal, properties, children, value.InstanceId, target);
        });
        return valueIds.Select(id => results[id]).ToArray();
    }

    private void ValidateLimit(int limit)
    {
        if (limit < 1 || limit > _options.MaxPageSize || limit == int.MaxValue)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                $"The page limit must be between 1 and {_options.MaxPageSize}.");
        }
    }

    private static async Task<long> FindModelAsync(ContentDbContext database, Guid publicId, CancellationToken cancellationToken)
    {
        return await FieldStore.Schemas(database).Where(model => model.PublicId == publicId)
            .Select(model => (long?)model.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw NotFound("The model was not found.");
    }

    private static async Task<long> FindItemAsync(ContentDbContext database, Guid publicId, CancellationToken cancellationToken)
    {
        return await database.ContentItems.AsNoTracking().Where(item => item.ContentRemoval == null && item.PublicId == publicId)
            .Select(item => (long?)item.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw NotFound("The content item was not found.");
    }

    private static IQueryable<RevisionRow> RevisionRows(IQueryable<ContentRevision> revisions)
    {
        return revisions.Select(revision => new RevisionRow(revision.Id, revision.ContentItem.PublicId, revision.Version,
            revision.ModelVersionId, revision.TypeDefinitionId, revision.ContentRoot!.RootValueId, revision.CreatedAt, revision.StaticInstance != null));
    }

    private static ContentRevisionDto ToRevisionDto(RevisionRow revision)
    {
        var id = ContentIdentifiers.Format(revision.Id);
        var version = ContentIdentifiers.Format(revision.Version);
        var model = ContentIdentifiers.Format(revision.ModelVersionId);
        var type = ContentIdentifiers.Format(revision.TypeDefinitionId);
        var root = ContentIdentifiers.Format(revision.RootValueId);
        return new ContentRevisionDto(id, revision.PublicId, version, model, type, root, revision.CreatedAt,
            IsStatic: revision.IsStatic);
    }

    private static async Task<IReadOnlyDictionary<long, LiteralDto>> ReadLiteralsAsync(
        ContentDbContext database, long[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return new Dictionary<long, LiteralDto>();
        }
        var rows = await database.LiteralValues.AsNoTracking().Where(literal => ids.Contains(literal.Id))
            .Select(literal => new LiteralPayload(literal.Id, literal.ValueKindCode,
                literal.LiteralText == null ? null : literal.LiteralText.Value,
                literal.LiteralInteger == null ? (long?)null : literal.LiteralInteger.Value,
                literal.LiteralDecimal == null ? null : literal.LiteralDecimal.Value.ToString(),
                literal.LiteralBoolean == null ? (bool?)null : literal.LiteralBoolean.Value,
                literal.LiteralTimestamp == null ? (DateTime?)null : literal.LiteralTimestamp.Value,
                literal.LiteralUuid == null ? (Guid?)null : literal.LiteralUuid.Value,
                literal.LiteralBinary == null ? null : literal.LiteralBinary.Value))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(literal => literal.Id, ToLiteralDto);
    }

    private static LiteralDto ToLiteralDto(LiteralPayload literal)
    {
        return new LiteralDto(literal.Kind, GetValue());

        object GetValue() => literal.Kind switch
        {
            "text" => literal.Text ?? throw InvalidLiteral(),
            "integer" => ContentIdentifiers.Format(literal.Integer ?? throw InvalidLiteral()),
            "decimal" => literal.Decimal ?? throw InvalidLiteral(),
            "boolean" => literal.Boolean ?? throw InvalidLiteral(),
            "timestamp" => (literal.Timestamp ?? throw InvalidLiteral()).ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            "uuid" => (literal.Uuid ?? throw InvalidLiteral()).ToString("D"),
            "binary" => Convert.ToBase64String(literal.Binary ?? throw InvalidLiteral()),
            _ => throw InvalidLiteral()
        };
    }

    private static string? FormatNullable(long? value) => value.HasValue ? ContentIdentifiers.Format(value.Value) : null;

    private static ContentRequestException NotFound(string message) => new(ContentError.NotFound, message);

    private static InvalidOperationException InvalidLiteral() => new("The stored literal has no matching payload.");

    private sealed record ConstraintRow(long OwnerId, string Code, long ArgumentId);

    private sealed record RevisionRow(
        long Id,
        Guid PublicId,
        long Version,
        long ModelVersionId,
        long TypeDefinitionId,
        long RootValueId,
        DateTime CreatedAt,
        bool IsStatic);

    private sealed record LiteralPayload(long Id, string Kind, string? Text, long? Integer, string? Decimal,
        bool? Boolean, DateTime? Timestamp, Guid? Uuid, byte[]? Binary);
}
