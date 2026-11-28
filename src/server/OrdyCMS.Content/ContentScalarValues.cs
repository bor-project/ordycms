using System.Globalization;
using System.Text.Json;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Content;

internal static class ContentScalarValues
{
    public static LiteralValue Create(string kind, JsonElement value, ContentOptions options)
    {
        var literal = new LiteralValue { ValueKindCode = kind };
        switch (kind)
        {
            case "text":
                literal.LiteralText = new LiteralText { Value = String(value, options) };
                break;
            case "integer":
                literal.LiteralInteger = new LiteralInteger { Value = Integer(value, options) };
                break;
            case "decimal":
                literal.LiteralDecimal = new LiteralDecimal { Value = Decimal(value, options) };
                break;
            case "boolean":
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    throw Invalid("A boolean value is required.");
                }
                literal.LiteralBoolean = new LiteralBoolean { Value = value.GetBoolean() };
                break;
            case "uuid":
                if (!Guid.TryParse(String(value, options), out var uuid))
                {
                    throw Invalid("A valid UUID value is required.");
                }
                literal.LiteralUuid = new LiteralUuid { Value = uuid };
                break;
            case "timestamp":
                literal.LiteralTimestamp = new LiteralTimestamp { Value = Timestamp(value, options) };
                break;
            case "binary":
                literal.LiteralBinary = new LiteralBinary { Value = Binary(value, options) };
                break;
            default:
                throw Invalid("The scalar type is unsupported.");
        }
        return literal;
    }

    private static string String(JsonElement value, ContentOptions options)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid("A string value is required.");
        }
        var text = value.GetString()!;
        if (text.Length > options.MaxTextLength)
        {
            throw Invalid("The scalar value exceeds the configured text limit.");
        }
        return text;
    }

    private static long Integer(JsonElement value, ContentOptions options)
    {
        var number = Normalize(Number(value, options));
        if (number.Power < 0 || number.Digits.Length + number.Power > 19)
        {
            throw Invalid("The integer cannot be represented as a signed 64-bit value.");
        }
        var text = (number.Negative ? "-" : "") + number.Digits + new string('0', (int)number.Power);
        if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result))
        {
            throw Invalid("The integer cannot be represented as a signed 64-bit value.");
        }
        return result;
    }

    private static decimal Decimal(JsonElement value, ContentOptions options)
    {
        var text = Number(value, options);
        var normalized = Normalize(text);
        if (normalized.Digits == "0")
        {
            return 0m;
        }
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
            || normalized != Normalize(result.ToString("G29", CultureInfo.InvariantCulture)))
        {
            throw Invalid("The decimal cannot be represented exactly by the supported decimal type.");
        }
        return result;
    }

    private static string Number(JsonElement value, ContentOptions options)
    {
        var text = value.ValueKind switch
        {
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.String => String(value, options),
            _ => throw Invalid("A numeric value is required.")
        };
        if (text.Length > options.MaxTextLength || !HasNumberSyntax(text))
        {
            throw Invalid("A valid JSON number or numeric string is required.");
        }
        return text;
    }

    private static bool HasNumberSyntax(string text)
    {
        var index = text.StartsWith('-') ? 1 : 0;
        if (index >= text.Length)
        {
            return false;
        }
        if (text[index] == '0')
        {
            index++;
        }
        else
        {
            if (text[index] is < '1' or > '9')
            {
                return false;
            }
            while (index < text.Length && text[index] is >= '0' and <= '9')
            {
                index++;
            }
        }
        if (index < text.Length && text[index] == '.')
        {
            index++;
            var start = index;
            while (index < text.Length && text[index] is >= '0' and <= '9')
            {
                index++;
            }
            if (index == start)
            {
                return false;
            }
        }
        if (index < text.Length && text[index] is 'e' or 'E')
        {
            index++;
            if (index < text.Length && text[index] is '+' or '-')
            {
                index++;
            }
            var start = index;
            while (index < text.Length && text[index] is >= '0' and <= '9')
            {
                index++;
            }
            if (index == start)
            {
                return false;
            }
        }
        return index == text.Length;
    }

    private static NumberParts Normalize(string text)
    {
        var negative = text[0] == '-';
        var unsigned = negative ? text[1..] : text;
        var exponentIndex = unsigned.IndexOfAny(['e', 'E']);
        var significand = exponentIndex < 0 ? unsigned : unsigned[..exponentIndex];
        var decimalIndex = significand.IndexOf('.');
        var fraction = decimalIndex < 0 ? 0 : significand.Length - decimalIndex - 1;
        var digits = significand.Replace(".", "", StringComparison.Ordinal).TrimStart('0');
        if (digits.Length == 0)
        {
            return new NumberParts(false, "0", 0);
        }
        var exponent = exponentIndex < 0 ? 0L : Exponent(unsigned.AsSpan(exponentIndex + 1));
        var trimmed = digits.TrimEnd('0');
        return new NumberParts(negative, trimmed, exponent - fraction + digits.Length - trimmed.Length);
    }

    private static long Exponent(ReadOnlySpan<char> text)
    {
        if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent)
            || exponent is < int.MinValue or > int.MaxValue)
        {
            throw Invalid("The numeric exponent is outside the supported range.");
        }
        return exponent;
    }

    private static DateTime Timestamp(JsonElement value, ContentOptions options)
    {
        var text = String(value, options);
        var hasOffset = text.EndsWith('Z') || (text.Length >= 6 && text[^6] is '+' or '-' && text[^3] == ':');
        if (!hasOffset || !value.TryGetDateTimeOffset(out var timestamp))
        {
            throw Invalid("An ISO 8601 timestamp with an explicit timezone is required.");
        }
        var utc = timestamp.UtcDateTime;
        if (utc == DateTime.MinValue || utc == DateTime.MaxValue || utc.Ticks % 10 != 0)
        {
            throw Invalid("The timestamp must have finite microsecond precision.");
        }
        return utc;
    }

    private static byte[] Binary(JsonElement value, ContentOptions options)
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid("A base64 string value is required.");
        }
        var text = value.GetString()!;
        var maximumEncodedLength = ((long)options.MaxBinaryBytes + 2) / 3 * 4;
        if (text.Length > maximumEncodedLength || text.Length % 4 != 0 || text.Any(char.IsWhiteSpace))
        {
            throw Invalid("A base64 value within the configured binary limit is required.");
        }
        var buffer = new byte[text.Length / 4 * 3];
        if (!Convert.TryFromBase64String(text, buffer, out var length) || length > options.MaxBinaryBytes)
        {
            throw Invalid("A base64 value within the configured binary limit is required.");
        }
        return buffer.AsSpan(0, length).ToArray();
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);

    private sealed record NumberParts(bool Negative, string Digits, long Power);
}
