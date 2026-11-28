using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace OrdyCMS.Data.PostgreSql.Operations;

public enum ContentFunctionType
{
    Uuid,
    Bigint,
    Text,
    Trigger,
    Void,
    Boolean
}

public enum ContentFunctionLanguage
{
    Sql,
    Plpgsql
}

public enum ContentTriggerTiming
{
    Before,
    After
}

public enum ContentTriggerEvent
{
    Insert,
    Update,
    Delete,
    Truncate
}

public sealed record ContentFunctionArgument(string Name, ContentFunctionType Type);

public sealed class CreateContentFunctionOperation : MigrationOperation
{
    public required string Schema { get; init; }

    public required string Name { get; init; }

    public ContentFunctionArgument[] Arguments { get; init; } = [];

    public required ContentFunctionType Returns { get; init; }

    public ContentFunctionLanguage Language { get; init; } = ContentFunctionLanguage.Plpgsql;

    public string[] SearchPath { get; init; } = ["pg_catalog", "content"];

    public bool Stable { get; init; }

    public required string Body { get; init; }
}

public sealed class DropContentFunctionOperation : MigrationOperation
{
    public required string Schema { get; init; }

    public required string Name { get; init; }

    public ContentFunctionType[] ArgumentTypes { get; init; } = [];
}

public sealed class CreateContentTriggerOperation : MigrationOperation
{
    public required string Schema { get; init; }

    public required string Table { get; init; }

    public required string Name { get; init; }

    public ContentTriggerTiming Timing { get; init; } = ContentTriggerTiming.Before;

    public ContentTriggerEvent[] Events { get; init; } = [];

    public bool Constraint { get; init; }

    public bool RowLevel { get; init; } = true;

    public bool Deferrable { get; init; }

    public bool InitiallyDeferred { get; init; }

    public required string FunctionSchema { get; init; }

    public required string FunctionName { get; init; }

    public string[] Arguments { get; init; } = [];
}

public sealed class DropContentTriggerOperation : MigrationOperation
{
    public required string Schema { get; init; }

    public required string Table { get; init; }

    public required string Name { get; init; }
}

public sealed class AlterContentForeignKeyDeferrabilityOperation : MigrationOperation
{
    public required string Schema { get; init; }

    public required string Table { get; init; }

    public required string Name { get; init; }

    public bool Deferrable { get; init; }

    public bool InitiallyDeferred { get; init; }
}
