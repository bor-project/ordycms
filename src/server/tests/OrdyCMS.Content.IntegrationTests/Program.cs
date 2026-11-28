using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

var connectionString = Environment.GetEnvironmentVariable("ORDYCMS_TEST_CONNECTION")
    ?? throw new InvalidOperationException("ORDYCMS_TEST_CONNECTION is required.");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
var types = await CreatePublishedTypesAsync(connectionString, timeout.Token).ConfigureAwait(false);
var typeId = types.TextTypeId;
await VerifyScalarRollbackAsync(connectionString, typeId, types.ModelVersionId, timeout.Token).ConfigureAwait(false);
var first = await VerifyCommittedHistoryAsync(connectionString, typeId, types.ModelVersionId, timeout.Token).ConfigureAwait(false);
await VerifyRejectedRevisionAsync(connectionString, typeId, types.ModelVersionId, first, timeout.Token).ConfigureAwait(false);
await VerifyInvisibleOwnersAsync(connectionString, types, first, timeout.Token).ConfigureAwait(false);
await VersionGraphTests.RunAsync(connectionString, types, first, timeout.Token).ConfigureAwait(false);
await VerifyConcurrentRevisionsAsync(connectionString, typeId, types.ModelVersionId, first, timeout.Token).ConfigureAwait(false);
Console.WriteLine("PASS: EF graph insertion, generated keys, committed history, rollback and concurrent revisions.");

static ContentDbContext CreateDatabase(string connectionString)
{
    var options = new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(connectionString).Options;
    return new ContentDbContext(options);
}

static async Task<TestTypes> CreatePublishedTypesAsync(string connectionString, CancellationToken cancellationToken)
{
    await using var database = CreateDatabase(connectionString);
    await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    var definition = new ModelDefinition { Code = "integration_" + Guid.NewGuid().ToString("N") };
    var model = new ModelVersion { ModelDefinition = definition };
    var type = new TypeDefinition { ModelVersion = model, Code = "text_value", ValueKindCode = "text" };
    var objectType = new TypeDefinition { ModelVersion = model, Code = "object_value", ValueKindCode = "object" };
    var property = new PropertyDefinition { OwnerType = objectType, ValueType = type, Code = "title" };
    var secondProperty = new PropertyDefinition { OwnerType = objectType, ValueType = type, Code = "subtitle" };
    database.PropertyDefinitions.AddRange(property, secondProperty);
    database.ModelTypes.AddRange(
        new ModelType { ModelVersion = model, TypeDefinition = type },
        new ModelType { ModelVersion = model, TypeDefinition = objectType });
    await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    Ensure(model.Id > 0 && type.Id > 0, "Model identities were not generated.");
    return new TestTypes(type.Id, objectType.Id, property.Id, secondProperty.Id, definition.Id, model.Id);
}

static ContentRoot CreateScalarGraph(ContentRevision revision, long typeId, string text)
{
    var literal = new LiteralValue
    {
        ValueKindCode = "text",
        LiteralText = new LiteralText { Value = text }
    };
    var value = new DataValue
    {
        ContentRevision = revision,
        TypeDefinitionId = typeId,
        LiteralValue = literal
    };
    return new ContentRoot { ContentRevision = revision, RootValue = value };
}

static ContentRoot CreateInitialScalarGraph(long typeId, long modelVersionId, string text)
{
    var item = new ContentItem();
    var revision = new ContentRevision { ContentItem = item, TypeDefinitionId = typeId, ModelVersionId = modelVersionId };
    return CreateScalarGraph(revision, typeId, text);
}

static ContentRoot CreateNextScalarGraph(long itemId, long typeId, long modelVersionId, string text)
{
    var revision = new ContentRevision { ContentItemId = itemId, TypeDefinitionId = typeId, ModelVersionId = modelVersionId };
    return CreateScalarGraph(revision, typeId, text);
}

