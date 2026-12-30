using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrdyCMS.Api.Content;
using OrdyCMS.Content;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data;
using OrdyCMS.Data.Context;
using OrdyCMS.Data.Entity;

if (args is ["--request-cancellation"])
{
    await RequestCancellationTests.RunAsync().ConfigureAwait(false);
    return;
}

var connectionString = Environment.GetEnvironmentVariable("ORDYCMS_TEST_CONNECTION")
    ?? throw new InvalidOperationException("ORDYCMS_TEST_CONNECTION is required.");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
var token = timeout.Token;
var culture = CultureInfo.GetCultureInfo("ru-RU");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;
var fixture = await CreateFixtureAsync(connectionString, token).ConfigureAwait(false);
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.SetMinimumLevel(LogLevel.Error);
builder.Services.AddProblemDetails();
builder.Services.AddContentApi();
builder.Services.AddContentPersistence(connectionString);
builder.Services.AddContentModule(options =>
{
    options.MaxNodes = 100;
    options.MaxDepth = 64;
    options.MaxChanges = 8;
    options.MaxValuesPerBatch = 8;
    options.MaxPageSize = 100;
    options.MaxBinaryBytes = 32;
    options.MaxTextLength = 64;
});
await using var app = builder.Build();
app.UseExceptionHandler();
app.UseContentApiLimits();
app.MapContentApi();
await app.StartAsync(token).ConfigureAwait(false);
try
{
    var server = app.Services.GetRequiredService<IServer>();
    var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    using var client = new HttpClient { BaseAddress = new Uri(address) };
    await VerifyCatalogAsync(client, fixture, token).ConfigureAwait(false);
    var deep = await SendAsync(client, HttpMethod.Post, "/api/content/items",
        new CreateContentRequest(fixture.ModelVersionId, fixture.RecursiveTypeId, RecursiveInput(35)),
        HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(await CountOriginValuesAsync(connectionString, deep.GetProperty("id").GetString()!, token).ConfigureAwait(false) == 35,
        "Valid logical depth was rejected by the JSON parser or graph builder.");
    await SendAsync(client, HttpMethod.Post, "/api/content/items",
        new CreateContentRequest(fixture.ModelVersionId, fixture.RecursiveTypeId, RecursiveInput(70)),
        HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    Console.WriteLine("PASS: JSON parsing accepts valid deep graphs and the logical node-depth limit rejects excessive nesting.");
    var first = await SendAsync(client, HttpMethod.Post, "/api/content/items", NewPage(fixture), HttpStatusCode.Created, token).ConfigureAwait(false);
    var item = first.GetProperty("contentPublicId").GetGuid();
    Ensure(first.GetProperty("version").GetString() == "1", "The first version was not assigned as a string.");
    var header = await SendAsync(client, HttpMethod.Get, $"/api/content/items/{item:D}", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(header.GetProperty("publicId").GetGuid() == item && header.GetProperty("latestVersion").GetString() == "1"
        && header.GetProperty("activeVersion").ValueKind == JsonValueKind.Null && header.GetProperty("activeSequence").GetString() == "0",
        "The direct content identity endpoint returned incorrect version metadata.");
    await SendAsync(client, HttpMethod.Get, $"/api/content/items/{Guid.NewGuid():D}", null, HttpStatusCode.NotFound, token).ConfigureAwait(false);
    var firstRoot = first.GetProperty("rootValueId").GetString()!;
    var firstRootNode = await NodeAsync(client, item, firstRoot, token).ConfigureAwait(false);
    var widget = Property(firstRootNode, "widget");
    var footer = Property(firstRootNode, "footer");
    var tags = Property(firstRootNode, "tags");
    await VerifyLiteralWireTypesAsync(client, item, firstRootNode, token).ConfigureAwait(false);
    Console.WriteLine("PASS: HTTP creates a typed graph and preserves integer, decimal, boolean and primitive wire values.");

    var second = await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("1", "1",
    [
        new ContentReplacement("/widget/title", Scalar("Changed title")),
        new ContentReplacement("/widget/subtitle", Scalar("Changed subtitle"))
    ]), HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(second.GetProperty("version").GetString() == "2", "The second revision number is incorrect.");
    var secondRoot = await NodeAsync(client, item, second.GetProperty("rootValueId").GetString()!, token).ConfigureAwait(false);
    Ensure(Property(secondRoot, "widget") != widget && Property(secondRoot, "footer") == footer
        && Property(secondRoot, "tags") == tags, "Path copying did not preserve unchanged sibling subtrees.");
    var newWidget = await NodeAsync(client, item, Property(secondRoot, "widget"), token).ConfigureAwait(false);
    Ensure((await NodeAsync(client, item, Property(newWidget, "title"), token).ConfigureAwait(false))
        .GetProperty("literal").GetProperty("value").GetString() == "Changed title", "The changed title was not stored.");
    Ensure(await CountOriginValuesAsync(connectionString, second.GetProperty("id").GetString()!, token).ConfigureAwait(false) == 4,
        "Two disjoint changes cloned a common ancestor more than once or cloned an unchanged subtree.");
    var historical = await SendAsync(client, HttpMethod.Get, Revisions(item) + "/1", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(historical.GetProperty("rootValueId").GetString() == firstRoot, "A later revision changed the historical root.");
    var historicalWidget = await NodeAsync(client, item, widget, token).ConfigureAwait(false);
    Ensure((await NodeAsync(client, item, Property(historicalWidget, "title"), token).ConfigureAwait(false))
        .GetProperty("literal").GetProperty("value").GetString() == "First title", "Historical content was changed.");
    Console.WriteLine("PASS: two edits copy four nodes, clone shared ancestors once and retain historical sibling identifiers.");

    var third = await SendAsync(client, HttpMethod.Post, Revisions(item),
        new CreateRevisionRequest("1", "2", []), HttpStatusCode.Created, token).ConfigureAwait(false);
    Ensure(third.GetProperty("rootValueId").GetString() == firstRoot
        && await CountOriginValuesAsync(connectionString, third.GetProperty("id").GetString()!, token).ConfigureAwait(false) == 0,
        "Restoring an earlier root copied values.");
    var page = await SendAsync(client, HttpMethod.Get, Revisions(item) + "?limit=2", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(page.GetProperty("items").GetArrayLength() == 2 && page.GetProperty("nextCursor").GetString() == "2",
        "Revision keyset pagination returned an incorrect cursor.");
    var lastPage = await SendAsync(client, HttpMethod.Get, Revisions(item) + "?before=2&limit=2", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(lastPage.GetProperty("items").GetArrayLength() == 1
        && lastPage.GetProperty("items")[0].GetProperty("version").GetString() == "1", "Revision pagination skipped history.");
    Console.WriteLine("PASS: restoring a previous root inserts no value nodes and revision pagination preserves history.");

    var foreign = await SendAsync(client, HttpMethod.Post, "/api/content/items", NewPage(fixture), HttpStatusCode.Created, token).ConfigureAwait(false);
    var foreignItem = foreign.GetProperty("contentPublicId").GetGuid();
    var foreignRoot = await NodeAsync(client, foreignItem, foreign.GetProperty("rootValueId").GetString()!, token).ConfigureAwait(false);
    var beforeRejected = await StoredCountsAsync(connectionString, item, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "2", []), HttpStatusCode.Conflict, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "3",
        [new ContentReplacement("/widget/title", Scalar("ab"))]), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "3",
        [new ContentReplacement("/missing", Scalar("Missing"))]), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "3",
        [new ContentReplacement("/widget/~2title", Scalar("Wrong escape"))]), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "3",
    [
        new ContentReplacement("/widget", new ContentValueInput { ReuseValueId = widget }),
        new ContentReplacement("/widget/title", Scalar("Overlapping"))
    ]), HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "3",
        [new ContentReplacement("/widget/title", new ContentValueInput { ReuseValueId = Property(firstRootNode, "count") })]),
        HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, Revisions(item), new CreateRevisionRequest("3", "3",
        [new ContentReplacement("/footer", new ContentValueInput { ReuseValueId = Property(foreignRoot, "footer") })]),
        HttpStatusCode.BadRequest, token).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, $"/api/content/items/{item:D}/values?ids={Property(foreignRoot, "footer")}",
        null, HttpStatusCode.NotFound, token).ConfigureAwait(false);
    Ensure(await StoredCountsAsync(connectionString, item, token).ConfigureAwait(false) == beforeRejected,
        "Rejected requests committed partial versions or values.");
    Console.WriteLine("PASS: invalid constraints, paths, overlapping edits and foreign or mismatched reuse roll back completely.");

    await VerifyBoundsAndErrorsAsync(client, fixture, item, token).ConfigureAwait(false);
    var competing = await Task.WhenAll(
        SendStatusAsync(client, Revisions(item), new CreateRevisionRequest("3", "3",
            [new ContentReplacement("/widget/title", Scalar("Concurrent one"))]), token),
        SendStatusAsync(client, Revisions(item), new CreateRevisionRequest("3", "3",
            [new ContentReplacement("/widget/title", Scalar("Concurrent two"))]), token)).ConfigureAwait(false);
    Ensure(competing.Count(status => status == HttpStatusCode.Created) == 1
        && competing.Count(status => status == HttpStatusCode.Conflict) == 1,
        "Competing writers did not reject the stale expected version.");
    var fourth = await SendAsync(client, HttpMethod.Get, Revisions(item) + "/4", null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(fourth.GetProperty("version").GetString() == "4", "Concurrent writers left an incorrect logical version.");
    Console.WriteLine("PASS: concurrent writers create one next version and reject one stale request.");

    await VerifyActivationsAsync(client, fixture, item, token).ConfigureAwait(false);
    var finalSchema = await SendAsync(client, HttpMethod.Get, "/api/content/model-versions/" + fixture.ModelVersionId,
        null, HttpStatusCode.OK, token).ConfigureAwait(false);
    Ensure(finalSchema.GetProperty("id").GetString() == fourth.GetProperty("modelVersionId").GetString(),
        "Changing active schema selection changed a stored revision's exact schema.");
    Console.WriteLine("PASS: HTTP content API integration checks completed.");
}
finally
{
    await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
}

