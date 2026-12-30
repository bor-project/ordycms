using Microsoft.EntityFrameworkCore.Migrations;
using OrdyCMS.Data.PostgreSql.Operations;

namespace OrdyCMS.Data.PostgreSql;

internal static class MediaInitialBehaviorV1
{
    internal static void Up(MigrationBuilder migration)
    {
        migration.AddForeignKey(
            name: "FK_reference_content_revision",
            schema: "media",
            table: "reference",
            column: "content_revision_id",
            principalSchema: "content",
            principalTable: "content_revision",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        var guard = new CreateContentFunctionOperation
        {
            Schema = "media",
            Name = "reject_mutation",
            SearchPath = ["pg_catalog", "media"],
            Returns = ContentFunctionType.Trigger,
            Body = """
                BEGIN
                    RAISE EXCEPTION 'Media tables accept INSERT only.' USING ERRCODE = '23514';
                END;
                """
        };
        migration.Operations.Add(guard);
        var tables = new[]
        {
            "asset", "blob", "revision", "publication", "removal", "reference", "reference_kind",
            "folder", "folder_revision", "folder_removal", "placement"
        };
        foreach (var table in tables)
        {
            var trigger = new CreateContentTriggerOperation
            {
                Schema = "media",
                Table = table,
                Name = table + "_append_only",
                Events = [ContentTriggerEvent.Update, ContentTriggerEvent.Delete, ContentTriggerEvent.Truncate],
                RowLevel = false,
                FunctionSchema = "media",
                FunctionName = "reject_mutation"
            };
            migration.Operations.Add(trigger);
        }
    }

    internal static void Down(MigrationBuilder migration)
    {
        var guard = new DropContentFunctionOperation { Schema = "media", Name = "reject_mutation" };
        migration.Operations.Add(guard);
    }
}