static IQueryable<StoredRevision> ReadRevisions(ContentDbContext database, long itemId)
{
    return database.ContentRoots.AsNoTracking()
        .Where(root => root.ContentRevision.ContentItemId == itemId)
        .OrderBy(root => root.ContentRevision.Version)
        .Select(root => new StoredRevision(
            root.ContentRevision.ContentItemId,
            root.ContentRevision.ContentItem.PublicId,
            root.ContentRevision.Id,
            root.ContentRevision.Version,
            root.Id,
            root.RootValue.Id,
            root.RootValue.LiteralValueId!.Value,
            root.RootValue.LiteralValue!.LiteralText!.Id,
            root.ContentRevision.CreatedTransactionId,
            root.ContentRevision.CreatedAt,
            root.RootValue.LiteralValue!.LiteralText!.Value));
}

static async Task VerifyScalarRollbackAsync(string connectionString, long typeId, long modelVersionId, CancellationToken cancellationToken)
{
    var root = CreateInitialScalarGraph(typeId, modelVersionId, "Rolled back scalar document");
    await using (var database = CreateDatabase(connectionString))
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            database.ContentRoots.Add(root);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken).ConfigureAwait(false);
            var stored = await ReadRevisions(database, root.ContentRevision.ContentItem.Id)
                .SingleAsync(cancellationToken).ConfigureAwait(false);
            VerifyGeneratedGraph(stored, 1, "Rolled back scalar document");
        }
        finally
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    await using var verification = CreateDatabase(connectionString);
    Ensure(!await verification.ContentItems.AsNoTracking()
        .AnyAsync(item => item.Id == root.ContentRevision.ContentItem.Id, cancellationToken).ConfigureAwait(false),
        "The scalar item's rollback did not remove its header.");
    Ensure(!await verification.ContentRevisions.AsNoTracking()
        .AnyAsync(revision => revision.Id == root.ContentRevision.Id, cancellationToken).ConfigureAwait(false),
        "The scalar item's rollback did not remove its revision.");
    Ensure(!await verification.DataValues.AsNoTracking()
        .AnyAsync(value => value.Id == root.RootValue.Id, cancellationToken).ConfigureAwait(false),
        "The scalar item's rollback did not remove its value.");
    Ensure(!await verification.LiteralValues.AsNoTracking()
        .AnyAsync(literal => literal.Id == root.RootValue.LiteralValueId, cancellationToken).ConfigureAwait(false),
        "The scalar item's rollback did not remove its literal.");
    Console.WriteLine("PASS: one SaveChanges inserts the scalar graph and explicit rollback removes it.");
}

static async Task<StoredRevision> VerifyCommittedHistoryAsync(
    string connectionString, long typeId, long modelVersionId, CancellationToken cancellationToken)
{
    var initial = CreateInitialScalarGraph(typeId, modelVersionId, "First committed title");
    await using (var database = CreateDatabase(connectionString))
    {
        database.ContentRoots.Add(initial);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    var itemId = initial.ContentRevision.ContentItem.Id;
    await using var verification = CreateDatabase(connectionString);
    var first = await ReadRevisions(verification, itemId).SingleAsync(cancellationToken).ConfigureAwait(false);
    VerifyGeneratedGraph(first, 1, "First committed title");

    var next = CreateNextScalarGraph(itemId, typeId, modelVersionId, "Second committed title");
    await using (var database = CreateDatabase(connectionString))
    {
        database.ContentRoots.Add(next);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    var stored = await ReadRevisions(verification, itemId).ToArrayAsync(cancellationToken).ConfigureAwait(false);
    Ensure(stored.Length == 2 && stored[0] == first, "The first committed revision changed after the second commit.");
    VerifyGeneratedGraph(stored[1], 2, "Second committed title");
    Ensure(stored[1].PublicId == first.PublicId && stored[1].RevisionId > first.RevisionId
        && stored[1].RootId > first.RootId && stored[1].ValueId > first.ValueId
        && stored[1].LiteralId > first.LiteralId && stored[1].PayloadId > first.PayloadId,
        "The next graph did not retain public identity and receive increasing local keys.");
    var counter = await verification.ContentRevisions.Where(revision => revision.ContentItemId == itemId)
        .MaxAsync(revision => revision.Version, cancellationToken).ConfigureAwait(false);
    Ensure(counter == 2, "The content item did not record its last committed version.");
    Console.WriteLine("PASS: separate commits retain both revisions and generate increasing graph keys.");
    return first;
}

static async Task VerifyRejectedRevisionAsync(
    string connectionString, long typeId, long modelVersionId, StoredRevision first, CancellationToken cancellationToken)
{
    await using (var database = CreateDatabase(connectionString))
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            database.ContentRevisions.Add(new ContentRevision { ContentItemId = first.ItemId, TypeDefinitionId = typeId, ModelVersionId = modelVersionId });
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await ExpectPostgresRejectionAsync(
                () => database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken),
                PostgresErrorCodes.CheckViolation, "An incomplete revision").ConfigureAwait(false);
        }
        finally
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    await using (var database = CreateDatabase(connectionString))
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await ExpectPostgresRejectionAsync(
                () => database.Database.ExecuteSqlAsync(
                    $"UPDATE content.data_value SET literal_value_id = literal_value_id WHERE id = {first.ValueId}",
                    cancellationToken),
                PostgresErrorCodes.CheckViolation, "A sealed scalar reference update").ConfigureAwait(false);
        }
        finally
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    await using var verification = CreateDatabase(connectionString);
    var stored = await ReadRevisions(verification, first.ItemId).ToArrayAsync(cancellationToken).ConfigureAwait(false);
    var counter = await verification.ContentRevisions.Where(revision => revision.ContentItemId == first.ItemId)
        .MaxAsync(revision => revision.Version, cancellationToken).ConfigureAwait(false);
    Ensure(stored.Length == 2 && stored[0] == first && counter == 2,
        "A rejected write changed historical content or consumed a version number.");
    Console.WriteLine("PASS: rejected writes preserve committed content and restore the version counter.");
}