static ContentDbContext Database(string connectionString) => new(new DbContextOptionsBuilder<ContentDbContext>().UseNpgsql(connectionString).Options);

static async Task<Fixture> CreateFixtureAsync(string connectionString, CancellationToken cancellationToken)
{
    await using var database = Database(connectionString);
    await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    var definition = new ModelDefinition { Code = "api_" + Guid.NewGuid().ToString("N") };
    var model = new ModelVersion { ModelDefinition = definition };
    var kinds = new[] { "text", "integer", "decimal", "boolean", "timestamp", "uuid", "binary", "object", "array" };
    var types = kinds.ToDictionary(kind => kind, kind => new TypeDefinition
    {
        ModelVersion = model, Code = kind + "_value", ValueKindCode = kind
    });
    var page = new TypeDefinition { ModelVersion = model, Code = "page", ValueKindCode = "object" };
    var recursive = new TypeDefinition { ModelVersion = model, Code = "recursive_object", ValueKindCode = "object" };
    var widget = types["object"];
    var properties = new[]
    {
        new PropertyDefinition { OwnerType = widget, ValueType = types["text"], Code = "title", IsRequired = true },
        new PropertyDefinition { OwnerType = widget, ValueType = types["text"], Code = "subtitle", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = widget, Code = "widget", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["text"], Code = "footer", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["integer"], Code = "count", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["decimal"], Code = "amount", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["boolean"], Code = "flag", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["timestamp"], Code = "at", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["uuid"], Code = "token", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["binary"], Code = "payload", IsRequired = true },
        new PropertyDefinition { OwnerType = page, ValueType = types["array"], Code = "tags", IsRequired = true },
        new PropertyDefinition { OwnerType = recursive, ValueType = recursive, Code = "child" }
    };
    database.PropertyDefinitions.AddRange(properties);
    database.ArrayDefinitions.Add(new ArrayDefinition { TypeDefinition = types["array"], ItemType = types["text"] });
    database.TypeConstraints.Add(new TypeConstraint
    {
        TypeDefinition = types["text"], ConstraintCode = "min_length",
        ArgumentValue = new LiteralValue { ValueKindCode = "integer", LiteralInteger = new LiteralInteger { Value = 3 } }
    });
    var enumeration = new TypeEnumeration { TypeDefinition = types["boolean"] };
    database.EnumerationItems.AddRange(
        new EnumerationItem
        {
            TypeDefinition = enumeration, Position = 0,
            LiteralValue = new LiteralValue { ValueKindCode = "boolean", LiteralBoolean = new LiteralBoolean { Value = false } }
        },
        new EnumerationItem
        {
            TypeDefinition = enumeration, Position = 1,
            LiteralValue = new LiteralValue { ValueKindCode = "boolean", LiteralBoolean = new LiteralBoolean { Value = true } }
        });
    database.PropertyConstraints.Add(new PropertyConstraint
    {
        PropertyDefinition = properties.Single(property => property.Code == "amount"), ConstraintCode = "minimum",
        ArgumentValue = new LiteralValue { ValueKindCode = "decimal", LiteralDecimal = new LiteralDecimal { Value = 0m } }
    });
    var allTypes = types.Values.Append(page).Append(recursive).ToArray();
    database.ModelTypes.AddRange(allTypes.Select(type => new ModelType { ModelVersion = model, TypeDefinition = type }));
    database.ModelDefinitions.Add(new ModelDefinition { Code = "empty_" + Guid.NewGuid().ToString("N") });
    await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    var second = new ModelVersion { ModelDefinitionId = definition.Id };
    database.ModelTypes.AddRange(allTypes.Select(type => new ModelType { ModelVersion = second, TypeDefinitionId = type.Id }));
    await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    return new Fixture(definition.PublicId, model.Id.ToString(CultureInfo.InvariantCulture), page.Id.ToString(CultureInfo.InvariantCulture),
        recursive.Id.ToString(CultureInfo.InvariantCulture));
}

