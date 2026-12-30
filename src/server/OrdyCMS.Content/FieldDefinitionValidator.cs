using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Npgsql;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static partial class FieldDefinitionValidator
{
    private const NumberStyles CoordinateFormat = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite
        | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
    private static readonly string[] Times = ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"];
    private static readonly string[] Timestamps = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"];

    public static async Task ValidateAsync(
        ContentDbContext database,
        Guid? publicId,
        FieldDefinition field,
        ContentOptions options,
        CancellationToken token)
    {
        if (field is null)
        {
            throw Invalid("Укажите настройки поля.");
        }
        FormCompiler.Label(field.Name);
        var code = field.Code;
        var validCode = !string.IsNullOrEmpty(code) && code.Length <= 128 - FieldStore.Prefix.Length
            && code[0] is >= 'a' and <= 'z'
            && code.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
        Require(validCode, "Начните код API с латинской буквы. Используйте до 117 строчных букв, цифр и подчёркиваний.");
        ValidateSettings(field, options);
        var initial = field.Initial ?? "";
        switch (field.Kind)
        {
            case "text":
            case "email":
                await ValidateTextAsync(database, field, initial, options, token).ConfigureAwait(false);
                break;
            case "number":
                ValidateNumber(field, initial, options);
                break;
            case "flag":
                var flagStyle = field.FlagStyle is null or "switch" or "checkbox" or "radio";
                Require(flagStyle, "Выберите способ ввода.");
                var flagValue = initial is "" or "true" or "false";
                Require(flagValue, "Выберите логическое значение.");
                break;
            case "date":
                ValidateDate(field, initial);
                break;
            case "options":
                ValidatePairs(field, initial, options);
                break;
            case "point":
                ValidatePoint(field, initial);
                break;
            case "json":
                ValidateJson(database, field.JsonSchema, true);
                ValidateJson(database, initial, false);
                break;
            case "code":
                var supported = field.Language is null or "javascript" or "typescript" or "html"
                    or "css" or "sql" or "c#" or "python" or "markdown";
                Require(supported, "Выберите язык кода.");
                break;
            case "rich":
                var levels = field.Headings is null or "none" or "h2-h4" or "h2-h6" or "h1-h6";
                Require(levels, "Выберите уровни заголовков.");
                break;
            case "media":
                var media = field.MediaTypes ?? [];
                var known = BuiltInFieldTypes.MediaKinds;
                var validMedia = media.Count <= known.Count && media.All(known.Contains)
                    && media.Distinct().Count() == media.Count;
                Require(validMedia, "Выберите разные допустимые форматы медиа.");
                if (!string.IsNullOrEmpty(field.MaxSizeMb))
                {
                    var allowed = int.TryParse(field.MaxSizeMb, NumberStyles.None, CultureInfo.InvariantCulture, out var size)
                        && size is >= 1 and <= BuiltInFieldTypes.MaxMediaSizeMb;
                    var message = $"Укажите размер файла от 1 до {BuiltInFieldTypes.MaxMediaSizeMb} МиБ.";
                    Require(allowed, message);
                }
                break;
            case "slug":
            case "computed":
            case "join":
            case "relationship":
            case "list":
                await ValidateReferencesAsync(database, publicId, field, options, token).ConfigureAwait(false);
                break;
            default:
                throw Invalid("Выберите тип поля.");
        }
    }

    internal static bool NeedsScalarCheck(FieldDefinition field) =>
        field.Kind is "email" or "date" or "json" or "point"
        || field.Required && field.Kind is "text" or "rich" or "code" or "slug";

    internal static void ValidateScalar(ContentDbContext database, FieldDefinition field, string input)
    {
        if (input.Length == 0 || field.Required && string.IsNullOrWhiteSpace(input))
        {
            if (field.Required)
            {
                var message = $"Заполните поле «{field.Name}».";
                throw Invalid(message);
            }
            return;
        }

        switch (field.Kind)
        {
            case "email":
                ValidateEmail(input);
                break;
            case "date":
                ValidateDate(field, input);
                break;
            case "json":
                ValidateJson(database, input, false);
                break;
            case "point":
                ValidatePoint(field, input);
                break;
        }
    }

    internal static async Task ValidateListValuesAsync(
        ContentDbContext database,
        FieldDefinition field,
        IReadOnlyList<string> values,
        ContentOptions options,
        CancellationToken token)
    {
        var text = field.Kind is "text" or "email";
        var minimum = text && !string.IsNullOrEmpty(field.Min) ? Whole(field.Min) : 0;
        var maximum = text && !string.IsNullOrEmpty(field.Max) ? Whole(field.Max) : options.MaxTextLength;
        var choices = field.Pairs?.Select(pair => pair[1]).ToHashSet(StringComparer.Ordinal);
        var distinct = new HashSet<string>();
        foreach (var value in values)
        {
            token.ThrowIfCancellationRequested();
            if (!distinct.Add(value))
            {
                continue;
            }

            ValidateScalar(database, field, value);
            if (value.Length == 0)
            {
                continue;
            }
            switch (field.Kind)
            {
                case "text":
                case "email":
                    ValidateLength(value, minimum, maximum);
                    break;
                case "number":
                    ValidateNumber(field, value, options);
                    break;
                case "flag":
                    var validFlag = value is "true" or "false";
                    Require(validFlag, "Выберите логическое значение элемента списка.");
                    break;
                case "options":
                    var validOption = choices is not null && choices.Contains(value);
                    Require(validOption, "Выберите вариант перечисления для элемента списка.");
                    break;
            }
        }
        distinct.Remove(string.Empty);
        if (distinct.Count > 0 && !string.IsNullOrEmpty(field.Pattern))
        {
            var inputs = distinct.ToArray();
            var matches = await MatchesAsync(database, field.Pattern, inputs, token).ConfigureAwait(false);
            Require(matches, "Значение элемента списка не соответствует шаблону.");
        }
    }

    private static void ValidateSettings(FieldDefinition field, ContentOptions options)
    {
        var validRoles = field.ReadRole is (null or "all" or "editor" or "admin")
            && field.CreateRole is (null or "editor" or "admin")
            && field.EditRole is (null or "editor" or "admin");
        Require(validRoles, "Выберите права доступа к полю.");
        if (!string.IsNullOrEmpty(field.Validator))
        {
            FormCompiler.Label(field.Validator);
        }
        var values = new[]
        {
            field.Initial, field.Placeholder, field.JsonSchema, field.Pattern, field.ManyMin, field.ManyMax, field.Depth
        };
        foreach (var value in values)
        {
            var valid = value is null || value.Length <= options.MaxTextLength && !value.Contains('\0');
            Require(valid, "Сократите текст настройки поля и уберите нулевые символы.");
        }
        var kind = field.Kind;
        var relevant = (kind is "number" or "date" or "text" || string.IsNullOrEmpty(field.Format))
            && (kind is "text" or "email" || string.IsNullOrEmpty(field.Autocomplete))
            && (kind == "number" || string.IsNullOrEmpty(field.Step))
            && (kind == "date" || string.IsNullOrEmpty(field.Timezone) && string.IsNullOrEmpty(field.Interval))
            && (kind == "flag" || string.IsNullOrEmpty(field.FlagStyle))
            && (kind == "options" || string.IsNullOrEmpty(field.Appearance))
            && (kind == "rich" || string.IsNullOrEmpty(field.Headings))
            && (kind == "point" || string.IsNullOrEmpty(field.Precision) && string.IsNullOrEmpty(field.CoordFormat))
            && (kind == "code" || string.IsNullOrEmpty(field.Language))
            && (kind == "media" || string.IsNullOrEmpty(field.MaxSizeMb))
            && (kind == "json" || string.IsNullOrEmpty(field.JsonSchema))
            && (kind is "relationship" or "join" || string.IsNullOrEmpty(field.MaxDepth) && string.IsNullOrEmpty(field.Filter))
            && (kind == "relationship" || string.IsNullOrEmpty(field.VersionMode))
            && (kind == "join" || string.IsNullOrEmpty(field.Sort))
            && (kind == "computed" || string.IsNullOrEmpty(field.Operation))
            && (kind == "list" || string.IsNullOrEmpty(field.Depth) && !field.Nested && !field.Repeats && !field.StaticItems);
        Require(relevant, "Уберите настройки, которые относятся к другому типу поля.");
        var virtualField = kind is "computed" or "join";
        var noDefault = virtualField || field.Kind is "list" or "slug" or "relationship" or "media";
        var validDefault = !noDefault || string.IsNullOrEmpty(field.Initial);
        Require(validDefault, "Уберите значение по умолчанию для этого типа.");
        var validRange = field.Kind is "text" or "email" or "number" or "date" or "list"
            || string.IsNullOrEmpty(field.Min) && string.IsNullOrEmpty(field.Max);
        Require(validRange, "Уберите границы значений для этого типа.");
        var validPattern = field.Kind == "text" || string.IsNullOrEmpty(field.Pattern);
        Require(validPattern, "Задайте регулярное выражение для текстового поля.");
        var validReferences = (field.Kind == "list" || field.Rules is null or { Count: 0 })
            && (field.Kind is "relationship" or "join" || field.Targets is null or { Count: 0 })
            && (field.Kind is "computed" or "slug" || string.IsNullOrEmpty(field.Source))
            && (field.Kind == "join" || string.IsNullOrEmpty(field.ReverseField))
            && (field.Kind == "options" || field.Pairs is null or { Count: 0 })
            && (field.Kind == "media" || field.MediaTypes is null or { Count: 0 });
        Require(validReferences, "Уберите лишние ссылки и варианты для выбранного типа.");
        if (field.Many)
        {
            var multiple = field.Kind is "text" or "number" or "options" or "media" or "relationship";
            Require(multiple, "Для этого типа допустимо одно значение.");
            var min = string.IsNullOrEmpty(field.ManyMin) ? "0" : field.ManyMin;
            Bounds(min, field.ManyMax);
        }
    }

    private static async Task ValidateTextAsync(
        ContentDbContext database,
        FieldDefinition field,
        string initial,
        ContentOptions options,
        CancellationToken token)
    {
        var email = field.Kind == "email";
        if (!email)
        {
            var format = field.Format is null or "short" or "long";
            Require(format, "Выберите режим ввода текста.");
        }
        var complete = field.Autocomplete is null or "off" or "on"
            || (email ? field.Autocomplete == "email" : field.Autocomplete is "name" or "organization" or "tel" or "url");
        Require(complete, "Выберите вариант автозаполнения.");
        var minimum = string.IsNullOrEmpty(field.Min) ? 0 : Whole(field.Min);
        var maximum = string.IsNullOrEmpty(field.Max) ? options.MaxTextLength : Whole(field.Max);
        var range = minimum <= maximum && maximum <= options.MaxTextLength;
        Require(range, "Проверьте границы длины текста.");
        if (initial.Length != 0)
        {
            ValidateLength(initial, minimum, maximum);
            if (email)
            {
                ValidateEmail(initial);
            }
        }
        var pattern = field.Pattern;
        if (string.IsNullOrEmpty(pattern))
        {
            return;
        }
        var patternFits = pattern.Length <= options.MaxSchemaPatternLength;
        Require(patternFits, "Сократите регулярное выражение.");
        var values = new[] { initial };
        var matches = await MatchesAsync(database, pattern, values, token).ConfigureAwait(false);
        var validDefault = initial.Length == 0 || matches;
        Require(validDefault, "Значение по умолчанию не соответствует шаблону.");
    }

    private static void ValidateLength(string value, int minimum, int maximum)
    {
        var length = value.EnumerateRunes().Count();
        var lengthInRange = length >= minimum && length <= maximum;
        Require(lengthInRange, "Проверьте длину текста.");
    }

    private static async Task<bool> MatchesAsync(
        ContentDbContext database,
        string pattern,
        string[] values,
        CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(2000);
        try
        {
            var query = (FormattableString)$"""
                SELECT bool_and(item ~ {pattern}) AS "Value" FROM unnest({values}) values_to_check(item)
                """;
            return await database.Database.SqlQuery<bool>(query).SingleAsync(limit.Token).ConfigureAwait(false);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InvalidRegularExpression)
        {
            LogInvalid(database, exception);
            throw Invalid("Исправьте регулярное выражение.");
        }
        catch (OperationCanceledException exception) when (!token.IsCancellationRequested)
        {
            LogInvalid(database, exception);
            throw Invalid("Проверка заняла слишком много времени. Упростите регулярное выражение.");
        }
    }

    private static void ValidateEmail(string input)
    {
        var parts = input.Split('@');
        var valid = parts.Length == 2 && parts[0].Length > 0 && !input.Any(char.IsWhiteSpace)
            && parts[1].Contains('.') && !parts[1].StartsWith('.') && !parts[1].EndsWith('.');
        Require(valid, "Укажите адрес электронной почты с доменом.");
    }

    private static void ValidateNumber(FieldDefinition field, string initial, ContentOptions options)
    {
        var format = field.Format is null or "int" or "decimal";
        Require(format, "Выберите формат числа.");
        var kind = field.Format == "decimal" ? "decimal" : "integer";
        var step = field.Step ?? "1";
        var increment = Number(step);
        var positive = increment > 0;
        Require(positive, "Укажите положительный шаг.");
        var minimum = string.IsNullOrEmpty(field.Min) ? decimal.MinValue : Number(field.Min);
        var maximum = string.IsNullOrEmpty(field.Max) ? decimal.MaxValue : Number(field.Max);
        var range = minimum <= maximum;
        Require(range, "Максимальное значение меньше минимального. Исправьте границы.");
        if (initial.Length != 0)
        {
            var value = Number(initial);
            var withinRange = value >= minimum && value <= maximum;
            Require(withinRange, "Значение выходит за границы.");
        }

        decimal Number(string value)
        {
            var element = JsonSerializer.SerializeToElement(value);
            var literal = ContentScalarValues.Create(kind, element, options);
            return literal.LiteralInteger?.Value ?? literal.LiteralDecimal!.Value;
        }
    }

    private static void ValidateDate(FieldDefinition field, string initial)
    {
        var formats = field.Format switch
        {
            "time" => Times,
            "datetime-local" => Timestamps,
            "month" => ["yyyy-MM"],
            "date" or null => ["yyyy-MM-dd"],
            _ => throw Invalid("Выберите формат даты.")
        };
        var timezone = field.Timezone is null or "site" or "user" or "UTC" or "select";
        Require(timezone, "Выберите часовой пояс.");
        var interval = field.Interval is null or "1" or "5" or "15" or "30" or "60";
        Require(interval, "Выберите интервал времени.");
        var minimum = string.IsNullOrEmpty(field.Min) ? DateTime.MinValue : Parse(field.Min);
        var maximum = string.IsNullOrEmpty(field.Max) ? DateTime.MaxValue : Parse(field.Max);
        var range = minimum <= maximum;
        Require(range, "Проверьте границы даты и времени.");
        if (initial.Length != 0)
        {
            var value = Parse(initial);
            var withinRange = value >= minimum && value <= maximum;
            Require(withinRange, "Значение выходит за границы.");
        }

        DateTime Parse(string value)
        {
            var parsed = DateTime.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var result);
            Require(parsed, "Укажите дату и время в выбранном формате.");
            return result;
        }
    }

    private static void ValidatePairs(FieldDefinition field, string initial, ContentOptions options)
    {
        var appearance = field.Appearance is null or "select" || field.Appearance == (field.Many ? "checks" : "radio");
        Require(appearance, "Выберите способ отображения перечисления.");
        var pairs = field.Pairs;
        if (pairs is not { Count: > 0 } || pairs.Count > options.MaxSchemaEnumValues)
        {
            throw Invalid("Проверьте количество вариантов.");
        }
        var codes = new HashSet<string>();
        foreach (var pair in pairs)
        {
            if (pair is not { Length: 2 })
            {
                throw Invalid("Для каждого варианта укажите подпись и значение.");
            }
            FormCompiler.Label(pair[0]);
            var code = pair[1];
            var valid = !string.IsNullOrWhiteSpace(code) && code.Length <= options.MaxTextLength
                && code == code.Trim() && !code.Contains('\0') && codes.Add(code);
            Require(valid, "Заполните разные значения вариантов без пробелов по краям.");
        }
        var supplied = initial.Length == 0 || codes.Contains(initial);
        Require(supplied, "Выберите значение по умолчанию из перечисления.");
    }

    private static void ValidatePoint(FieldDefinition field, string initial)
    {
        var format = field.CoordFormat is null or "decimal" or "dms";
        Require(format, "Выберите формат координат.");
        var precision = field.Precision ?? "6";
        var digits = Whole(precision);
        var precisionFits = digits <= 8;
        Require(precisionFits, "Укажите от 0 до 8 знаков после запятой.");
        if (initial.Length != 0)
        {
            var parts = initial.Split(',');
            var valid = parts.Length == 2 && Coordinate(parts[0], 180) && Coordinate(parts[1], 90);
            Require(valid, "Укажите долготу от −180 до 180 и широту от −90 до 90 через запятую.");
        }

        static bool Coordinate(string input, int bound) =>
            decimal.TryParse(input, CoordinateFormat, CultureInfo.InvariantCulture, out var result)
            && result >= -bound && result <= bound;
    }

    private static void ValidateJson(ContentDbContext database, string? value, bool schema)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }
        try
        {
            using var document = JsonDocument.Parse(value);
            var kind = document.RootElement.ValueKind;
            var schemaValid = !schema || kind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False;
            Require(schemaValid, "Укажите объект или логическое значение JSON Schema.");
        }
        catch (JsonException exception)
        {
            LogInvalid(database, exception);
            var error = schema ? "Проверьте синтаксис JSON Schema." : "Проверьте синтаксис JSON.";
            throw Invalid(error);
        }
    }

    private static void LogInvalid(ContentDbContext database, Exception exception)
    {
        var factory = database.GetService<ILoggerFactory>();
        var logger = factory.CreateLogger("OrdyCMS.Content.FieldDefinitionValidator");
        logger.LogWarning(exception, "Invalid field setting.");
    }

    private static int Whole(string? value)
    {
        var valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result);
        Require(valid, "Укажите целое число от нуля.");
        return result;
    }

    private static (int Minimum, int Maximum) Bounds(string? minimum, string? maximum)
    {
        var min = Whole(minimum);
        var max = string.IsNullOrEmpty(maximum) ? int.MaxValue : Whole(maximum);
        var range = max >= 1 && max >= min;
        Require(range, "Увеличьте максимум или уменьшите минимум элементов.");
        return (min, max);
    }

    private static void Require(bool valid, string message)
    {
        if (!valid)
        {
            throw Invalid(message);
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
