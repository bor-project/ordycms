using System.Globalization;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using OrdyCMS.Api.Content;
using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data;

var connection = Environment.GetEnvironmentVariable("ORDYCMS_TEST_CONNECTION")
    ?? throw new InvalidOperationException("ORDYCMS_TEST_CONNECTION is required.");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(180));
var token = timeout.Token;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.SetMinimumLevel(LogLevel.Critical);
builder.Services.AddProblemDetails();
builder.Services.AddContentApi();
builder.Services.AddSingleton<IFieldType, CaptionFieldType>();
var media = new MediaBindingProbe();
builder.Services.AddSingleton<IMediaBindings>(media);
builder.Services.AddContentPersistence(connection);
builder.Services.AddContentModule(options =>
{
    options.MaxSchemaTypes = 64;
    options.MaxSchemaProperties = 128;
    options.MaxSchemaEnumValues = 128;
    options.MaxSchemaElements = 512;
    options.MaxSchemaPatternLength = 64;
    options.MaxTextLength = 254;
    options.MaxBinaryBytes = 64;
});
await using var app = builder.Build();
app.UseExceptionHandler();
app.UseContentApiLimits();
app.MapContentApi();
await app.StartAsync(token).ConfigureAwait(false);
try
{
    var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    using var client = new HttpClient { BaseAddress = new Uri(address) };
    var catalog = await SendAsync(client, HttpMethod.Get, "/api/content/schema-catalog", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(catalog.GetProperty("kinds").GetArrayLength() == 9 && catalog.GetProperty("constraints").GetArrayLength() == 8,
        "The authoring catalog does not expose all built-in kinds and constraints.");
    Ensure(catalog.GetProperty("limits").GetProperty("maxTypes").GetInt32() == 64, "The catalog ignores configured schema limits.");
    Console.WriteLine("PASS: authoring catalog exposes nine kinds, eight constraints and configured limits.");

    var code = "qa_schema_" + Guid.NewGuid().ToString("N");
    var types = Types();
    var first = await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest(code, types),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    var publicId = first.GetProperty("modelPublicId").GetGuid();
    var path = $"/api/content/models/{publicId:D}";
    Ensure(first.GetProperty("version").GetString() == "1", "Schema version numbers are not integer strings.");
    var original = Ids(first);
    Ensure(original.Count == 11, "The created schema has missing types.");
    var header = await SendAsync(client, HttpMethod.Get, path, null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(header.GetProperty("code").GetString() == code && header.GetProperty("latestVersion").GetString() == "1"
        && header.GetProperty("activeVersion").ValueKind == JsonValueKind.Null
        && header.GetProperty("activeSequence").GetString() == "0", "Creating a schema implicitly activated it or returned invalid metadata.");
    var firstByNumber = await SendAsync(client, HttpMethod.Get, path + "/versions/1", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(Ids(firstByNumber).OrderBy(value => value.Key).SequenceEqual(original.OrderBy(value => value.Key)),
        "Reading an exact schema version changed type identifiers.");
    Ensure(Type(first, "flag").GetProperty("enumeration")[0].GetProperty("value").ValueKind == JsonValueKind.True,
        "Boolean enumeration values are not native JSON booleans.");
    Ensure(Type(first, "count").GetProperty("enumeration")[1].GetProperty("value").GetString() == "9007199254740993",
        "Integer enumeration values lost precision.");
    Ensure(Type(first, "amount").GetProperty("enumeration")[0].GetProperty("value").GetString() == "0.1",
        "Decimal enumeration values were culture formatted or rounded.");
    Console.WriteLine("PASS: HTTP creates all scalar and compound kinds, enum wire values and a recursive type graph without activation.");

    var content = await SendAsync(client, HttpMethod.Post, "/api/content/items", new CreateContentRequest(
        first.GetProperty("id").GetString()!, original["page"], new ContentValueInput
        {
            Properties = new Dictionary<string, ContentValueInput> { ["title"] = new() { Value = Json("alpha") } }
        }), HttpStatusCode.Created, token).ConfigureAwait(false);
    var itemId = content.GetProperty("contentPublicId").GetGuid();
    var literals = await LiteralsAsync(connection, original, token).ConfigureAwait(false);
    var secondTypes = types.Select(type => type.Code == "title"
        ? type with { Constraints = [Rule("min_length", "1"), Rule("max_length", "20"), Rule("pattern", "^[a-z]+$")] }
        : type).ToArray();
    var second = await SendAsync(client, HttpMethod.Post, path + "/versions", new CreateSchemaVersionRequest("1", "1", secondTypes),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    var changed = Ids(second);
    foreach (var name in new[] { "title", "node_a", "node_b", "nodes", "page" })
    {
        Ensure(changed[name] != original[name], $"A changed dependency did not copy {name}.");
    }
    foreach (var name in new[] { "count", "amount", "flag", "stamp", "identity", "blob" })
    {
        Ensure(changed[name] == original[name], $"An unchanged scalar definition was copied: {name}.");
    }
    var newLiterals = await LiteralsAsync(connection, changed, token).ConfigureAwait(false);
    foreach (var pair in literals)
    {
        Ensure(newLiterals.TryGetValue(pair.Key, out var actual) && actual == pair.Value,
            $"Cloned ancestors did not reuse the unchanged literal: {pair.Key}.");
    }
    Ensure(Type(second, "node_a").GetProperty("properties")[0].GetProperty("typeDefinitionId").GetString() == changed["node_b"],
        "A recursive forward reference points at the previous SCC.");
    Ensure(Type(second, "node_b").GetProperty("properties").EnumerateArray().Single(value => value.GetProperty("code").GetString() == "back")
        .GetProperty("typeDefinitionId").GetString() == changed["node_a"], "A recursive backward reference points at the previous SCC.");
    var historical = await SendAsync(client, HttpMethod.Get, path + "/versions/1", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(Ids(historical).OrderBy(value => value.Key).SequenceEqual(original.OrderBy(value => value.Key)), "Schema history was mutated.");
    var oldContent = await SendAsync(client, HttpMethod.Get, $"/api/content/items/{itemId:D}/revisions/1", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(oldContent.GetProperty("modelVersionId").GetString() == first.GetProperty("id").GetString()
        && oldContent.GetProperty("typeDefinitionId").GetString() == original["page"], "Historical content moved to the new schema.");
    Console.WriteLine("PASS: changed leaves copy recursive ancestors once, retain unrelated type/literal IDs and keep existing content pinned.");

    var beforeRestore = await CountsAsync(connection, token).ConfigureAwait(false);
    var third = await SendAsync(client, HttpMethod.Post, path + "/versions", new CreateSchemaVersionRequest("1", "2", types),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    var afterRestore = await CountsAsync(connection, token).ConfigureAwait(false);
    Ensure(Ids(third).OrderBy(value => value.Key).SequenceEqual(original.OrderBy(value => value.Key)), "Restoring an old snapshot copied types.");
    Ensure(afterRestore["type_definition"] == beforeRestore["type_definition"]
        && afterRestore["literal_value"] == beforeRestore["literal_value"], "A no-change restore allocated schema nodes.");
    var list = await SendAsync(client, HttpMethod.Get, path + "/versions?limit=2", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(list.GetProperty("items")[0].GetProperty("version").GetString() == "3"
        && list.GetProperty("nextCursor").GetString() == "2", "Schema history pagination is incorrect.");
    await SendAsync(client, HttpMethod.Post, path + "/activations", new ActivationRequest("1", "0"), HttpStatusCode.OK, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, path + "/activations", new ActivationRequest("2", "1"), HttpStatusCode.OK, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, path + "/activations", new ActivationRequest(null, "2"), HttpStatusCode.OK, token).ConfigureAwait(false);
    header = await SendAsync(client, HttpMethod.Get, path, null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(header.GetProperty("activeVersion").ValueKind == JsonValueKind.Null && header.GetProperty("activeSequence").GetString() == "3",
        "The most recent null activation did not deselect the schema.");
    await SendAsync(client, HttpMethod.Post, path + "/activations", new ActivationRequest("3", "2"), HttpStatusCode.Conflict, token).ConfigureAwait(false);
    Console.WriteLine("PASS: old snapshots restore without copying nodes, history paginates, activation is independent and supports deselection.");

    await VerifyRejectedAsync(client, connection, path, code, types, token).ConfigureAwait(false);
    var competing = await Task.WhenAll(
        StatusAsync(client, path + "/versions", new CreateSchemaVersionRequest("3", "3", types), token),
        StatusAsync(client, path + "/versions", new CreateSchemaVersionRequest("3", "3", secondTypes), token)).ConfigureAwait(false);
    Ensure(competing.Count(status => status == HttpStatusCode.Created) == 1 && competing.Count(status => status == HttpStatusCode.Conflict) == 1,
        "Concurrent schema revision writers did not produce one winner and one conflict.");
    var duplicateCode = "qa_race_" + Guid.NewGuid().ToString("N");
    var creates = await Task.WhenAll(
        StatusAsync(client, "/api/content/models", new CreateSchemaRequest(duplicateCode, [new("text", "text")]), token),
        StatusAsync(client, "/api/content/models", new CreateSchemaRequest(duplicateCode, [new("text", "text")]), token)).ConfigureAwait(false);
    Ensure(creates.Count(status => status == HttpStatusCode.Created) == 1 && creates.Count(status => status == HttpStatusCode.Conflict) == 1,
        "Concurrent schema creation did not preserve model-code uniqueness.");
    Console.WriteLine("PASS: concurrent revisions and duplicate-code creation commit one winner and return one HTTP 409.");
    var designer = new DesignerScenarios(client, token);
    await designer.RunAsync().ConfigureAwait(false);
    await FieldDefinitionScenarios.RunAsync(client, token).ConfigureAwait(false);
    await designer.RunWidgetCatalogAsync().ConfigureAwait(false);
    await designer.RunWidgetConditionsAsync().ConfigureAwait(false);
    var pages = await designer.RunPageCatalogAsync().ConfigureAwait(false);
    await designer.RunSiteCatalogAsync(pages).ConfigureAwait(false);
    await designer.RunStaticWidgetsAsync(pages).ConfigureAwait(false);
    await designer.RunFieldsAsync().ConfigureAwait(false);
    await designer.RunBlueprintsAsync().ConfigureAwait(false);
    await designer.RunNestedWidgetsAsync().ConfigureAwait(false);
    await designer.RunMediaFieldsAsync(media).ConfigureAwait(false);
    await VerifySemanticReuseAsync(client, token).ConfigureAwait(false);
    await VerifyPerformanceAsync(client, token).ConfigureAwait(false);
    Console.WriteLine("All schema authoring API integration checks passed.");
}
finally
{
    await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
}

static SchemaTypeInput[] Types() =>
[
    new("title", "text", Constraints: [Rule("min_length", "1"), Rule("max_length", "20")], Enumeration: [Json("alpha"), Json("beta")]),
    new("count", "integer", Constraints: [Rule("minimum", "0"), Rule("maximum", "10000000000000000"), Rule("multiple_of", "1")],
        Enumeration: [Json("1"), Json("9007199254740993")]),
    new("amount", "decimal", Enumeration: [Json("0.1"), Json("0.2")]),
    new("flag", "boolean", Enumeration: [Json(true), Json(false)]),
    new("stamp", "timestamp", Enumeration: [Json("2026-11-28T10:00:00.0000000Z")]),
    new("identity", "uuid", Enumeration: [Json("11223344-5566-7788-9900-aabbccddeeff")]),
    new("blob", "binary", Enumeration: [Json("AAEC")]),
    new("node_a", "object", Properties: [new("next", "node_b")]),
    new("node_b", "object", Properties: [new("back", "node_a"), new("caption", "title", Constraints: [Rule("max_length", "10")])]),
    new("nodes", "array", ItemTypeCode: "node_a", Constraints: [Rule("min_items", "0"), Rule("max_items", "3")]),
    new("page", "object", Properties: [new("title", "title", true), new("nodes", "nodes")])
];

static async Task VerifyRejectedAsync(HttpClient client, string connection, string path, string code,
    SchemaTypeInput[] types, CancellationToken token)
{
    var before = await CountsAsync(connection, token).ConfigureAwait(false);
    var invalid = (SchemaTypeInput[][])
    [
        [],
        [new("Bad-Code", "text")],
        [new("text", "unknown")],
        [new("same", "text"), new("same", "integer")],
        [new("array", "array")],
        [new("array", "array", ItemTypeCode: "absent")],
        [new("text", "text", ItemTypeCode: "text")],
        [new("text", "text", Properties: [new("wrong", "text")])],
        [new("object", "object", Properties: [new("missing", "absent")])],
        [new("object", "object", Properties: [new("same", "object"), new("same", "object")])],
        [new("text", "text", Constraints: [Rule("absent", "1")])],
        [new("text", "text", Constraints: [Rule("min_items", "1")])],
        [new("text", "text", Constraints: [Rule("min_length", true)])],
        [new("text", "text", Constraints: [Rule("min_length", "-1")])],
        [new("text", "text", Constraints: [Rule("min_length", "1"), Rule("min_length", "2")])],
        [new("text", "text", Constraints: [Rule("pattern", "[")])],
        [new("text", "text", Constraints: [Rule("pattern", new string('a', 65))])],
        [new("number", "decimal", Constraints: [Rule("multiple_of", "0")])],
        [new("text", "text", Enumeration: [])],
        [new("text", "text", Enumeration: [Json("same"), Json("same")])],
        [new("flag", "boolean", Enumeration: [Json("true")])],
        [new("count", "integer", Enumeration: [Json("9223372036854775808")])],
        [new("amount", "decimal", Enumeration: [Json("0.12345678901234567890123456789")])],
        [new("stamp", "timestamp", Enumeration: [Json("not-a-date")])],
        [new("identity", "uuid", Enumeration: [Json("not-a-uuid")])],
        [new("blob", "binary", Enumeration: [Json("not-base64")])],
        [new("object", "object", Enumeration: [Json("text")])],
        Enumerable.Range(0, 65).Select(index => new SchemaTypeInput("type_" + index, "text")).ToArray(),
        [new("object", "object", Properties: Enumerable.Range(0, 129).Select(index => new SchemaPropertyInput("prop_" + index, "object")).ToArray())],
        [new("text", "text", Enumeration: Enumerable.Range(0, 129).Select(index => Json(index.ToString(CultureInfo.InvariantCulture))).ToArray())],
        [new("text", "text", Enumeration: [Json(new string('a', 255))])]
    ];
    foreach (var candidate in invalid)
    {
        await SendAsync(client, HttpMethod.Post, path + "/versions", new CreateSchemaVersionRequest("3", "3", candidate),
            HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    }
    await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest("Bad-Code", types), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest(code, types), HttpStatusCode.Conflict, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, path + "/versions", new CreateSchemaVersionRequest("1", "2", types), HttpStatusCode.Conflict, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, path + "/versions", new CreateSchemaVersionRequest("999", "3", types), HttpStatusCode.NotFound, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, path + "/versions", new CreateSchemaVersionRequest("0", "3", types), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, path + "/versions/999", null, HttpStatusCode.NotFound, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, path + "/versions/0", null, HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, $"/api/content/models/{Guid.NewGuid():D}", null, HttpStatusCode.NotFound, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, $"/api/content/models/{Guid.NewGuid():D}/versions", new CreateSchemaVersionRequest("1", "1", types),
        HttpStatusCode.NotFound, token).ConfigureAwait(false);
    await RawAsync(client, "/api/content/models", "{\"code\":\"bad\",\"types\":null}", HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await RawAsync(client, "/api/content/models", "{\"code\":\"bad\",\"types\":[null]}", HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await RawAsync(client, "/api/content/models", "{\"code\":\"bad\",\"types\":[{\"code\":\"type\",\"kind\":\"text\",\"constraints\":[null]}]}", HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await RawAsync(client, "/api/content/models", "{\"code\":\"bad\",\"types\":[{\"code\":\"type\",\"kind\":\"object\",\"properties\":[null]}]}", HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest("qa_invalid_" + Guid.NewGuid().ToString("N"),
        [new("text", "text", Constraints: [Rule("pattern", "[")])]), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    var after = await CountsAsync(connection, token).ConfigureAwait(false);
    Ensure(before.OrderBy(value => value.Key).SequenceEqual(after.OrderBy(value => value.Key)), "A rejected schema request committed partial rows.");
    Console.WriteLine("PASS: invalid codes/references/constraints/regex/enums/scalars/bounds/nulls fail with structured errors and roll back all tables.");
}

static async Task VerifySemanticReuseAsync(HttpClient client, CancellationToken token)
{
    var types = (SchemaTypeInput[])
    [
        new("number", "decimal", Constraints: [Rule("minimum", "1"), Rule("maximum", "20")], Enumeration: [Json("1"), Json("2")]),
        new("identity", "uuid", Enumeration: [Json("11223344-5566-7788-9900-aabbccddeeff")]),
        new("stamp", "timestamp", Enumeration: [Json("2026-11-28T10:00:00Z")]),
        new("object", "object", Properties: [new("number", "number"), new("stamp", "stamp")])
    ];
    var first = await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest("qa_semantic_" + Guid.NewGuid().ToString("N"), types),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    var path = $"/api/content/models/{first.GetProperty("modelPublicId").GetGuid():D}/versions";
    var normalized = types.Reverse().Select(type => type.Code switch
    {
        "number" => type with { Constraints = [Rule("maximum", "20.0"), Rule("minimum", "1e0")], Enumeration = [Json("1.0"), Json("2e0")] },
        "identity" => type with { Enumeration = [Json("11223344-5566-7788-9900-AABBCCDDEEFF")] },
        "stamp" => type with { Enumeration = [Json("2026-11-28T13:00:00+03:00")] },
        "object" => type with { Properties = type.Properties!.Reverse().ToArray() },
        _ => type
    }).ToArray();
    var second = await SendAsync(client, HttpMethod.Post, path, new CreateSchemaVersionRequest("1", "1", normalized), HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(Ids(first).OrderBy(value => value.Key).SequenceEqual(Ids(second).OrderBy(value => value.Key)),
        "Equivalent numeric/time/UUID representations or property ordering copied immutable types.");
    var third = await SendAsync(client, HttpMethod.Post, path, new CreateSchemaVersionRequest("2", "2", normalized.Select(type => type.Code == "number"
        ? type with { Enumeration = type.Enumeration!.Reverse().ToArray() } : type).ToArray()), HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(Ids(third)["number"] != Ids(first)["number"] && Ids(third)["object"] != Ids(first)["object"]
        && Ids(third)["stamp"] == Ids(first)["stamp"], "Enumeration ordering was lost or copied unrelated definitions.");
    Console.WriteLine("PASS: equivalent scalar representations and property/rule ordering reuse types while enumeration ordering creates a version.");
}

static async Task VerifyPerformanceAsync(HttpClient client, CancellationToken token)
{
    var timer = Stopwatch.StartNew();
    await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest("qa_perf_enum_" + Guid.NewGuid().ToString("N"),
        [new("number", "integer", Enumeration: Enumerable.Range(1, 80).Select(value => Json(value.ToString(CultureInfo.InvariantCulture))).ToArray())]),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    Console.WriteLine($"PERF: 80 integer enum literals: {timer.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)} seconds.");
    var types = Enumerable.Range(0, 50).Select(index => index == 0 ? new SchemaTypeInput("type_0", "text")
        : new SchemaTypeInput("type_" + index, "object", Properties: [new("first", "type_0"), new("second", "type_0")])).ToArray();
    timer.Restart();
    var created = await SendAsync(client, HttpMethod.Post, "/api/content/models", new CreateSchemaRequest("qa_perf_graph_" + Guid.NewGuid().ToString("N"), types),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    Console.WriteLine($"PERF: 50 types and 98 properties: {timer.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)} seconds.");
    var path = $"/api/content/models/{created.GetProperty("modelPublicId").GetGuid():D}/versions";
    timer.Restart();
    var noChange = await SendAsync(client, HttpMethod.Post, path, new CreateSchemaVersionRequest("1", "1", types), HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(Ids(noChange).OrderBy(value => value.Key).SequenceEqual(Ids(created).OrderBy(value => value.Key)), "A moderate no-op schema copied types.");
    Console.WriteLine($"PERF: 50-type no-op revision: {timer.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)} seconds.");
    timer.Restart();
    var changed = await SendAsync(client, HttpMethod.Post, path, new CreateSchemaVersionRequest("2", "2", types.Select(type => type.Code == "type_0"
        ? type with { Constraints = [Rule("min_length", "1")] } : type).ToArray()), HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(Ids(changed).All(pair => Ids(created)[pair.Key] != pair.Value), "A changed shared leaf did not clone each dependent type.");
    Console.WriteLine($"PERF: 50-type shared-leaf revision: {timer.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)} seconds.");
}

static SchemaRuleInput Rule(string code, object value) => new(code, Json(value));
static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
static Dictionary<string, string> Ids(JsonElement schema) => schema.GetProperty("types").EnumerateArray()
    .ToDictionary(type => type.GetProperty("code").GetString()!, type => type.GetProperty("id").GetString()!);
static JsonElement Type(JsonElement schema, string code) => schema.GetProperty("types").EnumerateArray()
    .Single(type => type.GetProperty("code").GetString() == code);

static async Task<Dictionary<string, long>> LiteralsAsync(string connectionString, Dictionary<string, string> types, CancellationToken token)
{
    await using var connection = new NpgsqlConnection(connectionString);
    await connection.OpenAsync(token).ConfigureAwait(false);
    var sql = "select 'type:' || constraint_code, argument_value_id from content.type_constraint where type_definition_id = @title "
        + "union all select 'enum:' || position, literal_value_id from content.enumeration_item where type_definition_id = @title "
        + "union all select 'prop:' || pc.constraint_code, pc.argument_value_id from content.property_constraint pc "
        + "join content.property_definition pd on pd.id=pc.property_definition_id where pd.owner_type_id=@node";
    await using var command = new NpgsqlCommand(sql, connection);
    command.Parameters.AddWithValue("title", long.Parse(types["title"], CultureInfo.InvariantCulture));
    command.Parameters.AddWithValue("node", long.Parse(types["node_b"], CultureInfo.InvariantCulture));
    await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
    var result = new Dictionary<string, long>();
    while (await reader.ReadAsync(token).ConfigureAwait(false))
    {
        result.Add(reader.GetString(0), reader.GetInt64(1));
    }
    return result;
}

static async Task<Dictionary<string, long>> CountsAsync(string connectionString, CancellationToken token)
{
    await using var connection = new NpgsqlConnection(connectionString);
    await connection.OpenAsync(token).ConfigureAwait(false);
    await using var names = new NpgsqlCommand("select tablename from pg_tables where schemaname='content' order by tablename", connection);
    var tables = new List<string>();
    await using (var reader = await names.ExecuteReaderAsync(token).ConfigureAwait(false))
    {
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            tables.Add(reader.GetString(0));
        }
    }
    var result = new Dictionary<string, long>();
    foreach (var table in tables)
    {
        await using var command = new NpgsqlCommand("select count(*) from content.\"" + table.Replace("\"", "\"\"") + "\"", connection);
        result.Add(table, Convert.ToInt64(await command.ExecuteScalarAsync(token).ConfigureAwait(false), CultureInfo.InvariantCulture));
    }
    return result;
}

static StringContent Body(object body) => new(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    MaxDepth = 256
}), Encoding.UTF8, "application/json");

static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string path, object? body,
    HttpStatusCode expected, CancellationToken token)
{
    using var request = new HttpRequestMessage(method, path);
    if (body is not null)
    {
        request.Content = Body(body);
    }
    using var response = await client.SendAsync(request, token).ConfigureAwait(false);
    return await ReadAsync(response, expected, path, token).ConfigureAwait(false);
}

static async Task<JsonElement> RawAsync(HttpClient client, string path, string body, HttpStatusCode expected, CancellationToken token)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    using var response = await client.SendAsync(request, token).ConfigureAwait(false);
    return await ReadAsync(response, expected, path, token).ConfigureAwait(false);
}

static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected, string path, CancellationToken token)
{
    var text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
    Ensure(response.StatusCode == expected, $"{path}: expected {(int)expected}, received {(int)response.StatusCode}: {text}");
    using var document = JsonDocument.Parse(text);
    if ((int)expected >= 400)
    {
        Ensure(response.Content.Headers.ContentType?.MediaType == "application/problem+json"
            && document.RootElement.GetProperty("status").GetInt32() == (int)expected, "An API error did not use ProblemDetails.");
    }
    return document.RootElement.Clone();
}

static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path, object body, CancellationToken token)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = Body(body) };
    using var response = await client.SendAsync(request, token).ConfigureAwait(false);
    return response.StatusCode;
}

static void Ensure(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
