using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations;
using OrdyCMS.Data.PostgreSql.Operations;

#pragma warning disable EF1001

namespace OrdyCMS.Data.PostgreSql;

public sealed class ContentMigrationsSqlGenerator : NpgsqlMigrationsSqlGenerator
{
    /// <summary>
    /// ctor
    /// </summary>
    public ContentMigrationsSqlGenerator(
        MigrationsSqlGeneratorDependencies dependencies,
        INpgsqlSingletonOptions npgsqlSingletonOptions,
        IQuerySqlGeneratorFactory querySqlGeneratorFactory)
        : base(dependencies, npgsqlSingletonOptions, querySqlGeneratorFactory)
    {
    }

    protected override void Generate(
        MigrationOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        switch (operation)
        {
            case CreateContentFunctionOperation createFunction:
                Generate(createFunction, builder);
                break;
            case DropContentFunctionOperation dropFunction:
                Generate(dropFunction, builder);
                break;
            case CreateContentTriggerOperation createTrigger:
                Generate(createTrigger, builder);
                break;
            case DropContentTriggerOperation dropTrigger:
                Generate(dropTrigger, builder);
                break;
            case AlterContentForeignKeyDeferrabilityOperation alterForeignKey:
                Generate(alterForeignKey, builder);
                break;
            default:
                base.Generate(operation, model, builder);
                break;
        }
    }

    private void Generate(CreateContentFunctionOperation operation, MigrationCommandListBuilder builder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation.Body);
        if (operation.SearchPath.Length == 0)
        {
            throw new ArgumentException("Function search path is required.", nameof(operation));
        }

        var arguments = operation.Arguments.Select(argument =>
        {
            if (argument.Type is ContentFunctionType.Trigger or ContentFunctionType.Void)
            {
                throw new ArgumentException("Function argument type cannot be trigger or void.", nameof(operation));
            }

            return Identifier(argument.Name) + " " + TypeName(argument.Type);
        });
        var language = operation.Language switch
        {
            ContentFunctionLanguage.Sql => "sql",
            ContentFunctionLanguage.Plpgsql => "plpgsql",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        var delimiter = "$ordycms$";
        while (operation.Body.Contains(delimiter, StringComparison.Ordinal))
        {
            delimiter = delimiter.Insert(delimiter.Length - 1, "_");
        }

        builder.Append("CREATE FUNCTION ")
            .Append(QualifiedIdentifier(operation.Schema, operation.Name))
            .Append("(")
            .Append(string.Join(", ", arguments))
            .Append(") RETURNS ")
            .Append(TypeName(operation.Returns))
            .AppendLine()
            .Append("LANGUAGE ")
            .Append(language);
        if (operation.Stable)
        {
            builder.Append(" STABLE");
        }

        builder.Append(" SET search_path = ")
            .Append(string.Join(", ", operation.SearchPath.Select(Identifier)))
            .Append(" AS ")
            .AppendLine(delimiter)
            .AppendLine(operation.Body)
            .Append(delimiter);
        CompleteCommand(builder);
    }

    private void Generate(DropContentFunctionOperation operation, MigrationCommandListBuilder builder)
    {
        builder.Append("DROP FUNCTION ")
            .Append(QualifiedIdentifier(operation.Schema, operation.Name))
            .Append("(")
            .Append(string.Join(", ", operation.ArgumentTypes.Select(TypeName)))
            .Append(")");
        CompleteCommand(builder);
    }

