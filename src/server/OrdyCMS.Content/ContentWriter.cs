using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal sealed partial class ContentWriter : IContentWriter
{
    private readonly IDbContextFactory<ContentDbContext> _factory;
    private readonly ContentOptions _options;
    private readonly IMediaBindings? _media;

    /// <summary>
    /// ctor
    /// </summary>
    public ContentWriter(
        IDbContextFactory<ContentDbContext> factory,
        IOptions<ContentOptions> options,
        IMediaBindings? media = null)
    {
        _factory = factory;
        _options = options.Value;
        _media = media;
    }

    public async Task<ContentRevisionDto> CreateAsync(CreateContentRequest request, CancellationToken cancellationToken)
    {
        Require(request is not null && request.Root is not null, "A content root is required.");
        var modelId = ContentIdentifiers.Positive(request.ModelVersionId, nameof(request.ModelVersionId));
        var typeId = ContentIdentifiers.Positive(request.TypeDefinitionId, nameof(request.TypeDefinitionId));
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (!await FieldStore.SchemaVersions(database).AnyAsync(model => model.Id == modelId, cancellationToken).ConfigureAwait(false))
        {
            throw new ContentRequestException(ContentError.NotFound, "The model version does not exist.");
        }

        var input = await CreateNestedAsync(database, modelId, request.Root, "", cancellationToken).ConfigureAwait(false);
        var result = await SaveNewAsync(database, modelId, typeId, input, request.IsStatic, request.Layout, cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<ContentRevisionDto> ReviseAsync(Guid publicId, CreateRevisionRequest request, CancellationToken cancellationToken)
    {
        Require(request is not null, "A revision request is required.");
        var baseVersion = ContentIdentifiers.Positive(request.BaseVersion, nameof(request.BaseVersion));
        var expectedLatest = ContentIdentifiers.Positive(request.ExpectedLatestVersion, nameof(request.ExpectedLatestVersion));
        var replacements = ContentReplacementTree.Create(request.Changes, _options);
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var itemId = await database.ContentItems.AsNoTracking().Where(item => item.PublicId == publicId)
            .Select(item => (long?)item.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The content item does not exist.");
        await ContentRemovalWriter.LockExistingAsync(database, itemId, cancellationToken).ConfigureAwait(false);
        var latest = await database.ContentRevisions.AsNoTracking().Where(revision => revision.ContentItemId == itemId)
            .MaxAsync(revision => (long?)revision.Version, cancellationToken).ConfigureAwait(false) ?? 0;
        if (latest != expectedLatest)
        {
            throw new ContentRequestException(ContentError.Conflict, "The latest content version has changed.");
        }
        var basis = await database.ContentRoots.AsNoTracking()
            .Where(root => root.ContentRevision.ContentItemId == itemId && root.ContentRevision.Version == baseVersion)
            .Select(root => new RevisionBasis(
                root.ContentRevisionId,
                root.ContentRevision.ModelVersionId,
                root.ContentRevision.TypeDefinitionId,
                root.RootValueId,
                root.ContentRevision.StaticInstance != null))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The base content version does not exist.");
        if (request.Changes.Any(change => HasStatic(change.Value)))
        {
            var resolved = new List<ContentReplacement>();
            foreach (var change in request.Changes)
            {
                var input = await CreateNestedAsync(database, basis.ModelVersionId, change.Value, change.Path, cancellationToken)
                    .ConfigureAwait(false);
                var replacement = change with { Value = input };
                resolved.Add(replacement);
            }
            replacements = ContentReplacementTree.Create(resolved, _options);
        }
        var revision = new ContentRevision { ContentItemId = itemId, ModelVersionId = basis.ModelVersionId, TypeDefinitionId = basis.TypeDefinitionId };
        var builder = new ContentGraphBuilder(database, revision, itemId, _options);
        builder.Bindings.IsStatic = request.IsStatic ?? basis.IsStatic;
        var value = request.Changes.Count == 0
            ? ContentGraphValue.Existing(basis.RootValueId)
            : await builder.ReplaceAsync(basis.RootValueId, replacements, 0, cancellationToken).ConfigureAwait(false);
        var root = AddRoot(database, revision, value);
        var layouts = new LayoutBuilder(database, builder, revision, _options);
        var layout = await layouts.SaveAsync(request.Layout, basis.Id, cancellationToken).ConfigureAwait(false);
        await InstancePublication.ValidateTargetsAsync(database, revision.Id, cancellationToken).ConfigureAwait(false);
        await layouts.Media.BindAsync(database, revision.Id, _media, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        var result = Describe(revision, publicId, root.RootValueId);
        return result with { Layout = layout, IsStatic = builder.Bindings.IsStatic };
    }

    public async Task<ActivationDto> ActivateContentAsync(Guid publicId, ActivationRequest request, CancellationToken cancellationToken)
    {
        Require(request is not null, "An activation request is required.");
        var expected = ContentIdentifiers.NonNegative(request.ExpectedSequence, nameof(request.ExpectedSequence));
        var version = request.Version is null ? default(long?) : ContentIdentifiers.Positive(request.Version, nameof(request.Version));
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var itemId = await database.ContentItems.AsNoTracking().Where(item => item.PublicId == publicId)
            .Select(item => (long?)item.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The content item does not exist.");
        await ContentRemovalWriter.LockExistingAsync(database, itemId, cancellationToken).ConfigureAwait(false);
        var sequence = await database.ContentActivations.AsNoTracking().Where(activation => activation.ContentItemId == itemId)
            .MaxAsync(activation => (long?)activation.Sequence, cancellationToken).ConfigureAwait(false) ?? 0;
        if (sequence != expected)
        {
            throw new ContentRequestException(ContentError.Conflict, "The content selection has changed.");
        }
        var targetId = version is null ? default(long?) : await database.ContentRevisions.AsNoTracking()
            .Where(revision => revision.ContentItemId == itemId && revision.Version == version)
            .Select(revision => (long?)revision.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The content version does not exist.");
        if (targetId.HasValue)
        {
            await SiteValues.RequireAvailableAsync(database, itemId, targetId.Value, cancellationToken).ConfigureAwait(false);
        }
        await InstancePublication.ValidateAsync(database, itemId, targetId, cancellationToken).ConfigureAwait(false);
        if (targetId.HasValue && _media is not null)
        {
            await _media.ValidatePublicationAsync(database, targetId.Value, cancellationToken).ConfigureAwait(false);
        }
        var activation = new ContentActivation { ContentItemId = itemId, ContentRevisionId = targetId };
        database.ContentActivations.Add(activation);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new ActivationDto(ContentIdentifiers.Format(activation.Id), ContentIdentifiers.Format(activation.Sequence),
            version is null ? null : ContentIdentifiers.Format(version.Value), activation.CreatedAt);
    }

    public async Task<ActivationDto> ActivateModelAsync(Guid publicId, ActivationRequest request, CancellationToken cancellationToken)
    {
        await using var database = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var models = FieldStore.Schemas(database);
        var activation = await SelectVersionAsync(database, models, publicId, request, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return activation;
    }

    internal static async Task<ActivationDto> SelectVersionAsync(
        ContentDbContext database,
        IQueryable<ModelDefinition> models,
        Guid publicId,
        ActivationRequest request,
        CancellationToken cancellationToken)
    {
        Require(request is not null, "An activation request is required.");
        var expected = ContentIdentifiers.NonNegative(request.ExpectedSequence, nameof(request.ExpectedSequence));
        var version = request.Version is null ? default(long?) : ContentIdentifiers.Positive(request.Version, nameof(request.Version));
        var modelId = await models.Where(model => model.PublicId == publicId)
            .Select(model => (long?)model.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The model does not exist.");
        await LockAsync(database, modelId, cancellationToken).ConfigureAwait(false);
        var sequence = await database.ModelActivations.AsNoTracking().Where(activation => activation.ModelDefinitionId == modelId)
            .MaxAsync(activation => (long?)activation.Sequence, cancellationToken).ConfigureAwait(false) ?? 0;
        if (sequence != expected)
        {
            throw new ContentRequestException(ContentError.Conflict, "The model selection has changed.");
        }
        var targetId = version is null ? default(long?) : await database.ModelVersions.AsNoTracking()
            .Where(model => model.ModelDefinitionId == modelId && model.Version == version)
            .Select(model => (long?)model.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new ContentRequestException(ContentError.NotFound, "The model version does not exist.");
        var activation = new ModelActivation { ModelDefinitionId = modelId, ModelVersionId = targetId };
        database.ModelActivations.Add(activation);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var id = ContentIdentifiers.Format(activation.Id);
        var number = ContentIdentifiers.Format(activation.Sequence);
        var selected = version is null ? null : ContentIdentifiers.Format(version.Value);
        return new ActivationDto(id, number, selected, activation.CreatedAt);
    }

    private static async Task LockAsync(ContentDbContext database, long key, CancellationToken cancellationToken)
    {
        await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken).ConfigureAwait(false);
    }

    private static ContentRoot AddRoot(ContentDbContext database, ContentRevision revision, ContentGraphValue value)
    {
        var root = new ContentRoot { ContentRevision = revision };
        if (value.Node is not null)
        {
            root.RootValue = value.Node;
        }
        else
        {
            root.RootValueId = value.Id;
        }
        database.ContentRoots.Add(root);
        return root;
    }

    private static ContentRevisionDto Describe(ContentRevision revision, Guid publicId, long rootId)
    {
        return new ContentRevisionDto(ContentIdentifiers.Format(revision.Id), publicId, ContentIdentifiers.Format(revision.Version),
            ContentIdentifiers.Format(revision.ModelVersionId), ContentIdentifiers.Format(revision.TypeDefinitionId),
            ContentIdentifiers.Format(rootId), revision.CreatedAt);
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, message);
        }
    }

    private sealed record RevisionBasis(
        long Id,
        long ModelVersionId,
        long TypeDefinitionId,
        long RootValueId,
        bool IsStatic);
}
