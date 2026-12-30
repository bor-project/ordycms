using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using OrdyCMS.Content.Contracts;

internal static class FieldDefinitionScenarios
{
    private const string Fields = "/api/content/fields";

    internal static async Task RunAsync(HttpClient client, CancellationToken token)
    {
        var prefix = $"test_{Guid.NewGuid():N}_";
        FieldDefinition New(string kind) => new() { Name = kind, Code = prefix + kind, Kind = kind };

        var text = New("text") with { Min = "1", Max = "2", Pattern = "^a+$", Initial = "aa", Required = true };
        var number = New("number") with { Format = "decimal", Step = "0.01", Min = "-1.2", Max = "1.5", Initial = "0.1" };
        var options = New("options") with { Pairs = [["Начало", "start"], ["Конец", "end"]], Initial = "end" };
        var date = New("date") with { Format = "datetime-local", Interval = "15", Initial = "2024-02-29T10:15" };
        var point = New("point") with { Initial = "30.3,59.9", Precision = "6" };
        var media = New("media") with { MediaTypes = ["image", "video"], Many = true, ManyMin = "1", ManyMax = "4" };
        var flag = New("flag") with { Initial = "false" };
        var json = New("json") with { JsonSchema = """{"type":"object"}""", Initial = "{}" };
        var email = New("email") with { Initial = "mail@example.org" };
        var rich = New("rich") with { Headings = "h2-h4", Links = true };
        var code = New("code") with { Language = "c#", LineNumbers = true };

        var invalid = new FieldDefinition[]
        {
            New("unsupported"), text with { Code = "Invalid" }, text with { ReadRole = "unknown" },
            text with { Timezone = "site" }, text with { Initial = "aaa" }, text with { Initial = "bb" }, text with { Pattern = "[" },
            number with { Step = "0" }, number with { Format = "int" }, number with { Max = "0" },
            date with { Initial = "2025-02-29T10:15" }, flag with { Initial = "yes" },
            options with { Pairs = [["A", "end"], ["B", "end"]] }, options with { Initial = "missing" },
            point with { Initial = "0,-91" }, media with { MediaTypes = ["video", "video"] }, media with { ManyMin = "5" },
            media with { MediaTypes = ["unknown"] }, media with { MaxSizeMb = "0" }, media with { MaxSizeMb = "21" },
            media with { MaxSizeMb = "1.5" }, text with { MaxSizeMb = "1" },
            json with { Initial = "[" }, json with { JsonSchema = "[]" }, email with { Initial = "mail" },
            rich with { Headings = "h7" }, code with { Language = "unsupported" }
        };
        await RejectAsync(client, invalid, token).ConfigureAwait(false);

        var textPin = await CreateAsync(client, text, token).ConfigureAwait(false);
        var numberPin = await CreateAsync(client, number, token).ConfigureAwait(false);
        var bindings = new Dictionary<string, FieldReference>();
        var members = new Dictionary<string, string> { ["text"] = textPin, ["number"] = numberPin };
        foreach (var field in new[] { options, date, point, media, flag, json, email, rich, code })
        {
            var pin = await CreateAsync(client, field, token).ConfigureAwait(false);
            if (field.Kind is "options" or "flag" or "email")
            {
                members[field.Kind] = pin;
            }
            if (field.Kind is "email" or "date" or "json" or "point")
            {
                var parts = pin.Split('@');
                var publicId = Guid.Parse(parts[0]);
                bindings[field.Kind] = new FieldReference(publicId, parts[1]);
            }
        }

        await CheckListValuesAsync(client, prefix, members, token).ConfigureAwait(false);
        var schema = Schema(prefix, bindings);
        var model = await PostAsync<ModelSchemaDto>(client, "/api/content/models", schema, HttpStatusCode.Created, token)
            .ConfigureAwait(false);
        await CheckValuesAsync(client, model, token).ConfigureAwait(false);
        var page = $"{model.ModelPublicId:D}@1:page";
        var widget = $"{model.ModelPublicId:D}@1:widget";
        var relationship = New("relationship") with { Targets = [page, widget], MaxDepth = "3" };
        var relationPin = await CreateAsync(client, relationship, token).ConfigureAwait(false);
        var join = New("join") with { Targets = [widget], ReverseField = relationPin };
        var slug = New("slug") with { Source = textPin };
        var computed = New("computed") with { Source = numberPin, Operation = "sum" };
        foreach (var field in new[] { join, slug, computed })
        {
            await CreateAsync(client, field, token).ConfigureAwait(false);
        }
        var title = new FieldListRule(textPin, "1", "1");
        var amount = new FieldListRule(numberPin, "1", "2");
        var article = new FieldListRule(page);
        var block = new FieldListRule(widget);
        var missing = new FieldListRule($"{Guid.NewGuid():D}@1");
        var list = New("list") with { Min = "2", Max = "3", Rules = [title, amount], Sortable = true };
        var invalidRules = new FieldDefinition[]
        {
            join with { ReverseField = textPin }, slug with { Source = numberPin }, computed with { Source = textPin },
            relationship with { Targets = [textPin] }, relationship with { Targets = [page, page] },
            list with { Rules = [] }, list with { Rules = [missing] }, list with { Rules = [title, title] },
            list with { Min = "1", Max = "1" }, list with { Min = "4", Max = "" },
            list with { Rules = [amount with { Min = "-1" }] }, list with { Rules = [article] },
            list with { Level = 1, Rules = [block] }, list with { Level = 2, Rules = [article] }
        };
        await RejectAsync(client, invalidRules, token).ConfigureAwait(false);
        var listPin = await CreateAsync(client, list, token).ConfigureAwait(false);
        var pages = list with { Level = 1, Rules = [article], Code = prefix + "pages" };
        var widgets = list with { Level = 2, Rules = [block], Code = prefix + "widgets" };
        await CreateAsync(client, pages, token).ConfigureAwait(false);
        await CreateAsync(client, widgets, token).ConfigureAwait(false);
        var nested = new FieldListRule(listPin);
        var group = list with { Code = prefix + "group", Rules = [nested], Nested = true, Depth = "2" };
        var groupPin = await CreateAsync(client, group, token).ConfigureAwait(false);
        var tooDeep = new FieldListRule(groupPin);
        var invalidGroups = new[] { group with { Nested = false }, group with { Rules = [tooDeep] } };
        await RejectAsync(client, invalidGroups, token).ConfigureAwait(false);
        var cycle = list with { Nested = true, Rules = [tooDeep] };
        var request = new CreateFieldVersionRequest("1", "1", cycle);
        var id = listPin.Split('@')[0];
        var path = $"{Fields}/{id}/versions";
        await PostAsync<JsonElement>(client, path, request, HttpStatusCode.BadRequest, token).ConfigureAwait(false);
        Console.WriteLine("PASS: 16 field kinds, scalar and list values, pinned references, quotas, depth and indirect cycles.");
    }

