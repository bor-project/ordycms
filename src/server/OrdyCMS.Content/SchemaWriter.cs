using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed class SchemaWriter : ISchemaWriter, IPageWriter, ISiteWriter, IBlueprintWriter
{
    private readonly IDbContextFactory<ContentDbContext> _factory;
    private readonly ContentOptions _options;
    private readonly BlueprintCompiler _blueprints;

    /// <summary>
    /// ctor
    /// </summary>
    public SchemaWriter(
        IDbContextFactory<ContentDbContext> factory,
        IOptions<ContentOptions> options,
        FieldTypeRegistry registry)
    {
        _factory = factory;
        _options = options.Value;
        _blueprints = new BlueprintCompiler(registry, _options);
    }

    public async Task<ModelSchemaDto> CreateAsync(CreateSchemaRequest request, CancellationToken cancellationToken)
    {
        Require(request is not null, "A schema request is required.");
        SchemaDefinitionDraft.ValidateCode(request.Code, "Model code");
        if (request.Designer?.Blueprint is not null || request.Code.StartsWith(BlueprintCompiler.Prefix, StringComparison.Ordinal))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Создавайте типы через конструктор.");
        }
        if (request.Code.StartsWith(FieldStore.Prefix, StringComparison.Ordinal))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Начало кода ordy_field_ зарезервировано для полей.");
        }
        if (request.Designer?.Page is not null || request.Code.StartsWith(PageSchema.Prefix, StringComparison.Ordinal))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Создавайте страницы в конструкторе страниц.");
        }
        if (request.Designer?.Site is not null || request.Code.StartsWith(SiteSchema.Prefix, StringComparison.Ordinal))
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Создавайте типы сайтов в конструкторе сайтов.");
        }
        WidgetSchema.ValidateCreation(request.Code, request.Designer?.Widget);

        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var version = FirstVersion(request.Code);
        return await StoreAsync(database, version, null, request.Types, request.Designer, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> ReviseAsync(
        Guid publicId,
        CreateSchemaVersionRequest request,
        CancellationToken cancellationToken)
    {
        Require(request is not null, "A schema version request is required.");
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var (version, basis) = await LoadBasisAsync(database, publicId, request.BaseVersion, request.ExpectedLatestVersion, cancellationToken)
            .ConfigureAwait(false);
        var original = basis.Designer;
        if (original?.Blueprint is not null || request.Designer?.Blueprint is not null)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Редактируйте типы через конструктор.");
        }
        if (original?.Page is not null || request.Designer?.Page is not null)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Редактируйте страницы в конструкторе страниц.");
        }
        if (original?.Site is not null || request.Designer?.Site is not null)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Редактируйте типы сайтов в конструкторе сайтов.");
        }
        WidgetSchema.ValidateRevision(original?.Widget, request.Designer?.Widget);
        return await StoreAsync(database, version, basis, request.Types, request.Designer, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> CreatePageAsync(PageDefinition page, CancellationToken token)
    {
        Require(page is not null, "Укажите страницу.");
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var request = await PageSchema.CompileAsync(database, page, null, _options, token).ConfigureAwait(false);
        var version = FirstVersion(request.Code);
        return await StoreAsync(database, version, null, request.Types, request.Designer, token).ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> RevisePageAsync(
        Guid publicId,
        CreatePageVersionRequest request,
        CancellationToken token)
    {
        Require(request?.Page is not null, "Укажите версию страницы.");
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var (version, basis) = await LoadBasisAsync(database, publicId, request.BaseVersion, request.ExpectedLatestVersion, token)
            .ConfigureAwait(false);
        var original = basis.Designer?.Page;
        Require(original is not null, "Выберите самостоятельную страницу.");
        var schema = await PageSchema.CompileAsync(database, request.Page, original, _options, token).ConfigureAwait(false);
        return await StoreAsync(database, version, basis, schema.Types, schema.Designer, token).ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> CreateSiteAsync(SiteDefinition site, CancellationToken token)
    {
        Require(site is not null, "Укажите тип сайта.");
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var request = await SiteSchema.CompileAsync(database, site, null, _options, token).ConfigureAwait(false);
        var version = FirstVersion(request.Code);
        return await StoreAsync(database, version, null, request.Types, request.Designer, token).ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> ReviseSiteAsync(
        Guid publicId,
        CreateSiteVersionRequest request,
        CancellationToken token)
    {
        Require(request?.Site is not null, "Укажите версию типа сайта.");
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var (version, basis) = await LoadBasisAsync(database, publicId, request.BaseVersion, request.ExpectedLatestVersion, token)
            .ConfigureAwait(false);
        var original = basis.Designer?.Site;
        Require(original is not null, "Выберите тип сайта.");
        var schema = await SiteSchema.CompileAsync(database, request.Site, original, _options, token).ConfigureAwait(false);
        return await StoreAsync(database, version, basis, schema.Types, schema.Designer, token).ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> CreateBlueprintAsync(Blueprint blueprint, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var request = await _blueprints.CompileAsync(database, blueprint, null, null, token).ConfigureAwait(false);
        var version = FirstVersion(request.Code);
        return await StoreAsync(database, version, null, request.Types, request.Designer, token).ConfigureAwait(false);
    }

    public async Task<ModelSchemaDto> ReviseBlueprintAsync(
        Guid publicId,
        CreateBlueprintVersionRequest request,
        CancellationToken token)
    {
        Require(request?.Blueprint is not null, "Укажите версию типа.");
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var (version, basis) = await LoadBasisAsync(database, publicId, request.BaseVersion, request.ExpectedLatestVersion, token)
            .ConfigureAwait(false);
        var original = basis.Designer?.Blueprint;
        Require(original is not null, "Выберите тип из конструктора.");
        var schema = await _blueprints.CompileAsync(database, request.Blueprint, original, basis.ModelPublicId, token).ConfigureAwait(false);
        return await StoreAsync(database, version, basis, schema.Types, schema.Designer, token).ConfigureAwait(false);
    }

    private static ModelVersion FirstVersion(string code)
    {
        var model = new ModelDefinition { Code = code };
        return new ModelVersion { ModelDefinition = model };
    }

    private static async Task<(ModelVersion Version, ModelSchemaDto Basis)> LoadBasisAsync(
        ContentDbContext database,
        Guid publicId,
        string source,
        string expected,
        CancellationToken token)
    {
        var models = FieldStore.Schemas(database);
        var (modelId, basisId) = await LockVersionAsync(database, models, publicId, source, expected, token)
            .ConfigureAwait(false);
        var basis = await ContentReader.ReadModelVersionAsync(database, basisId, token).ConfigureAwait(false);
        var version = new ModelVersion { ModelDefinitionId = modelId };
        return (version, basis);
    }

    private async Task<ModelSchemaDto> StoreAsync(
        ContentDbContext database,
        ModelVersion version,
        ModelSchemaDto? basis,
        IReadOnlyList<SchemaTypeInput> inputs,
        Designer? designer,
        CancellationToken token)
    {
        var catalog = await SchemaReader.ReadCatalogAsync(database, _options, token).ConfigureAwait(false);
        var types = SchemaDefinitionDraft.Create(inputs, catalog, _options);
        if (designer is not null)
        {
            var forms = new FormCompiler(designer, types, catalog, _options);
            forms.Compile();
            var previous = basis?.Designer;
            await FieldBindings.ValidateAsync(database, designer, previous, types, token).ConfigureAwait(false);
        }
        database.ModelVersions.Add(version);
        await BuildAsync(database, version, types, basis, token).ConfigureAwait(false);
        if (designer is not null)
        {
            await DesignStore.WriteDesignAsync(database, version.Id, designer, token).ConfigureAwait(false);
        }
        await database.Database.CommitTransactionAsync(token).ConfigureAwait(false);
        return await ContentReader.ReadModelVersionAsync(database, version.Id, token).ConfigureAwait(false);
    }

    internal static async Task<(long ModelId, long BasisId)> LockVersionAsync(
        ContentDbContext database,
        IQueryable<ModelDefinition> models,
        Guid publicId,
        string source,
        string expected,
        CancellationToken cancellationToken)
    {
        var baseVersion = ContentIdentifiers.Positive(source, "baseVersion");
        var expectedLatest = ContentIdentifiers.Positive(expected, "expectedLatestVersion");
        var modelId = await models.Where(model => model.PublicId == publicId)
            .Select(model => (long?)model.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The model does not exist.");
        var command = (FormattableString)$"SELECT pg_advisory_xact_lock({modelId})";
        await database.Database.ExecuteSqlAsync(command, cancellationToken).ConfigureAwait(false);
        var latest = await database.ModelVersions.AsNoTracking().Where(version => version.ModelDefinitionId == modelId)
            .MaxAsync(version => (long?)version.Version, cancellationToken).ConfigureAwait(false) ?? 0;
        if (latest != expectedLatest)
        {
            throw new ContentRequestException(ContentError.Conflict, "The latest model version has changed.");
        }
        var basisId = await database.ModelVersions.AsNoTracking()
            .Where(version => version.ModelDefinitionId == modelId && version.Version == baseVersion)
            .Select(version => (long?)version.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The base model version does not exist.");
        return (modelId, basisId);
    }

    private static async Task BuildAsync(ContentDbContext database, ModelVersion version,
        IReadOnlyDictionary<string, SchemaTypeDraft> types, ModelSchemaDto? basis, CancellationToken cancellationToken)
    {
        var basisTypes = basis?.Types.ToDictionary(type => type.Code, StringComparer.Ordinal)
            ?? new Dictionary<string, TypeSchemaDto>(StringComparer.Ordinal);
        var codes = basisTypes.Values.ToDictionary(type => type.Id, type => type.Code, StringComparer.Ordinal);
        var changed = types.Values.Where(type => !basisTypes.TryGetValue(type.Code, out var original)
            || type.Signature() != SchemaDefinitionDraft.Signature(original, codes))
            .Select(type => type.Code).ToHashSet(StringComparer.Ordinal);
        var parents = types.Values.SelectMany(type => type.Dependencies().Select(dependency => new { dependency, type.Code }))
            .ToLookup(edge => edge.dependency, edge => edge.Code, StringComparer.Ordinal);
        var queue = new Queue<string>(changed);
        while (queue.TryDequeue(out var code))
        {
            foreach (var parent in parents[code])
            {
                if (changed.Add(parent))
                {
                    queue.Enqueue(parent);
                }
            }
        }
        var literals = await ReadLiteralReferencesAsync(database,
            basisTypes.Values.Select(type => ContentIdentifiers.Positive(type.Id, "type id")).ToArray(), cancellationToken).ConfigureAwait(false);
        var definitions = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
        foreach (var type in types.Values)
        {
            if (changed.Contains(type.Code))
            {
                var definition = new TypeDefinition { ModelVersion = version, Code = type.Code, ValueKindCode = type.Kind };
                definitions.Add(type.Code, definition);
                database.ModelTypes.Add(new ModelType { ModelVersion = version, TypeDefinition = definition });
            }
            else
            {
                database.ModelTypes.Add(new ModelType
                {
                    ModelVersion = version,
                    TypeDefinitionId = ContentIdentifiers.Positive(basisTypes[type.Code].Id, "type id")
                });
            }
        }
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var typeIds = types.Keys.ToDictionary(code => code, code => definitions.TryGetValue(code, out var definition)
            ? definition.Id : ContentIdentifiers.Positive(basisTypes[code].Id, "type id"), StringComparer.Ordinal);
        foreach (var type in types.Values.Where(type => changed.Contains(type.Code)))
        {
            var typeId = typeIds[type.Code];
            if (type.ItemTypeCode is not null)
            {
                database.ArrayDefinitions.Add(new ArrayDefinition { TypeDefinitionId = typeId, ItemTypeId = typeIds[type.ItemTypeCode] });
            }
            foreach (var rule in type.Rules)
            {
                var reference = Resolve(rule.Argument, literals);
                var constraint = new TypeConstraint
                {
                    TypeDefinitionId = typeId, ConstraintCode = rule.Code, ArgumentValueId = reference.Id
                };
                if (reference.Literal is not null)
                {
                    constraint.ArgumentValue = reference.Literal;
                }
                database.TypeConstraints.Add(constraint);
            }
            foreach (var input in type.Properties)
            {
                var property = new PropertyDefinition
                {
                    OwnerTypeId = typeId, Code = input.Code, ValueTypeId = typeIds[input.ValueTypeCode], IsRequired = input.IsRequired
                };
                database.PropertyDefinitions.Add(property);
                foreach (var rule in input.Rules)
                {
                    var reference = Resolve(rule.Argument, literals);
                    var constraint = new PropertyConstraint
                    {
                        PropertyDefinition = property, ConstraintCode = rule.Code, ArgumentValueId = reference.Id
                    };
                    if (reference.Literal is not null)
                    {
                        constraint.ArgumentValue = reference.Literal;
                    }
                    database.PropertyConstraints.Add(constraint);
                }
            }
            if (type.Enumeration is not null)
            {
                var enumeration = new TypeEnumeration { TypeDefinitionId = typeId };
                database.TypeEnumerations.Add(enumeration);
                for (var index = 0; index < type.Enumeration.Length; index++)
                {
                    var reference = Resolve(type.Enumeration[index], literals);
                    var item = new EnumerationItem { TypeDefinition = enumeration, Position = index, LiteralValueId = reference.Id };
                    if (reference.Literal is not null)
                    {
                        item.LiteralValue = reference.Literal;
                    }
                    database.EnumerationItems.Add(item);
                }
            }
        }
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static LiteralReference Resolve(SchemaLiteralDraft literal, IDictionary<string, LiteralReference> references)
    {
        if (!references.TryGetValue(literal.Key, out var reference))
        {
            reference = new LiteralReference(0, literal.Literal);
            references.Add(literal.Key, reference);
        }
        return reference;
    }

    private static async Task<Dictionary<string, LiteralReference>> ReadLiteralReferencesAsync(
        ContentDbContext database, long[] typeIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, LiteralReference>(StringComparer.Ordinal);
        if (typeIds.Length == 0)
        {
            return result;
        }
        var ids = database.TypeConstraints.AsNoTracking().Where(rule => typeIds.Contains(rule.TypeDefinitionId))
            .Select(rule => rule.ArgumentValueId)
            .Concat(database.PropertyConstraints.AsNoTracking().Where(rule => typeIds.Contains(rule.PropertyDefinition.OwnerTypeId))
                .Select(rule => rule.ArgumentValueId))
            .Concat(database.EnumerationItems.AsNoTracking().Where(item => typeIds.Contains(item.TypeDefinitionId))
                .Select(item => item.LiteralValueId));
        var rows = await database.LiteralValues.AsNoTracking().Where(literal => ids.Contains(literal.Id))
            .OrderBy(literal => literal.Id)
            .Select(literal => new StoredLiteral(literal.Id, literal.ValueKindCode,
                literal.LiteralText == null ? null : literal.LiteralText.Value,
                literal.LiteralInteger == null ? (long?)null : literal.LiteralInteger.Value,
                literal.LiteralDecimal == null ? null : literal.LiteralDecimal.Value.ToString(),
                literal.LiteralBoolean == null ? (bool?)null : literal.LiteralBoolean.Value,
                literal.LiteralTimestamp == null ? (DateTime?)null : literal.LiteralTimestamp.Value,
                literal.LiteralUuid == null ? (Guid?)null : literal.LiteralUuid.Value,
                literal.LiteralBinary == null ? null : literal.LiteralBinary.Value))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
        {
            var key = SchemaDefinitionDraft.LiteralKey(new LiteralDto(row.Kind, row.Kind switch
            {
                "text" => row.Text!,
                "integer" => ContentIdentifiers.Format(row.Integer!.Value),
                "decimal" => row.Decimal!,
                "boolean" => row.Boolean!.Value,
                "timestamp" => row.Timestamp!.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                "uuid" => row.Uuid!.Value.ToString("D"),
                "binary" => Convert.ToBase64String(row.Binary!),
                _ => throw new InvalidOperationException("The stored scalar kind is unsupported.")
            }));
            result.TryAdd(key, new LiteralReference(row.Id, null));
        }
        return result;
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, message);
        }
    }

    private sealed record LiteralReference(long Id, LiteralValue? Literal);
    private sealed record StoredLiteral(long Id, string Kind, string? Text, long? Integer, string? Decimal,
        bool? Boolean, DateTime? Timestamp, Guid? Uuid, byte[]? Binary);
}
