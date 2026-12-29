using System.Text.Json.Serialization;

namespace OrdyCMS.Content.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WidgetCondition(string Source, string Value, string Field, string Effect);