    private static async Task CheckListValuesAsync(
        HttpClient client,
        string prefix,
        Dictionary<string, string> members,
        CancellationToken token)
    {
        var rules = members.Values.Select(id => new FieldListRule(id)).ToArray();
        var list = new FieldDefinition { Name = "Rows", Kind = "list", Code = prefix + "rows", Rules = rules };
        var created = await PostAsync<FieldSummary>(client, Fields, list, HttpStatusCode.Created, token).ConfigureAwait(false);
        var reference = new FieldReference(created.PublicId, created.LatestVersion);
        var bound = new FormField("rows", "Rows", FieldRef: reference);
        var tag = new FormField("type", "Type");
        var value = new FormField("value", "Value");
        var pageForm = Form("page", "document", [bound]);
        var rowForm = Form("row", "element", [tag, value]);
        var designer = new Designer([pageForm, rowForm], [], [], []);
        var keys = members.Values.Select(id => JsonSerializer.SerializeToElement(id)).ToArray();
        var type = new SchemaTypeInput("type", "text", Enumeration: keys);
        var text = new SchemaTypeInput("text", "text");
        var typeProperty = new SchemaPropertyInput("type", "type", true);
        var valueProperty = new SchemaPropertyInput("value", "text", true);
        var row = new SchemaTypeInput("row", "object", Properties: [typeProperty, valueProperty]);
        var rows = new SchemaTypeInput("rows", "array", "row");
        var rowsProperty = new SchemaPropertyInput("rows", "rows", true);
        var page = new SchemaTypeInput("page", "object", Properties: [rowsProperty]);
        var schema = new CreateSchemaRequest(list.Code, [type, text, row, rows, page], designer);
        var model = await PostAsync<ModelSchemaDto>(client, "/api/content/models", schema, HttpStatusCode.Created, token)
            .ConfigureAwait(false);
        var pageId = model.Types.Single(item => item.Code == "page").Id;
        var invalid = new (string Kind, string Value)[]
        {
            ("text", "ab"), ("text", "aaa"), ("text", ""), ("number", "1.51"), ("number", "bad"),
            ("options", "other"), ("flag", "1"), ("email", "unknown")
        };
        var first = Row("text", "a");
        foreach (var (kind, input) in invalid)
        {
            var next = Row(kind, input);
            await SaveAsync([first, next], HttpStatusCode.BadRequest).ConfigureAwait(false);
        }
        var second = Row("text", "aa");
        var number = Row("number", "1.5");
        var flag = Row("flag", "false");
        var choice = Row("options", "end");
        var email = Row("email", "mail@example.org");
        await SaveAsync([first, second, number, flag, choice, email], HttpStatusCode.Created).ConfigureAwait(false);

        static FormType Form(string code, string role, FormField[] fields)
        {
            var group = new FormGroup("Properties", fields);
            var tab = new FormTab("Data", [group]);
            return new FormType(code, code, role, [], [], [tab]);
        }

        ContentValueInput Row(string kind, string input)
        {
            var pin = members[kind];
            var content = new Dictionary<string, ContentValueInput>
            {
                ["type"] = new() { Value = JsonSerializer.SerializeToElement(pin) },
                ["value"] = new() { Value = JsonSerializer.SerializeToElement(input) }
            };
            return new ContentValueInput { Properties = content };
        }

        Task<JsonElement> SaveAsync(ContentValueInput[] items, HttpStatusCode expected)
        {
            var values = new ContentValueInput { Items = items };
            var map = new Dictionary<string, ContentValueInput> { ["rows"] = values };
            var root = new ContentValueInput { Properties = map };
            var request = new CreateContentRequest(model.Id, pageId, root);
            return PostAsync<JsonElement>(client, "/api/content/items", request, expected, token);
        }
    }