static CreateContentRequest NewPage(Fixture fixture) => new(fixture.ModelVersionId, fixture.PageTypeId, new ContentValueInput
{
    Properties = new Dictionary<string, ContentValueInput>
    {
        ["widget"] = new ContentValueInput
        {
            Properties = new Dictionary<string, ContentValueInput> { ["title"] = Scalar("First title"), ["subtitle"] = Scalar("First subtitle") }
        },
        ["footer"] = Scalar("Shared footer"),
        ["count"] = Scalar("9223372036854775807"),
        ["amount"] = Scalar("12345678901234567890.12345678"),
        ["flag"] = Scalar(true),
        ["at"] = Scalar("2026-11-28T16:00:00+03:00"),
        ["token"] = Scalar("efb6deae-91f0-4662-b817-4f8256a33d7d"),
        ["payload"] = Scalar("AQIDBA=="),
        ["tags"] = new ContentValueInput { Items = [Scalar("First tag"), Scalar("Second tag")] }
    }
});

static ContentValueInput Scalar<T>(T value) => new() { Value = JsonSerializer.SerializeToElement(value) };

static ContentValueInput RecursiveInput(int count)
{
    var input = new ContentValueInput { Properties = new Dictionary<string, ContentValueInput>() };
    for (var index = 1; index < count; index++)
    {
        input = new ContentValueInput { Properties = new Dictionary<string, ContentValueInput> { ["child"] = input } };
    }
    return input;
}