static async Task VerifyConcurrentRevisionsAsync(
    string connectionString, long typeId, long modelVersionId, StoredRevision first, CancellationToken cancellationToken)
{
    await using var firstDatabase = CreateDatabase(connectionString);
    await using var firstTransaction = await firstDatabase.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    var firstGraph = CreateNextScalarGraph(first.ItemId, typeId, modelVersionId, "Concurrent first title");
    firstDatabase.ContentRoots.Add(firstGraph);
    await firstDatabase.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    var firstPid = ((NpgsqlConnection)firstDatabase.Database.GetDbConnection()).ProcessID;

    await using var secondDatabase = CreateDatabase(connectionString);
    await using var secondTransaction = await secondDatabase.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    var secondPid = ((NpgsqlConnection)secondDatabase.Database.GetDbConnection()).ProcessID;
    var secondGraph = CreateNextScalarGraph(first.ItemId, typeId, modelVersionId, "Concurrent second title");
    secondDatabase.ContentRoots.Add(secondGraph);
    var secondWrite = SaveAndCommitAsync(secondDatabase, secondTransaction, cancellationToken);
    var firstReleased = false;
    try
    {
        await VerifyWriterBlockedAsync(connectionString, firstPid, secondPid, secondWrite, cancellationToken).ConfigureAwait(false);
        await VerifyIndependentItemAsync(connectionString, typeId, modelVersionId, cancellationToken).ConfigureAwait(false);
        await firstTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        firstReleased = true;
        await secondWrite.ConfigureAwait(false);
    }
    finally
    {
        if (!firstReleased)
        {
            await firstTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        await secondWrite.ConfigureAwait(false);
    }

    await using var verification = CreateDatabase(connectionString);
    var stored = await ReadRevisions(verification, first.ItemId).ToArrayAsync(cancellationToken).ConfigureAwait(false);
    Ensure(stored.Length == 4 && stored[0] == first, "Concurrent revisions changed existing history.");
    VerifyGeneratedGraph(stored[2], 3, "Concurrent first title");
    VerifyGeneratedGraph(stored[3], 4, "Concurrent second title");
    Ensure(stored[2].RevisionId == firstGraph.ContentRevision.Id && stored[3].RevisionId == secondGraph.ContentRevision.Id
        && stored[3].RevisionId > stored[2].RevisionId,
        "Concurrent writers did not receive distinct increasing revision identities.");
    var counter = await verification.ContentRevisions.Where(revision => revision.ContentItemId == first.ItemId)
        .MaxAsync(revision => revision.Version, cancellationToken).ConfigureAwait(false);
    Ensure(counter == 4, "The last version counter does not include both committed writers.");
    Console.WriteLine("PASS: competing revisions serialize as versions 3 and 4 while an independent item commits.");
}

static async Task VerifyInvisibleOwnersAsync(
    string connectionString, TestTypes types, StoredRevision first, CancellationToken cancellationToken)
{
    await VerifyInvisibleOwnerAsync(connectionString, async (database, token) =>
    {
        var root = CreateInitialScalarGraph(types.TextTypeId, types.ModelVersionId, "Uncommitted revision owner");
        database.ContentRoots.Add(root);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
        var command = new NpgsqlCommand("""
            INSERT INTO content.data_value (content_revision_id, type_definition_id, literal_value_id)
            VALUES (@revision, @type, @literal)
            """);
        command.Parameters.AddWithValue("revision", root.ContentRevision.Id);
        command.Parameters.AddWithValue("type", types.TextTypeId);
        command.Parameters.AddWithValue("literal", first.LiteralId);
        return command;
    }, "A value referencing an uncommitted revision", cancellationToken).ConfigureAwait(false);

    await VerifyInvisibleOwnerAsync(connectionString, async (database, token) =>
    {
        var revision = new ContentRevision { ContentItem = new ContentItem(), TypeDefinitionId = types.ObjectTypeId, ModelVersionId = types.ModelVersionId };
        var value = new DataValue { ContentRevision = revision, TypeDefinitionId = types.ObjectTypeId };
        var root = new ContentRoot { ContentRevision = revision, RootValue = value };
        database.ContentRoots.Add(root);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
        var command = new NpgsqlCommand("""
            INSERT INTO content.object_member (object_value_id, property_definition_id, member_value_id)
            VALUES (@owner, @property, @child)
            """);
        command.Parameters.AddWithValue("owner", value.Id);
        command.Parameters.AddWithValue("property", types.TitlePropertyId);
        command.Parameters.AddWithValue("child", first.ValueId);
        return command;
    }, "An edge referencing an uncommitted object owner", cancellationToken).ConfigureAwait(false);

    await VerifyInvisibleOwnerAsync(connectionString, async (database, token) =>
    {
        var model = new ModelVersion { ModelDefinition = new ModelDefinition { Code = "invisible_" + Guid.NewGuid().ToString("N") } };
        database.ModelVersions.Add(model);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
        var command = new NpgsqlCommand("""
            INSERT INTO content.type_definition (model_version_id, code, value_kind_code)
            VALUES (@model, 'invisible_type', 'text')
            """);
        command.Parameters.AddWithValue("model", model.Id);
        return command;
    }, "A type referencing an uncommitted model", cancellationToken).ConfigureAwait(false);
}

static async Task VerifyInvisibleOwnerAsync(
    string connectionString,
    Func<ContentDbContext, CancellationToken, Task<NpgsqlCommand>> prepareOwner,
    string label,
    CancellationToken cancellationToken)
{
    await using var creator = CreateDatabase(connectionString);
    await using var creatorTransaction = await creator.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    await using var command = await prepareOwner(creator, cancellationToken).ConfigureAwait(false);
    var creatorPid = ((NpgsqlConnection)creator.Database.GetDbConnection()).ProcessID;
    await using var contender = new NpgsqlConnection(connectionString);
    await contender.OpenAsync(cancellationToken).ConfigureAwait(false);
    await using var contenderTransaction = await contender.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    command.Connection = contender;
    command.Transaction = contenderTransaction;
    command.CommandTimeout = 10;
    var write = command.ExecuteNonQueryAsync(cancellationToken);
    var creatorReleased = false;
    try
    {
        var blocked = await WaitForBlockingOrCompletionAsync(
            connectionString, creatorPid, contender.ProcessID, write, cancellationToken).ConfigureAwait(false);
        if (blocked)
        {
            await creatorTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            creatorReleased = true;
        }
        await ExpectPostgresRejectionAsync(() => write, PostgresErrorCodes.ForeignKeyViolation, label).ConfigureAwait(false);
        Ensure(!blocked, label + " waited for a foreign key instead of rejecting the invisible owner immediately.");
    }
    finally
    {
        if (!creatorReleased)
        {
            await creatorTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        await Task.WhenAny(write).ConfigureAwait(false);
        _ = write.Exception;
        await contenderTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
    }
}

static async Task<bool> WaitForBlockingOrCompletionAsync(
    string connectionString, int creatorPid, int contenderPid, Task write, CancellationToken cancellationToken)
{
    await using var observer = new NpgsqlConnection(connectionString);
    await observer.OpenAsync(cancellationToken).ConfigureAwait(false);
    await using var command = new NpgsqlCommand("SELECT @creator = ANY(pg_blocking_pids(@contender))", observer);
    command.Parameters.AddWithValue("creator", creatorPid);
    command.Parameters.AddWithValue("contender", contenderPid);
    var elapsed = Stopwatch.StartNew();
    while (elapsed.Elapsed < TimeSpan.FromSeconds(5))
    {
        if (write.IsCompleted)
        {
            return false;
        }
        var blocked = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (blocked is true)
        {
            return true;
        }
        await Task.Delay(20, cancellationToken).ConfigureAwait(false);
    }
    throw new InvalidOperationException("The invisible-owner probe neither completed nor reached a foreign key wait.");
}

static async Task SaveAndCommitAsync(
    ContentDbContext database, IDbContextTransaction transaction, CancellationToken cancellationToken)
{
    await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
}

static async Task VerifyWriterBlockedAsync(
    string connectionString, int firstPid, int secondPid, Task secondWrite, CancellationToken cancellationToken)
{
    await using var observer = new NpgsqlConnection(connectionString);
    await observer.OpenAsync(cancellationToken).ConfigureAwait(false);
    await using var command = new NpgsqlCommand("SELECT @first = ANY(pg_blocking_pids(@second))", observer);
    command.Parameters.AddWithValue("first", firstPid);
    command.Parameters.AddWithValue("second", secondPid);
    var elapsed = Stopwatch.StartNew();
    while (elapsed.Elapsed < TimeSpan.FromSeconds(10))
    {
        var blocked = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        if (blocked is true)
        {
            return;
        }
        if (secondWrite.IsCompleted)
        {
            await secondWrite.ConfigureAwait(false);
            throw new InvalidOperationException("The second writer committed before the first writer released the content item.");
        }
        await Task.Delay(20, cancellationToken).ConfigureAwait(false);
    }
    throw new InvalidOperationException("The second writer did not wait for the first writer's aggregate lock.");
}

static async Task VerifyIndependentItemAsync(string connectionString, long typeId, long modelVersionId, CancellationToken cancellationToken)
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(10));
    await using var database = CreateDatabase(connectionString);
    var root = CreateInitialScalarGraph(typeId, modelVersionId, "Independent item title");
    database.ContentRoots.Add(root);
    await database.SaveChangesAsync(timeout.Token).ConfigureAwait(false);
    var stored = await ReadRevisions(database, root.ContentRevision.ContentItem.Id)
        .SingleAsync(timeout.Token).ConfigureAwait(false);
    VerifyGeneratedGraph(stored, 1, "Independent item title");
}