    private void Generate(CreateContentTriggerOperation operation, MigrationCommandListBuilder builder)
    {
        if (operation.Events.Length == 0 || operation.Events.Distinct().Count() != operation.Events.Length)
        {
            throw new ArgumentException("Trigger events must be nonempty and distinct.", nameof(operation));
        }

        if (operation.Constraint && (operation.Timing != ContentTriggerTiming.After || !operation.RowLevel))
        {
            throw new ArgumentException("Constraint triggers require AFTER timing.", nameof(operation));
        }

        if (operation.Deferrable && !operation.Constraint)
        {
            throw new ArgumentException("Only constraint triggers can be deferrable.", nameof(operation));
        }

        ValidateDeferrability(operation.Deferrable, operation.InitiallyDeferred);
        if (operation.RowLevel && operation.Events.Contains(ContentTriggerEvent.Truncate))
        {
            throw new ArgumentException("TRUNCATE triggers require statement scope.", nameof(operation));
        }
        var timing = operation.Timing switch
        {
            ContentTriggerTiming.Before => "BEFORE",
            ContentTriggerTiming.After => "AFTER",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        var events = operation.Events.Select(triggerEvent => triggerEvent switch
        {
            ContentTriggerEvent.Insert => "INSERT",
            ContentTriggerEvent.Update => "UPDATE",
            ContentTriggerEvent.Delete => "DELETE",
            ContentTriggerEvent.Truncate => "TRUNCATE",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        });
        var stringMapping = Dependencies.TypeMappingSource.GetMapping(typeof(string));

        builder.Append(operation.Constraint ? "CREATE CONSTRAINT TRIGGER " : "CREATE TRIGGER ")
            .Append(Identifier(operation.Name))
            .Append(" ")
            .Append(timing)
            .Append(" ")
            .Append(string.Join(" OR ", events))
            .Append(" ON ")
            .Append(QualifiedIdentifier(operation.Schema, operation.Table));
        if (operation.Constraint)
        {
            builder.Append(operation.Deferrable
                ? operation.InitiallyDeferred ? " DEFERRABLE INITIALLY DEFERRED" : " DEFERRABLE INITIALLY IMMEDIATE"
                : " NOT DEFERRABLE");
        }

        builder.Append(operation.RowLevel ? " FOR EACH ROW EXECUTE FUNCTION " : " FOR EACH STATEMENT EXECUTE FUNCTION ")
            .Append(QualifiedIdentifier(operation.FunctionSchema, operation.FunctionName))
            .Append("(")
            .Append(string.Join(", ", operation.Arguments.Select(argument => stringMapping.GenerateSqlLiteral(argument))))
            .Append(")");
        CompleteCommand(builder);
    }

    private void Generate(DropContentTriggerOperation operation, MigrationCommandListBuilder builder)
    {
        builder.Append("DROP TRIGGER ")
            .Append(Identifier(operation.Name))
            .Append(" ON ")
            .Append(QualifiedIdentifier(operation.Schema, operation.Table));
        CompleteCommand(builder);
    }

    private void Generate(AlterContentForeignKeyDeferrabilityOperation operation, MigrationCommandListBuilder builder)
    {
        ValidateDeferrability(operation.Deferrable, operation.InitiallyDeferred);
        builder.Append("ALTER TABLE ")
            .Append(QualifiedIdentifier(operation.Schema, operation.Table))
            .Append(" ALTER CONSTRAINT ")
            .Append(Identifier(operation.Name))
            .Append(operation.Deferrable
                ? operation.InitiallyDeferred ? " DEFERRABLE INITIALLY DEFERRED" : " DEFERRABLE INITIALLY IMMEDIATE"
                : " NOT DEFERRABLE");
        CompleteCommand(builder);
    }

    private string Identifier(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Dependencies.SqlGenerationHelper.DelimitIdentifier(name);
    }

    private string QualifiedIdentifier(string schema, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Dependencies.SqlGenerationHelper.DelimitIdentifier(name, schema);
    }

    private static string TypeName(ContentFunctionType type) => type switch
    {
        ContentFunctionType.Uuid => "uuid",
        ContentFunctionType.Bigint => "bigint",
        ContentFunctionType.Text => "text",
        ContentFunctionType.Trigger => "trigger",
        ContentFunctionType.Void => "void",
        ContentFunctionType.Boolean => "boolean",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private static void ValidateDeferrability(bool deferrable, bool initiallyDeferred)
    {
        if (initiallyDeferred && !deferrable)
        {
            throw new ArgumentException("Initially deferred constraints must be deferrable.");
        }
    }

    private void CompleteCommand(MigrationCommandListBuilder builder)
    {
        builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator).EndCommand();
    }
}
