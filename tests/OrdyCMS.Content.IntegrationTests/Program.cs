using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Persistence.Generated.Context;
using OrdyCMS.Content.Persistence.Generated.Entities;

var connectionString = Environment.GetEnvironmentVariable("ORDYCMS_TEST_CONNECTION")
    ?? throw new InvalidOperationException("ORDYCMS_TEST_CONNECTION is required.");

using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
{
    await VerifyScalarDocumentAsync(connectionString, timeout.Token).ConfigureAwait(false);
}

Console.WriteLine("PASS: EF scalar document insert, validation, query and rollback.");

static async Task VerifyScalarDocumentAsync(string connectionString, CancellationToken cancellationToken)
{
    var options = new DbContextOptionsBuilder<ContentDbContext>()
        .UseNpgsql(connectionString)
        .Options;
    var modelId = Guid.NewGuid();
    var typeId = Guid.NewGuid();
    var itemId = Guid.NewGuid();
    var valueId = Guid.NewGuid();
    var literalId = Guid.NewGuid();
    var expectedText = "OrdyCMS scalar document";

    await using (var database = new ContentDbContext(options))
    {
        await using (var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                var model = new ModelVersion
                {
                    Id = modelId,
                    Code = "integration_" + modelId.ToString("N"),
                    Version = 1
                };
                var textType = new TypeDefinition
                {
                    Id = typeId,
                    ModelVersion = model,
                    Code = "text_value",
                    ValueKindCode = "text"
                };
                database.TypeDefinitions.Add(textType);
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                model.IsPublished = true;
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                database.ChangeTracker.Clear();

                var literal = new LiteralValue
                {
                    Id = literalId,
                    ValueKindCode = "text",
                    LiteralText = new LiteralText { Value = expectedText }
                };
                var item = new ContentItem { Id = itemId, TypeDefinitionId = typeId };
                var rootValue = new DataValue
                {
                    Id = valueId,
                    ContentItem = item,
                    TypeDefinitionId = typeId,
                    LiteralValue = literal
                };
                var root = new ContentRoot { ContentItem = item, RootValue = rootValue };
                database.ContentRoots.Add(root);
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken).ConfigureAwait(false);
                database.ChangeTracker.Clear();

                var stored = await database.ContentRoots.AsNoTracking()
                    .Where(candidate => candidate.ContentItemId == itemId)
                    .Select(candidate => new
                    {
                        ItemTypeId = candidate.ContentItem.TypeDefinitionId,
                        ValueTypeId = candidate.RootValue.TypeDefinitionId,
                        ValueOwnerId = candidate.RootValue.ContentItemId,
                        LiteralId = candidate.RootValue.LiteralValueId,
                        Text = candidate.RootValue.LiteralValue!.LiteralText!.Value
                    })
                    .SingleAsync(cancellationToken)
                    .ConfigureAwait(false);

                if (stored.ItemTypeId != typeId || stored.ValueTypeId != typeId || stored.ValueOwnerId != itemId
                    || stored.LiteralId != literalId || stored.Text != expectedText)
                {
                    throw new InvalidOperationException("The stored scalar document does not match the saved graph.");
                }
            }
            finally
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }

        database.ChangeTracker.Clear();
        var modelRemains = await database.ModelVersions.AsNoTracking()
            .AnyAsync(model => model.Id == modelId, cancellationToken)
            .ConfigureAwait(false);
        var itemRemains = await database.ContentItems.AsNoTracking()
            .AnyAsync(item => item.Id == itemId, cancellationToken)
            .ConfigureAwait(false);
        var literalRemains = await database.LiteralValues.AsNoTracking()
            .AnyAsync(literal => literal.Id == literalId, cancellationToken)
            .ConfigureAwait(false);

        if (modelRemains || itemRemains || literalRemains)
        {
            throw new InvalidOperationException("The verification transaction was not rolled back completely.");
        }
    }
}