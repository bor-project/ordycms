using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal sealed class SchemaReader : ISchemaReader
{
    private readonly IDbContextFactory<ContentDbContext> _factory;
    private readonly IContentReader _content;
    private readonly ContentOptions _options;

    /// <summary>
    /// ctor
    /// </summary>
    public SchemaReader(IDbContextFactory<ContentDbContext> factory, IContentReader content, IOptions<ContentOptions> options)
    {
        _factory = factory;
        _content = content;
        _options = options.Value;
    }

    public async Task<SchemaCatalogDto> GetCatalogAsync(CancellationToken cancellationToken)
    {
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return await ReadCatalogAsync(database, _options, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ModelSummaryDto> GetModelAsync(Guid publicId, CancellationToken cancellationToken)
    {
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var model = await database.ModelDefinitions.AsNoTracking().Where(model => model.PublicId == publicId)
            .Select(model => new
            {
                model.Id, model.PublicId, model.Code,
                LatestVersion = model.ModelVersions.Select(version => (long?)version.Version).Max(),
                ActiveVersion = model.ModelActivations.OrderByDescending(activation => activation.Sequence)
                    .Select(activation => activation.ModelVersion == null ? (long?)null : activation.ModelVersion.Version)
                    .FirstOrDefault(),
                ActiveSequence = model.ModelActivations.Select(activation => (long?)activation.Sequence).Max() ?? 0L
            }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The model does not exist.");
        return new ModelSummaryDto(ContentIdentifiers.Format(model.Id), model.PublicId, model.Code,
            Format(model.LatestVersion), Format(model.ActiveVersion), ContentIdentifiers.Format(model.ActiveSequence));
    }

    public async Task<ModelSchemaDto> GetVersionAsync(Guid publicId, string version, CancellationToken cancellationToken)
    {
        var number = ContentIdentifiers.Positive(version, nameof(version));
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = await database.ModelVersions.AsNoTracking()
            .Where(version => version.ModelDefinition.PublicId == publicId && version.Version == number)
            .Select(version => (long?)version.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The model version does not exist.");
        return await _content.GetModelVersionAsync(ContentIdentifiers.Format(id), cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<SchemaCatalogDto> ReadCatalogAsync(
        ContentDbContext database, ContentOptions options, CancellationToken cancellationToken)
    {
        var kinds = await database.ValueKinds.AsNoTracking().OrderBy(kind => kind.Code)
            .Select(kind => new SchemaKindDto(kind.Code, kind.IsScalar))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var constraints = await database.ConstraintDefinitions.AsNoTracking().OrderBy(rule => rule.Code)
            .Select(rule => new { rule.Code, rule.ArgumentKindCode })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var applicability = await database.ConstraintApplicabilities.AsNoTracking()
            .OrderBy(rule => rule.ValueKindCode).Select(rule => new { rule.ConstraintCode, rule.ValueKindCode })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var targets = applicability.ToLookup(rule => rule.ConstraintCode, rule => rule.ValueKindCode);
        return new SchemaCatalogDto(kinds, constraints.Select(rule => new SchemaConstraintDefinitionDto(
            rule.Code, rule.ArgumentKindCode, targets[rule.Code].ToArray())).ToArray(),
            new SchemaLimitsDto(options.MaxSchemaTypes, options.MaxSchemaProperties, options.MaxSchemaEnumValues,
                options.MaxSchemaElements, options.MaxSchemaPatternLength, 128));
    }

    private static string? Format(long? value) => value is null ? null : ContentIdentifiers.Format(value.Value);
}
