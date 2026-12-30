using System.Text.Json;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

internal static class FieldControlValidator
{
    private static readonly IReadOnlyDictionary<string, Type> Properties = typeof(FieldDefinition)
        .GetProperties()
        .Where(property => property.Name != nameof(FieldDefinition.Kind))
        .ToDictionary(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name), property => property.PropertyType);

    internal static void Validate(FieldType type)
    {
        if (string.IsNullOrWhiteSpace(type.Kind) || string.IsNullOrWhiteSpace(type.Name) || type.Controls is null)
        {
            throw new InvalidOperationException("A field type requires a kind, name and controls.");
        }

        var keys = new HashSet<string>();
        var positions = new HashSet<(string Tab, int Order)>();
        foreach (var control in type.Controls)
        {
            if (control is null || string.IsNullOrWhiteSpace(control.Key) || !keys.Add(control.Key))
            {
                throw new InvalidOperationException($"Field type '{type.Kind}' has a missing or duplicate control key.");
            }
            var position = (control.Tab, control.Order);
            if (control.Tab is not ("basic" or "additional") || !positions.Add(position))
            {
                throw new InvalidOperationException($"Invalid tab or duplicate position for '{type.Kind}.{control.Key}'.");
            }
            if (string.IsNullOrWhiteSpace(control.Label) || control.Min > control.Max || !Compatible(control))
            {
                throw new InvalidOperationException($"Invalid editor '{control.Editor}' or limits for '{type.Kind}.{control.Key}'.");
            }
        }
        if (!keys.Contains("name") || !keys.Contains("code"))
        {
            throw new InvalidOperationException($"Field type '{type.Kind}' must include name and code.");
        }

        foreach (var control in type.Controls)
        {
            ValidateCondition(control.When, control.Key, keys);
            if (control.Editor is not ("select" or "multiselect"))
            {
                if (control.Choices is not null)
                {
                    throw new InvalidOperationException($"Only select controls accept choices: '{type.Kind}.{control.Key}'.");
                }
                continue;
            }

            if (control.Choices is not { Count: > 0 })
            {
                throw new InvalidOperationException($"Missing choices for '{type.Kind}.{control.Key}'.");
            }
            var values = new HashSet<string>();
            foreach (var choice in control.Choices)
            {
                if (choice is null || choice.Value is null || string.IsNullOrWhiteSpace(choice.Label) || !values.Add(choice.Value))
                {
                    throw new InvalidOperationException($"Invalid or duplicate choice for '{type.Kind}.{control.Key}'.");
                }
                ValidateCondition(choice.When, control.Key, keys);
            }
        }
    }

    private static bool Compatible(FieldControl control)
    {
        if (!Properties.TryGetValue(control.Key, out var property))
        {
            return false;
        }
        return control.Editor switch
        {
            "checkbox" => property == typeof(bool),
            "multiselect" => property == typeof(IReadOnlyList<string>),
            "pairs" => control.Key == "pairs",
            "value" => control.Key == "initial",
            "number" or "text" or "textarea" or "email" or "date" or "select" => property == typeof(string),
            _ => false
        };
    }

    private static void ValidateCondition(
        FieldCondition? condition,
        string key,
        HashSet<string> keys)
    {
        if (condition is null)
        {
            return;
        }
        if (condition.Key == key || !keys.Contains(condition.Key) || condition.Values is not { Count: > 0 })
        {
            throw new InvalidOperationException($"Invalid visibility condition for '{key}'.");
        }
    }
}
