using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

public interface IFieldWriter
{
    Task<FieldSummary> CreateAsync(FieldDefinition definition, CancellationToken token);
    Task<FieldSummary> ReviseAsync(Guid publicId, CreateFieldVersionRequest request, CancellationToken token);
    Task<FieldSummary> ActivateAsync(Guid publicId, ActivationRequest request, CancellationToken token);
}

internal sealed class FieldWriter : IFieldWriter
{
    private readonly IDbContextFactory<ContentDbContext> _factory;
    private readonly ContentOptions _options;

    /// <summary>
    /// ctor
    /// </summary>
    public FieldWriter(IDbContextFactory<ContentDbContext> factory, IOptions<ContentOptions> options)
    {
        _factory = factory;
        _options = options.Value;
    }

    public async Task<FieldSummary> CreateAsync(FieldDefinition definition, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        await FieldDefinitionValidator.ValidateAsync(database, null, definition, _options, token).ConfigureAwait(false);
        var model = new ModelDefinition { Code = FieldStore.Prefix + definition.Code };
        var version = new ModelVersion { ModelDefinition = model };
        database.ModelVersions.Add(version);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
        await DesignStore.WriteDesignAsync(database, version.Id, definition, token).ConfigureAwait(false);
        var result = await FieldStore.ReadAsync(database, model.PublicId, token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return result.Single();
    }

    public async Task<FieldSummary> ReviseAsync(
        Guid publicId,
        CreateFieldVersionRequest request,
        CancellationToken token)
    {
        if (request?.Definition is null)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Укажите настройки поля.");
        }
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var fields = FieldStore.Fields(database);
        var (modelId, basisId) = await SchemaWriter.LockVersionAsync(database, fields, publicId,
            request.BaseVersion, request.ExpectedLatestVersion, token).ConfigureAwait(false);
        var basis = await DesignStore.ReadDesignAsync<FieldDefinition>(database, basisId, token).ConfigureAwait(false);
        var definition = request.Definition;
        if (definition.Code != basis!.Code || definition.Kind != basis.Kind)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Чтобы изменить код или тип, создайте другое поле.");
        }
        await FieldDefinitionValidator.ValidateAsync(database, publicId, definition, _options, token).ConfigureAwait(false);
        var version = new ModelVersion { ModelDefinitionId = modelId };
        database.ModelVersions.Add(version);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
        await DesignStore.WriteDesignAsync(database, version.Id, definition, token).ConfigureAwait(false);
        var result = await FieldStore.ReadAsync(database, publicId, token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return result.Single();
    }

    public async Task<FieldSummary> ActivateAsync(Guid publicId, ActivationRequest request, CancellationToken token)
    {
        await using var database = await _factory.CreateDbContextAsync(token).ConfigureAwait(false);
        await using var transaction = await database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var fields = FieldStore.Fields(database);
        await ContentWriter.SelectVersionAsync(database, fields, publicId, request, token).ConfigureAwait(false);
        var result = await FieldStore.ReadAsync(database, publicId, token).ConfigureAwait(false);
        await transaction.CommitAsync(token).ConfigureAwait(false);
        return result.Single();
    }
}