static async Task VerifyCatalogAsync(HttpClient client, Fixture fixture, CancellationToken cancellationToken)
{
    var models = await SendAsync(client, HttpMethod.Get, "/api/content/models?limit=1", null, HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(models.GetProperty("items").GetArrayLength() == 1 && models.GetProperty("items")[0].GetProperty("id").ValueKind == JsonValueKind.String,
        "Model IDs were not string encoded.");
    Ensure(models.GetProperty("nextCursor").ValueKind == JsonValueKind.String, "Model pagination did not expose a next cursor.");
    var next = await SendAsync(client, HttpMethod.Get, "/api/content/models?limit=1&after=" + models.GetProperty("nextCursor").GetString(),
        null, HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(next.GetProperty("items")[0].GetProperty("id").GetString() != models.GetProperty("items")[0].GetProperty("id").GetString(),
        "Model cursor repeated a row.");
    var versions = await SendAsync(client, HttpMethod.Get, $"/api/content/models/{fixture.ModelPublicId:D}/versions?limit=1",
        null, HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(versions.GetProperty("items")[0].GetProperty("version").GetString() == "2" && versions.GetProperty("nextCursor").GetString() == "2",
        "Schema version pagination is incorrect.");
    var schema = await SendAsync(client, HttpMethod.Get, "/api/content/model-versions/" + fixture.ModelVersionId,
        null, HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    var types = schema.GetProperty("types").EnumerateArray().ToArray();
    Ensure(types.Length == 11 && types.All(type => type.GetProperty("id").ValueKind == JsonValueKind.String),
        "The exact schema membership was not returned.");
    var text = types.Single(type => type.GetProperty("kind").GetString() == "text");
    Ensure(text.GetProperty("constraints")[0].GetProperty("argument").GetProperty("value").GetString() == "3",
        "Schema integer constraint arguments were not returned losslessly.");
    var pageType = types.Single(type => type.GetProperty("code").GetString() == "page");
    Ensure(pageType.GetProperty("properties").GetArrayLength() == 9, "Page properties were omitted from the schema.");
    var amount = pageType.GetProperty("properties").EnumerateArray().Single(property => property.GetProperty("code").GetString() == "amount");
    Ensure(amount.GetProperty("constraints").GetArrayLength() == 1, "Property constraints were omitted from the schema.");
    var enumeration = types.Single(type => type.GetProperty("kind").GetString() == "boolean").GetProperty("enumeration");
    Ensure(enumeration.GetArrayLength() == 2
        && enumeration[0].GetProperty("value").ValueKind == JsonValueKind.False
        && enumeration[1].GetProperty("value").ValueKind == JsonValueKind.True,
        "Enumeration order or boolean wire types were not preserved.");
    Console.WriteLine("PASS: HTTP schema catalog exposes exact type membership, constraints and keyset cursors.");
}

static async Task VerifyLiteralWireTypesAsync(HttpClient client, Guid item, JsonElement root, CancellationToken cancellationToken)
{
    var names = new[] { "count", "amount", "flag", "at", "token", "payload" };
    var ids = names.Select(name => Property(root, name)).ToArray();
    var nodes = await SendAsync(client, HttpMethod.Get, $"/api/content/items/{item:D}/values?ids={string.Join(',', ids)}",
        null, HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(nodes.GetArrayLength() == names.Length, "Batch values omitted requested primitive nodes.");
    var values = nodes.EnumerateArray().ToDictionary(node => node.GetProperty("id").GetString()!);
    JsonElement Value(string name) => values[Property(root, name)].GetProperty("literal").GetProperty("value");
    Ensure(Value("count").ValueKind == JsonValueKind.String && Value("count").GetString() == "9223372036854775807",
        "Int64 content lost precision in JSON.");
    Ensure(Value("amount").ValueKind == JsonValueKind.String && Value("amount").GetString() == "12345678901234567890.12345678",
        "Decimal content lost precision in JSON.");
    Ensure(Value("flag").ValueKind == JsonValueKind.True, "Boolean content was not a JSON boolean.");
    Ensure(DateTimeOffset.Parse(Value("at").GetString()!, CultureInfo.InvariantCulture).UtcDateTime
        == new DateTime(2026, 11, 28, 13, 0, 0, DateTimeKind.Utc), "Timestamp content did not preserve its instant.");
    Ensure(Value("token").GetString() == "efb6deae-91f0-4662-b817-4f8256a33d7d", "UUID content did not round trip.");
    Ensure(Value("payload").GetString() == "AQIDBA==", "Binary content did not round trip as base64.");
}

static async Task VerifyBoundsAndErrorsAsync(HttpClient client, Fixture fixture, Guid item, CancellationToken cancellationToken)
{
    await SendAsync(client, HttpMethod.Get, "/api/content/items?limit=0", null, HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, "/api/content/items?limit=101", null, HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, "/api/content/model-versions/9223372036854775808", null, HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, "/api/content/model-versions/0", null, HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, Revisions(Guid.NewGuid()), null, HttpStatusCode.NotFound, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, Revisions(item) + "/0", null, HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, $"/api/content/items/{item:D}/values?ids=1,2,3,4,5,6,7,8,9", null,
        HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Get, $"/api/content/items/{item:D}/values", null,
        HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendRawAsync(client, "/api/content/items", "{", HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, "/api/content/items",
        new CreateContentRequest(fixture.ModelVersionId, fixture.PageTypeId, Scalar(new string('x', 2_097_152))),
        HttpStatusCode.RequestEntityTooLarge, cancellationToken).ConfigureAwait(false);
    var tooLong = NewPage(fixture);
    var properties = tooLong.Root.Properties!.ToDictionary(pair => pair.Key, pair => pair.Value);
    properties["footer"] = Scalar(new string('x', 65));
    await SendAsync(client, HttpMethod.Post, "/api/content/items", tooLong with { Root = new ContentValueInput { Properties = properties } },
        HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    properties["footer"] = Scalar("Shared footer");
    properties["amount"] = Scalar("0.12345678901234567890123456789");
    await SendAsync(client, HttpMethod.Post, "/api/content/items", tooLong with { Root = new ContentValueInput { Properties = properties } },
        HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    properties["amount"] = Scalar("12345678901234567890.12345678");
    properties["count"] = Scalar("9223372036854775808");
    await SendAsync(client, HttpMethod.Post, "/api/content/items", tooLong with { Root = new ContentValueInput { Properties = properties } },
        HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    properties["count"] = Scalar("9223372036854775807");
    properties["footer"] = Scalar("Shared footer");
    properties["tags"] = new ContentValueInput { Items = Enumerable.Range(0, 101).Select(index => Scalar("tag" + index)).ToArray() };
    await SendAsync(client, HttpMethod.Post, "/api/content/items", tooLong with { Root = new ContentValueInput { Properties = properties } },
        HttpStatusCode.BadRequest, cancellationToken).ConfigureAwait(false);
    Console.WriteLine("PASS: HTTP returns ProblemDetails for invalid requests, missing IDs, malformed JSON and oversized bodies; unsupported precision is rejected.");
}

static async Task<JsonElement> FindItemAsync(
    HttpClient client,
    Guid item,
    CancellationToken token)
{
    const string firstPage = "/api/content/items?limit=100";
    var path = firstPage;
    while (true)
    {
        var page = await SendAsync(client, HttpMethod.Get, path, null, HttpStatusCode.OK, token).ConfigureAwait(false);
        var selected = page.GetProperty("items").EnumerateArray()
            .SingleOrDefault(value => value.GetProperty("publicId").GetGuid() == item);
        if (selected.ValueKind != JsonValueKind.Undefined)
        {
            return selected;
        }
        if (page.GetProperty("nextCursor").GetString() is not { } cursor)
        {
            throw new InvalidOperationException($"Item {item:D} is missing from the catalog.");
        }
        path = $"{firstPage}&after={cursor}";
    }
}

static async Task VerifyActivationsAsync(HttpClient client, Fixture fixture, Guid item, CancellationToken cancellationToken)
{
    var activationPath = $"/api/content/items/{item:D}/activations";
    var one = await SendAsync(client, HttpMethod.Post, activationPath, new ActivationRequest("1", "0"), HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(one.GetProperty("sequence").GetString() == "1" && one.GetProperty("version").GetString() == "1", "First activation did not select the requested version.");
    await SendAsync(client, HttpMethod.Post, activationPath, new ActivationRequest("4", "1"), HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    var deselected = await SendAsync(client, HttpMethod.Post, activationPath, new ActivationRequest(null, "2"), HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(deselected.GetProperty("sequence").GetString() == "3" && deselected.GetProperty("version").ValueKind == JsonValueKind.Null,
        "Deselection did not append a null activation target.");
    await SendAsync(client, HttpMethod.Post, activationPath, new ActivationRequest("1", "2"), HttpStatusCode.Conflict, cancellationToken).ConfigureAwait(false);
    var selected = await FindItemAsync(client, item, cancellationToken).ConfigureAwait(false);
    Ensure(selected.GetProperty("latestVersion").GetString() == "4"
        && selected.GetProperty("activeSequence").GetString() == "3"
        && selected.GetProperty("activeVersion").ValueKind == JsonValueKind.Null,
        "The latest null activation was ignored or altered version history.");
    var competing = await Task.WhenAll(
        SendStatusAsync(client, activationPath, new ActivationRequest("1", "3"), cancellationToken),
        SendStatusAsync(client, activationPath, new ActivationRequest("4", "3"), cancellationToken)).ConfigureAwait(false);
    Ensure(competing.Count(status => status == HttpStatusCode.OK) == 1
        && competing.Count(status => status == HttpStatusCode.Conflict) == 1,
        "Competing activations did not reject one stale expected sequence.");
    var finalDeselection = await SendAsync(client, HttpMethod.Post, activationPath, new ActivationRequest(null, "4"),
        HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(finalDeselection.GetProperty("sequence").GetString() == "5", "Competing activations consumed an extra logical sequence.");
    Console.WriteLine("PASS: concurrent activation requests append one selection and reject one stale sequence.");
    var modelPath = $"/api/content/models/{fixture.ModelPublicId:D}/activations";
    await SendAsync(client, HttpMethod.Post, modelPath, new ActivationRequest("1", "0"), HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, modelPath, new ActivationRequest(null, "1"), HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    await SendAsync(client, HttpMethod.Post, modelPath, new ActivationRequest("2", "1"), HttpStatusCode.Conflict, cancellationToken).ConfigureAwait(false);
    Console.WriteLine("PASS: explicit content and schema activation history supports deselection and expected-sequence conflicts.");
}

static string Revisions(Guid item) => $"/api/content/items/{item:D}/revisions";

static string Property(JsonElement node, string code) => node.GetProperty("properties").EnumerateArray()
    .Single(property => property.GetProperty("code").GetString() == code).GetProperty("valueId").GetString()!;

static async Task<JsonElement> NodeAsync(HttpClient client, Guid item, string id, CancellationToken cancellationToken)
{
    var result = await SendAsync(client, HttpMethod.Get, $"/api/content/items/{item:D}/values?ids={id}", null,
        HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
    Ensure(result.GetArrayLength() == 1, "A single-value batch did not return exactly one node.");
    return result[0].Clone();
}

static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string path, object? body,
    HttpStatusCode expected, CancellationToken cancellationToken)
{
    using var request = new HttpRequestMessage(method, path);
    if (body is not null)
    {
        request.Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
            MaxDepth = 256
        }), Encoding.UTF8, "application/json");
    }
    using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
    return await ReadResponseAsync(response, expected, $"{method} {path}", cancellationToken).ConfigureAwait(false);
}

static async Task<JsonElement> SendRawAsync(HttpClient client, string path, string body,
    HttpStatusCode expected, CancellationToken cancellationToken)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, path)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };
    using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
    return await ReadResponseAsync(response, expected, $"POST {path}", cancellationToken).ConfigureAwait(false);
}

static async Task<JsonElement> ReadResponseAsync(HttpResponseMessage response, HttpStatusCode expected,
    string request, CancellationToken cancellationToken)
{
    var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    Ensure(response.StatusCode == expected, $"{request}: expected {(int)expected}, received {(int)response.StatusCode}: {text}");
    using var document = JsonDocument.Parse(text);
    if ((int)expected >= 400)
    {
        Ensure(response.Content.Headers.ContentType?.MediaType == "application/problem+json"
            && document.RootElement.GetProperty("status").GetInt32() == (int)expected, "An error did not use structured ProblemDetails.");
    }
    return document.RootElement.Clone();
}

static async Task<HttpStatusCode> SendStatusAsync(HttpClient client, string path, object body, CancellationToken cancellationToken)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, path)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
            MaxDepth = 256
        }), Encoding.UTF8, "application/json")
    };
    using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
    return response.StatusCode;
}

static async Task<long> CountOriginValuesAsync(string connectionString, string revision, CancellationToken cancellationToken)
{
    await using var database = Database(connectionString);
    var id = long.Parse(revision, CultureInfo.InvariantCulture);
    return await database.DataValues.LongCountAsync(value => value.ContentRevisionId == id, cancellationToken).ConfigureAwait(false);
}

static async Task<(int Revisions, int Values)> StoredCountsAsync(string connectionString, Guid item, CancellationToken cancellationToken)
{
    await using var database = Database(connectionString);
    var revisionCount = await database.ContentRevisions.CountAsync(value => value.ContentItem.PublicId == item, cancellationToken).ConfigureAwait(false);
    var valueCount = await database.DataValues.CountAsync(value => value.ContentRevision.ContentItem.PublicId == item, cancellationToken).ConfigureAwait(false);
    return (revisionCount, valueCount);
}

static void Ensure(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

internal sealed record Fixture(Guid ModelPublicId, string ModelVersionId, string PageTypeId, string RecursiveTypeId);