    private static async Task CheckValuesAsync(
        HttpClient client,
        ModelSchemaDto model,
        CancellationToken token)
    {
        var page = model.Types.Single(type => type.Code == "page");
        var data = new Dictionary<string, string>
        {
            ["email"] = "missing-domain", ["json"] = "{", ["date"] = "2024-02-31T12:15", ["point"] = "12,91"
        };
        var inputs = new Dictionary<string, ContentValueInput>();
        var root = new ContentValueInput { Properties = inputs };
        var request = new CreateContentRequest(model.Id, page.Id, root);
        const string path = "/api/content/items";
        foreach (var (name, value) in data)
        {
            var invalid = JsonSerializer.SerializeToElement(value);
            inputs[name] = new ContentValueInput { Value = invalid };
            await PostAsync<JsonElement>(client, path, request, HttpStatusCode.BadRequest, token).ConfigureAwait(false);
            inputs.Clear();
        }
        foreach (var (name, value) in new Dictionary<string, string>
        {
            ["email"] = "mail@example.org", ["json"] = "{}", ["date"] = "2024-02-29T12:15", ["point"] = "12,90"
        })
        {
            var valid = JsonSerializer.SerializeToElement(value);
            inputs[name] = new ContentValueInput { Value = valid };
        }
        await PostAsync<ContentRevisionDto>(client, path, request, HttpStatusCode.Created, token).ConfigureAwait(false);
    }

    private static CreateSchemaRequest Schema(string prefix, Dictionary<string, FieldReference> bindings)
    {
        var fields = bindings.Select(entry => new FormField(entry.Key, entry.Key, FieldRef: entry.Value)).ToArray();
        var group = new FormGroup("Properties", fields);
        var tab = new FormTab("Data", [group]);
        var properties = bindings.Keys.Select(key => new SchemaPropertyInput(key, "text")).ToArray();
        var text = new SchemaTypeInput("text", "text");
        var page = new SchemaTypeInput("page", "object", Properties: properties);
        var widget = new SchemaTypeInput("widget", "object");
        var document = new FormType("page", "Page", "document", [], [], [tab]);
        var element = new FormType("widget", "Widget", "element", [], [], []);
        var designer = new Designer([document, element], [], [], []);
        var code = prefix + "pages";
        return new CreateSchemaRequest(code, [page, widget, text], designer);
    }

    private static async Task<string> CreateAsync(
        HttpClient client,
        FieldDefinition field,
        CancellationToken token)
    {
        var created = await PostAsync<FieldSummary>(client, Fields, field, HttpStatusCode.Created, token).ConfigureAwait(false);
        var expected = JsonSerializer.SerializeToElement(field);
        var actual = JsonSerializer.SerializeToElement(created.Latest);
        if (!JsonElement.DeepEquals(expected, actual))
        {
            var error = $"Field settings changed on round trip for {field.Kind}.";
            throw new InvalidOperationException(error);
        }
        return $"{created.PublicId:D}@{created.LatestVersion}";
    }

    private static async Task RejectAsync(
        HttpClient client,
        IEnumerable<FieldDefinition> invalid,
        CancellationToken token)
    {
        foreach (var field in invalid)
        {
            var code = $"{field.Code}_{Guid.NewGuid():N}";
            var request = field with { Code = code };
            await PostAsync<JsonElement>(client, Fields, request, HttpStatusCode.BadRequest, token).ConfigureAwait(false);
        }
    }

    private static async Task<T> PostAsync<T>(
        HttpClient client,
        string path,
        object request,
        HttpStatusCode expected,
        CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync(path, request, token).ConfigureAwait(false);
        if (response.StatusCode != expected)
        {
            var message = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            var error = $"{path} expected {expected}, received {response.StatusCode} for {request}. {message}";
            throw new InvalidOperationException(error);
        }
        return await response.Content.ReadFromJsonAsync<T>(token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Empty response from the field definition endpoint.");
    }
}
