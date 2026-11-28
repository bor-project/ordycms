using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

internal static class VersionGraphTests
{
    internal static async Task RunAsync(string connectionString, TestTypes types, StoredRevision first, CancellationToken cancellationToken)
    {
        await VerifySharingAndSelectionsAsync(connectionString, types, first, cancellationToken).ConfigureAwait(false);
        await VerifySchemaWritersAsync(connectionString, types, cancellationToken).ConfigureAwait(false);
        await VerifyLateInsertsAsync(connectionString, types, first, cancellationToken).ConfigureAwait(false);
        await VerifyWritePolicyAsync(connectionString, first, cancellationToken).ConfigureAwait(false);
    }

    private static ContentDbContext OpenDatabase(string connectionString)
    {
        return new ContentDbContext(new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(connectionString).Options);
    }

    private static ContentRevision Revision(TestTypes types, long itemId = 0)
    {
        return new ContentRevision
        {
            ContentItemId = itemId,
            ContentItem = itemId == 0 ? new ContentItem() : null!,
            ModelVersionId = types.ModelVersionId,
            TypeDefinitionId = types.ObjectTypeId
        };
    }

    private static DataValue TextValue(ContentRevision revision, long textTypeId, string text)
    {
        return new DataValue
        {
            ContentRevision = revision,
            TypeDefinitionId = textTypeId,
            LiteralValue = new LiteralValue { ValueKindCode = "text", LiteralText = new LiteralText { Value = text } }
        };
    }