static async Task ExpectPostgresRejectionAsync(Func<Task> action, string expectedState, string label)
{
    try
    {
        await action().ConfigureAwait(false);
    }
    catch (PostgresException exception) when (exception.SqlState == expectedState)
    {
        Console.WriteLine($"PASS: {label} was rejected with SQLSTATE {exception.SqlState}.");
        return;
    }
    throw new InvalidOperationException(label + " was accepted.");
}

static void VerifyGeneratedGraph(StoredRevision stored, long version, string text)
{
    Ensure(stored.ItemId > 0 && stored.RevisionId > 0 && stored.RootId > 0 && stored.ValueId > 0
        && stored.LiteralId > 0 && stored.PayloadId > 0 && stored.PublicId != Guid.Empty,
        "The saved graph did not receive all generated identities.");
    Ensure(stored.Version == version && stored.Text == text && stored.CreatedTransactionId > 0 && stored.CreatedAt != default,
        "The saved graph does not match its immutable revision.");
}

static void Ensure(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

internal sealed record StoredRevision(
    long ItemId,
    Guid PublicId,
    long RevisionId,
    long Version,
    long RootId,
    long ValueId,
    long LiteralId,
    long PayloadId,
    long CreatedTransactionId,
    DateTime CreatedAt,
    string Text);

internal sealed record TestTypes(long TextTypeId, long ObjectTypeId, long TitlePropertyId, long SecondPropertyId, long ModelDefinitionId, long ModelVersionId);
