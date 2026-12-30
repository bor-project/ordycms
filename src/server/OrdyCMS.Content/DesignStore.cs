using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal static class DesignStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 128,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ReadLegacyChildRules } }
    };

    private static void ReadLegacyChildRules(JsonTypeInfo type)
    {
        if (type.Type != typeof(ChildRule))
        {
            return;
        }
        var legacyFlag = type.CreateJsonPropertyInfo(typeof(bool), "allowStatic");
        type.Properties.Add(legacyFlag);
    }

    public static async Task<T?> ReadDesignAsync<T>(
        ContentDbContext database,
        long modelVersionId,
        CancellationToken token) where T : class
    {
        var rootId = await database.ModelDesigns.AsNoTracking()
            .Where(item => item.ModelVersionId == modelVersionId)
            .Select(item => (long?)item.RootNodeId)
            .SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (!rootId.HasValue)
        {
            return null;
        }

        var root = await ReadTreeAsync(database, rootId.Value, token).ConfigureAwait(false);
        return root.Deserialize<T>(Options);
    }

    public static async Task<T?> ReadLayoutAsync<T>(
        ContentDbContext database,
        long revisionId,
        CancellationToken token) where T : class
    {
        var layout = await database.RevisionLayouts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ContentRevisionId == revisionId, token).ConfigureAwait(false);
        if (layout is null)
        {
            return null;
        }

        var root = await ReadTreeAsync(database, layout.RootNodeId, token).ConfigureAwait(false);
        root["sharedType"] = layout.SharedType;
        root["name"] = layout.Name;
        return root.Deserialize<T>(Options);
    }

    public static async Task WriteDesignAsync<T>(
        ContentDbContext database,
        long modelVersionId,
        T design,
        CancellationToken token) where T : class
    {
        var root = JsonSerializer.SerializeToNode(design, Options)!.AsObject();
        var rootId = await WriteTreeAsync(database, root, token).ConfigureAwait(false);
        var link = new ModelDesign { ModelVersionId = modelVersionId, RootNodeId = rootId };
        database.ModelDesigns.Add(link);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
    }

    public static async Task WriteLayoutAsync<T>(
        ContentDbContext database,
        long revisionId,
        T layout,
        CancellationToken token) where T : class
    {
        var root = JsonSerializer.SerializeToNode(layout, Options)!.AsObject();
        root.Remove("sharedType", out var type);
        root.Remove("name", out var name);
        var rootId = await WriteTreeAsync(database, root, token).ConfigureAwait(false);
        var link = new RevisionLayout
        {
            ContentRevisionId = revisionId,
            RootNodeId = rootId,
            SharedType = type?.GetValue<string>(),
            Name = name?.GetValue<string>()
        };
        database.RevisionLayouts.Add(link);
        await database.SaveChangesAsync(token).ConfigureAwait(false);
    }

    public static async Task ReuseLayoutAsync(
        ContentDbContext database,
        long baseRevisionId,
        long newRevisionId,
        CancellationToken token)
    {
        var command = (FormattableString)$"""
            INSERT INTO content.revision_layout (content_revision_id, root_node_id, shared_type, name)
            SELECT {newRevisionId}, root_node_id, shared_type, name
            FROM content.revision_layout WHERE content_revision_id = {baseRevisionId}
            """;
        await database.Database.ExecuteSqlAsync(command, token).ConfigureAwait(false);
    }

    public static async Task<Dictionary<long, T>> ReadDesignsAsync<T>(
        ContentDbContext database,
        long[] modelVersionIds,
        CancellationToken token) where T : class
    {
        if (modelVersionIds.Length == 0)
        {
            return [];
        }

        var roots = await database.ModelDesigns.AsNoTracking()
            .Where(item => modelVersionIds.Contains(item.ModelVersionId))
            .ToDictionaryAsync(item => item.ModelVersionId, item => item.RootNodeId, token).ConfigureAwait(false);
        var rootIds = roots.Values.Distinct().ToArray();
        var index = await ReadNodesAsync(database, rootIds, token).ConfigureAwait(false);
        var designs = new Dictionary<long, T>();
        foreach (var (versionId, rootId) in roots)
        {
            var root = Restore(index, rootId)!;
            var design = root.Deserialize<T>(Options)!;
            designs.Add(versionId, design);
        }
        return designs;
    }

    private static async Task<JsonObject> ReadTreeAsync(
        ContentDbContext database,
        long rootId,
        CancellationToken token)
    {
        var rootIds = new[] { rootId };
        var index = await ReadNodesAsync(database, rootIds, token).ConfigureAwait(false);
        return Restore(index, rootId)!.AsObject();
    }

    private static async Task<ILookup<long, TreeRow>> ReadNodesAsync(
        ContentDbContext database,
        long[] rootIds,
        CancellationToken token)
    {
        var query = (FormattableString)$"""
            WITH RECURSIVE tree(id) AS (
                SELECT unnest({rootIds})
                UNION
                SELECT edge.child_id FROM tree JOIN content.design_edge edge ON tree.id = edge.parent_id
            )
            SELECT node.id AS "Id", node.kind AS "Kind",
                   node.text_value AS "TextValue", node.number_value AS "NumberValue",
                   node.boolean_value AS "BooleanValue", node.data_value_id AS "DataValueId",
                   node.source_revision_id AS "SourceRevisionId", source.version AS "Version",
                   item.public_id AS "PublicId", edge.member_name AS "Name", edge.child_id AS "ChildId"
            FROM tree JOIN content.design_node node USING (id)
            LEFT JOIN content.design_edge edge ON edge.parent_id = node.id
            LEFT JOIN content.content_revision source ON source.id = node.source_revision_id
            LEFT JOIN content.content_item item ON item.id = source.content_item_id
            ORDER BY node.id, edge.position
            """;
        var rows = await database.Database.SqlQuery<TreeRow>(query).ToArrayAsync(token).ConfigureAwait(false);
        return rows.ToLookup(row => row.Id);
    }

    private static JsonNode? Restore(ILookup<long, TreeRow> index, long id)
    {
        var rows = index[id];
        var node = rows.First();
        if (node.Kind == "object")
        {
            var result = new JsonObject();
            foreach (var edge in rows)
            {
                if (edge.ChildId is { } childId)
                {
                    result[edge.Name!] = Restore(index, childId);
                    var child = index[childId].First();
                    if (child.Kind == "source")
                    {
                        result["source"] = new JsonObject
                        {
                            ["publicId"] = child.PublicId,
                            ["version"] = child.Version?.ToString(CultureInfo.InvariantCulture)
                        };
                    }
                }
            }
            return result;
        }
        if (node.Kind == "array")
        {
            var result = new JsonArray();
            foreach (var edge in rows)
            {
                if (edge.ChildId is { } childId)
                {
                    var child = Restore(index, childId);
                    result.Add(child);
                }
            }
            return result;
        }
        return node.Kind switch
        {
            "text" => node.TextValue,
            "number" => node.NumberValue,
            "boolean" => node.BooleanValue,
            "value" => node.DataValueId?.ToString(CultureInfo.InvariantCulture),
            "source" => node.SourceRevisionId?.ToString(CultureInfo.InvariantCulture),
            "null" => null,
            _ => throw new InvalidDataException("Unknown design node.")
        };
    }

    private sealed record TreeRow(
        long Id,
        string Kind,
        string? TextValue,
        long? NumberValue,
        bool? BooleanValue,
        long? DataValueId,
        long? SourceRevisionId,
        long? Version,
        Guid? PublicId,
        string? Name,
        long? ChildId);

    private static async Task<long> WriteTreeAsync(
        ContentDbContext database,
        JsonObject root,
        CancellationToken token)
    {
        if (database.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Write the design inside its version transaction.");
        }

        var nodes = new Dictionary<string, PlannedNode>(StringComparer.Ordinal);
        var rootKey = Capture(nodes, root, null);
        var keys = nodes.Keys.ToArray();
        var rows = keys.Select(key => nodes[key].Row).ToArray();
        var created = await InsertNodesAsync(database, keys, rows, token).ConfigureAwait(false);
        var query = (FormattableString)$"""
            SELECT encode(digest, 'hex') AS "Key", id AS "Id" FROM content.design_node
            WHERE digest IN (SELECT decode(key, 'hex') FROM unnest({keys}) AS key)
            """;
        var ids = await database.Database.SqlQuery<StoredKey>(query)
            .ToDictionaryAsync(row => row.Key, row => row.Id, token).ConfigureAwait(false);

        var edges = new List<DesignEdge>();
        foreach (var key in created)
        {
            var members = nodes[key].Members;
            for (var index = 0; index < members.Length; index++)
            {
                var member = members[index];
                var edge = new DesignEdge
                {
                    ParentId = ids[key],
                    Position = index,
                    MemberName = member.Name,
                    ChildId = ids[member.Key]
                };
                edges.Add(edge);
            }
        }
        if (edges.Count > 0)
        {
            var parents = edges.Select(edge => edge.ParentId).ToArray();
            var positions = edges.Select(edge => edge.Position).ToArray();
            var names = edges.Select(edge => edge.MemberName).ToArray();
            var children = edges.Select(edge => edge.ChildId).ToArray();
            var command = (FormattableString)$"""
                INSERT INTO content.design_edge(parent_id, position, member_name, child_id)
                SELECT * FROM unnest({parents}, {positions}, {names}, {children})
                """;
            await database.Database.ExecuteSqlAsync(command, token).ConfigureAwait(false);
        }
        return ids[rootKey];
    }

    private static async Task<string[]> InsertNodesAsync(
        ContentDbContext database,
        string[] keys,
        DesignNode[] rows,
        CancellationToken token)
    {
        var kinds = rows.Select(node => node.Kind).ToArray();
        var heights = rows.Select(node => node.Height).ToArray();
        var counts = rows.Select(node => node.ChildCount).ToArray();
        var texts = rows.Select(node => node.TextValue).ToArray();
        var numbers = rows.Select(node => node.NumberValue).ToArray();
        var booleans = rows.Select(node => node.BooleanValue).ToArray();
        var values = rows.Select(node => node.DataValueId).ToArray();
        var sources = rows.Select(node => node.SourceRevisionId).ToArray();
        var command = (FormattableString)$"""
            INSERT INTO content.design_node
                (digest, kind, height, child_count, text_value, number_value, boolean_value, data_value_id, source_revision_id)
            SELECT decode(key, 'hex'), kind, height, count, text, number, flag, value_id, source_id
            FROM unnest({keys}, {kinds}, {heights}, {counts}, {texts}, {numbers}, {booleans}, {values}, {sources})
                AS input(key, kind, height, count, text, number, flag, value_id, source_id)
            WHERE NOT EXISTS (SELECT 1 FROM content.design_node WHERE digest = decode(input.key, 'hex'))
            ORDER BY key
            ON CONFLICT (digest) DO NOTHING
            RETURNING encode(digest, 'hex') AS "Value"
            """;
        return await database.Database.SqlQuery<string>(command).ToArrayAsync(token).ConfigureAwait(false);
    }

    private static string Capture(
        Dictionary<string, PlannedNode> nodes,
        JsonNode? value,
        string? name)
    {
        var members = new List<Member>();
        var row = new DesignNode();
        if (value is JsonObject obj)
        {
            row.Kind = "object";
            foreach (var field in obj.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                if (field.Key == "source" && obj["sourceRevisionId"] is not null)
                {
                    continue;
                }
                var key = Capture(nodes, field.Value, field.Key);
                var member = new Member(field.Key, key);
                members.Add(member);
            }
        }
        else if (value is JsonArray array)
        {
            row.Kind = "array";
            foreach (var element in array)
            {
                var key = Capture(nodes, element, null);
                var member = new Member(null, key);
                members.Add(member);
            }
        }
        else
        {
            SetScalar(row, value, name);
        }

        row.ChildCount = members.Count;
        if (members.Count > 0)
        {
            row.Height = members.Max(child => nodes[child.Key].Row.Height) + 1;
        }
        var children = members.ToArray();
        var payload = row.ChildCount > 0 ? JsonSerializer.Serialize(children) : value?.ToJsonString();
        var signature = row.Kind + ":" + payload;
        var bytes = Encoding.UTF8.GetBytes(signature);
        var hash = SHA256.HashData(bytes);
        var digest = Convert.ToHexStringLower(hash);
        var node = new PlannedNode(row, children);
        nodes.TryAdd(digest, node);
        return digest;
    }

    private static void SetScalar(DesignNode row, JsonNode? value, string? name)
    {
        if (value is null)
        {
            row.Kind = "null";
        }
        else if (name is "contentValueId" or "settingsValueId" or "sourceRevisionId")
        {
            var id = value.GetValue<string>();
            var target = long.Parse(id, CultureInfo.InvariantCulture);
            if (name == "sourceRevisionId")
            {
                row.Kind = "source";
                row.SourceRevisionId = target;
            }
            else
            {
                row.Kind = "value";
                row.DataValueId = target;
            }
        }
        else if (value.GetValueKind() == JsonValueKind.String)
        {
            row.Kind = "text";
            row.TextValue = value.GetValue<string>();
        }
        else if (value.GetValueKind() == JsonValueKind.Number)
        {
            row.Kind = "number";
            row.NumberValue = value.GetValue<long>();
        }
        else
        {
            row.Kind = "boolean";
            row.BooleanValue = value.GetValue<bool>();
        }
    }

    private sealed record StoredKey(string Key, long Id);
    private sealed record Member(string? Name, string Key);
    private sealed record PlannedNode(DesignNode Row, Member[] Members);
}