    private static async Task VerifySharingAndSelectionsAsync(
        string connectionString, TestTypes types, StoredRevision unrelated, CancellationToken cancellationToken)
    {
        var original = Revision(types);
        var parent = new DataValue { ContentRevision = original, TypeDefinitionId = types.ObjectTypeId };
        var firstTitle = TextValue(original, types.TextTypeId, "Original widget");
        var shared = TextValue(original, types.TextTypeId, "Unchanged sibling");
        await using (var database = OpenDatabase(connectionString))
        {
            database.ContentRoots.Add(new ContentRoot { ContentRevision = original, RootValue = parent });
            database.ObjectMembers.AddRange(
                new ObjectMember { ObjectValue = parent, PropertyDefinitionId = types.TitlePropertyId, MemberValue = firstTitle },
                new ObjectMember { ObjectValue = parent, PropertyDefinitionId = types.SecondPropertyId, MemberValue = shared });
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        var itemId = original.ContentItemId;
        await ActivateContentAsync(connectionString, itemId, original.Id, cancellationToken).ConfigureAwait(false);

        var changed = Revision(types, itemId);
        var changedParent = new DataValue { ContentRevision = changed, TypeDefinitionId = types.ObjectTypeId };
        var changedTitle = TextValue(changed, types.TextTypeId, "Changed widget");
        await using (var database = OpenDatabase(connectionString))
        {
            database.ContentRoots.Add(new ContentRoot { ContentRevision = changed, RootValue = changedParent });
            database.ObjectMembers.AddRange(
                new ObjectMember { ObjectValue = changedParent, PropertyDefinitionId = types.TitlePropertyId, MemberValue = changedTitle },
                new ObjectMember { ObjectValue = changedParent, PropertyDefinitionId = types.SecondPropertyId, MemberValueId = shared.Id });
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        await using (var database = OpenDatabase(connectionString))
        {
            Ensure(await CurrentContentAsync(database, itemId, cancellationToken).ConfigureAwait(false) == original.Id,
                "Creating a content version selected it automatically.");
            var reused = await database.ObjectMembers.Where(member => member.ObjectValueId == changedParent.Id
                && member.PropertyDefinitionId == types.SecondPropertyId).Select(member => member.MemberValueId)
                .SingleAsync(cancellationToken).ConfigureAwait(false);
            var added = await database.DataValues.CountAsync(value => value.ContentRevisionId == changed.Id, cancellationToken).ConfigureAwait(false);
            Ensure(reused == shared.Id && added == 2, "The unchanged subtree was copied instead of shared.");
        }
        var restored = Revision(types, itemId);
        await using (var database = OpenDatabase(connectionString))
        {
            database.ContentRoots.Add(new ContentRoot { ContentRevision = restored, RootValueId = parent.Id });
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            Ensure(!await database.DataValues.AnyAsync(value => value.ContentRevisionId == restored.Id, cancellationToken).ConfigureAwait(false),
                "Reusing an earlier root created duplicate values.");
            var oldTitle = await database.LiteralTexts.Where(payload => payload.LiteralValueId == firstTitle.LiteralValueId)
                .Select(payload => payload.Value).SingleAsync(cancellationToken).ConfigureAwait(false);
            Ensure(oldTitle == "Original widget", "A changed widget overwrote the historical graph.");
        }
        await ActivateContentAsync(connectionString, itemId, changed.Id, cancellationToken).ConfigureAwait(false);
        await ActivateContentAsync(connectionString, itemId, original.Id, cancellationToken).ConfigureAwait(false);
        await ActivateContentAsync(connectionString, itemId, null, cancellationToken).ConfigureAwait(false);
        await using (var database = OpenDatabase(connectionString))
        {
            Ensure(await CurrentContentAsync(database, itemId, cancellationToken).ConfigureAwait(false) == null,
                "A null activation did not deselect content.");
            var history = await database.ContentActivations.Where(activation => activation.ContentItemId == itemId)
                .OrderBy(activation => activation.Sequence).Select(activation => activation.Sequence)
                .ToArrayAsync(cancellationToken).ConfigureAwait(false);
            Ensure(history.SequenceEqual(new long[] { 1, 2, 3, 4 }) && restored.Version == 3,
                "Activations changed content version numbers or lost selection history.");
        }
        await using (var database = OpenDatabase(connectionString))
        {
            database.ContentActivations.Add(new ContentActivation { ContentItemId = itemId, ContentRevisionId = unrelated.RevisionId });
            await RejectAsync(() => database.SaveChangesAsync(cancellationToken), "23514", "Foreign content selection").ConfigureAwait(false);
        }
        await VerifyActivationWritersAsync(connectionString, itemId, original.Id, changed.Id, cancellationToken).ConfigureAwait(false);

        await ActivateModelAsync(connectionString, types.ModelDefinitionId, types.ModelVersionId, cancellationToken).ConfigureAwait(false);
        var nextModel = new ModelVersion { ModelDefinitionId = types.ModelDefinitionId };
        await using (var database = OpenDatabase(connectionString))
        {
            AddMembership(database, nextModel, types);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var current = await database.ModelActivations.Where(activation => activation.ModelDefinitionId == types.ModelDefinitionId)
                .OrderByDescending(activation => activation.Sequence).Select(activation => activation.ModelVersionId)
                .FirstAsync(cancellationToken).ConfigureAwait(false);
            Ensure(current == types.ModelVersionId && nextModel.Version == 2, "A new shared schema selected itself or reused a version number.");
            Ensure(!await database.TypeDefinitions.AnyAsync(type => type.ModelVersionId == nextModel.Id, cancellationToken).ConfigureAwait(false),
                "Unchanged schema types were copied instead of shared.");
        }
        await ActivateModelAsync(connectionString, types.ModelDefinitionId, nextModel.Id, cancellationToken).ConfigureAwait(false);
        await ActivateModelAsync(connectionString, types.ModelDefinitionId, types.ModelVersionId, cancellationToken).ConfigureAwait(false);
        await ActivateModelAsync(connectionString, types.ModelDefinitionId, null, cancellationToken).ConfigureAwait(false);
        Console.WriteLine("PASS: path copying reuses siblings and earlier roots; schema and content selection use independent append-only history.");
    }

    private static void AddMembership(ContentDbContext database, ModelVersion model, TestTypes types)
    {
        database.ModelTypes.AddRange(
            new ModelType { ModelVersion = model, TypeDefinitionId = types.TextTypeId },
            new ModelType { ModelVersion = model, TypeDefinitionId = types.ObjectTypeId });
    }

    private static async Task ActivateContentAsync(string connectionString, long itemId, long? revisionId, CancellationToken cancellationToken)
    {
        await using var database = OpenDatabase(connectionString);
        database.ContentActivations.Add(new ContentActivation { ContentItemId = itemId, ContentRevisionId = revisionId });
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ActivateModelAsync(string connectionString, long definitionId, long? versionId, CancellationToken cancellationToken)
    {
        await using var database = OpenDatabase(connectionString);
        database.ModelActivations.Add(new ModelActivation { ModelDefinitionId = definitionId, ModelVersionId = versionId });
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<long?> CurrentContentAsync(ContentDbContext database, long itemId, CancellationToken cancellationToken)
    {
        return database.ContentActivations.Where(activation => activation.ContentItemId == itemId)
            .OrderByDescending(activation => activation.Sequence).Select(activation => activation.ContentRevisionId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static async Task VerifyActivationWritersAsync(
        string connectionString, long itemId, long firstTarget, long secondTarget, CancellationToken cancellationToken)
    {
        await using var first = OpenDatabase(connectionString);
        await using var firstTransaction = await first.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var firstActivation = new ContentActivation { ContentItemId = itemId, ContentRevisionId = firstTarget };
        first.ContentActivations.Add(firstActivation);
        await first.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await using var second = OpenDatabase(connectionString);
        await using var secondTransaction = await second.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var secondActivation = new ContentActivation { ContentItemId = itemId, ContentRevisionId = secondTarget };
        second.ContentActivations.Add(secondActivation);
        var secondWrite = SaveCommitAsync(second, secondTransaction, cancellationToken);
        var released = false;
        try
        {
            await WaitForBlockAsync(connectionString, first, second, secondWrite, cancellationToken).ConfigureAwait(false);
            await firstTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            released = true;
            await secondWrite.ConfigureAwait(false);
        }
        finally
        {
            if (!released)
            {
                await firstTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            await secondWrite.ConfigureAwait(false);
        }
        Ensure(firstActivation.Sequence == 5 && secondActivation.Sequence == 6,
            "Concurrent activations did not receive distinct sequential numbers.");
        await using var rolledBack = OpenDatabase(connectionString);
        await using (var transaction = await rolledBack.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            rolledBack.ContentActivations.Add(new ContentActivation { ContentItemId = itemId, ContentRevisionId = firstTarget });
            await rolledBack.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        await ActivateContentAsync(connectionString, itemId, secondTarget, cancellationToken).ConfigureAwait(false);
        var sequence = await rolledBack.ContentActivations.Where(activation => activation.ContentItemId == itemId)
            .MaxAsync(activation => activation.Sequence, cancellationToken).ConfigureAwait(false);
        Ensure(sequence == 7 && await CurrentContentAsync(rolledBack, itemId, cancellationToken).ConfigureAwait(false) == secondTarget,
            "A rolled-back activation consumed a logical sequence or changed the selected version.");
    }

    private static async Task VerifySchemaWritersAsync(string connectionString, TestTypes types, CancellationToken cancellationToken)
    {
        await using var first = OpenDatabase(connectionString);
        await using var firstTransaction = await first.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var firstVersion = new ModelVersion { ModelDefinitionId = types.ModelDefinitionId };
        AddMembership(first, firstVersion, types);
        await first.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await using var second = OpenDatabase(connectionString);
        await using var secondTransaction = await second.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var secondVersion = new ModelVersion { ModelDefinitionId = types.ModelDefinitionId };
        AddMembership(second, secondVersion, types);
        var secondWrite = SaveCommitAsync(second, secondTransaction, cancellationToken);
        var released = false;
        try
        {
            await WaitForBlockAsync(connectionString, first, second, secondWrite, cancellationToken).ConfigureAwait(false);
            await using (var independent = OpenDatabase(connectionString))
            {
                independent.ModelVersions.Add(new ModelVersion
                {
                    ModelDefinition = new ModelDefinition { Code = "parallel_schema_" + Guid.NewGuid().ToString("N") }
                });
                await independent.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            await firstTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            released = true;
            await secondWrite.ConfigureAwait(false);
        }
        finally
        {
            if (!released)
            {
                await firstTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            await secondWrite.ConfigureAwait(false);
        }
        Ensure(firstVersion.Version == 3 && secondVersion.Version == 4 && secondVersion.Id > firstVersion.Id,
            "Competing schema writers did not receive distinct generated versions and keys.");
        Console.WriteLine("PASS: competing schema and activation writers serialize without blocking an independent schema.");
    }

    private static async Task WaitForBlockAsync(
        string connectionString, ContentDbContext owner, ContentDbContext waiter, Task write, CancellationToken cancellationToken)
    {
        await using var observer = new NpgsqlConnection(connectionString);
        await observer.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT @owner = ANY(pg_blocking_pids(@waiter))", observer);
        command.Parameters.AddWithValue("owner", ((NpgsqlConnection)owner.Database.GetDbConnection()).ProcessID);
        command.Parameters.AddWithValue("waiter", ((NpgsqlConnection)waiter.Database.GetDbConnection()).ProcessID);
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
            {
                return;
            }
            if (write.IsCompleted)
            {
                await write.ConfigureAwait(false);
                throw new InvalidOperationException("The competing writer did not wait for the aggregate lock.");
            }
            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
        }
        throw new InvalidOperationException("The competing writer never reached the aggregate lock.");
    }

    private static async Task SaveCommitAsync(ContentDbContext database, IDbContextTransaction transaction, CancellationToken cancellationToken)
    {
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task VerifyLateInsertsAsync(
        string connectionString, TestTypes types, StoredRevision first, CancellationToken cancellationToken)
    {
        await using (var database = OpenDatabase(connectionString))
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var revision = Revision(types);
                var parent = new DataValue { ContentRevision = revision, TypeDefinitionId = types.ObjectTypeId };
                database.ContentRoots.Add(new ContentRoot { ContentRevision = revision, RootValue = parent });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                var sharedRevision = Revision(types, revision.ContentItemId);
                database.ContentRoots.Add(new ContentRoot { ContentRevision = sharedRevision, RootValueId = parent.Id });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken).ConfigureAwait(false);
                await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED", cancellationToken).ConfigureAwait(false);
                await database.Database.ExecuteSqlAsync($"""
                    INSERT INTO content.data_value (id, content_revision_id, type_definition_id, literal_value_id)
                    OVERRIDING SYSTEM VALUE VALUES (0, {revision.Id}, {types.TextTypeId}, {first.LiteralId})
                    """, cancellationToken).ConfigureAwait(false);
                await RejectAsync(() => database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken),
                    "23514", "A late low-ID unreachable value after explicit validation").ConfigureAwait(false);
            }
            finally
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        await using (var database = OpenDatabase(connectionString))
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var definition = new ModelDefinition { Code = "late_schema_" + Guid.NewGuid().ToString("N") };
                var model = new ModelVersion { ModelDefinition = definition };
                var type = new TypeDefinition { ModelVersion = model, Code = "title", ValueKindCode = "text" };
                database.ModelTypes.Add(new ModelType { ModelVersion = model, TypeDefinition = type });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                var modelCopy = new ModelVersion { ModelDefinitionId = definition.Id };
                database.ModelTypes.Add(new ModelType { ModelVersion = modelCopy, TypeDefinitionId = type.Id });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                var revision = new ContentRevision { ContentItem = new ContentItem(), ModelVersionId = modelCopy.Id, TypeDefinitionId = type.Id };
                var value = TextValue(revision, type.Id, "short");
                database.ContentRoots.Add(new ContentRoot { ContentRevision = revision, RootValue = value });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken).ConfigureAwait(false);
                await database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED", cancellationToken).ConfigureAwait(false);
                database.TypeConstraints.Add(new TypeConstraint
                {
                    TypeDefinitionId = type.Id,
                    ConstraintCode = "min_length",
                    ArgumentValue = new LiteralValue { ValueKindCode = "integer", LiteralInteger = new LiteralInteger { Value = 8 } }
                });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await RejectAsync(() => database.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE", cancellationToken),
                    "23514", "A late schema constraint invalidating already validated shared-schema content").ConfigureAwait(false);
            }
            finally
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        Console.WriteLine("PASS: same-transaction sharing and late graph/schema inserts revalidate every affected snapshot.");
    }

    private static async Task VerifyWritePolicyAsync(string connectionString, StoredRevision first, CancellationToken cancellationToken)
    {
        await using var database = OpenDatabase(connectionString);
        var item = await database.ContentItems.SingleAsync(item => item.Id == first.ItemId, cancellationToken).ConfigureAwait(false);
        item.PublicId = Guid.NewGuid();
        await RejectApplicationWriteAsync(() => database.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        database.ChangeTracker.Clear();
        database.ContentItems.Remove(await database.ContentItems.SingleAsync(item => item.Id == first.ItemId, cancellationToken).ConfigureAwait(false));
        await RejectApplicationWriteAsync(() => database.SaveChangesAsync(cancellationToken)).ConfigureAwait(false);
        Console.WriteLine("PASS: EF rejects modified and deleted entities before issuing SQL.");
    }

    private static async Task RejectApplicationWriteAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return;
        }
        throw new InvalidOperationException("EF accepted an UPDATE or DELETE.");
    }

    private static async Task RejectAsync(Func<Task> action, string state, string label)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception exception) when ((exception is PostgresException postgres && postgres.SqlState == state)
            || (exception.InnerException is PostgresException inner && inner.SqlState == state))
        {
            Console.WriteLine($"PASS: {label} was rejected with SQLSTATE {state}.");
            return;
        }
        throw new InvalidOperationException(label + " was accepted.");
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
