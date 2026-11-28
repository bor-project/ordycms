using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

internal sealed class ContentReplacementTree
{
    public Dictionary<string, ContentReplacementTree> Children { get; } = new(StringComparer.Ordinal);

    public ContentValueInput? Replacement { get; private set; }

    public static ContentReplacementTree Create(IReadOnlyList<ContentReplacement>? changes, ContentOptions options)
    {
        if (changes is null || changes.Count > options.MaxChanges)
        {
            throw Invalid("Changes must be provided within the configured limit.");
        }
        var root = new ContentReplacementTree();
        foreach (var change in changes)
        {
            if (change is null || change.Path is null || change.Value is null)
            {
                throw Invalid("Each replacement requires a path and value.");
            }
            var tokens = Decode(change.Path);
            if (tokens.Length > options.MaxDepth)
            {
                throw Invalid("A replacement path exceeds the configured depth limit.");
            }
            var node = root;
            foreach (var token in tokens)
            {
                if (node.Replacement is not null)
                {
                    throw Invalid("Replacement paths must not overlap.");
                }
                if (!node.Children.TryGetValue(token, out var child))
                {
                    child = new ContentReplacementTree();
                    node.Children.Add(token, child);
                }
                node = child;
            }
            if (node.Replacement is not null || node.Children.Count != 0)
            {
                throw Invalid("Replacement paths must be distinct and must not overlap.");
            }
            node.Replacement = change.Value;
        }
        return root;
    }

    private static string[] Decode(string path)
    {
        if (path.Length == 0)
        {
            return [];
        }
        if (path[0] != '/')
        {
            throw Invalid("Replacement paths must use JSON Pointer syntax.");
        }
        return path[1..].Split('/').Select(DecodeToken).ToArray();
    }

    private static string DecodeToken(string token)
    {
        var decoded = new System.Text.StringBuilder(token.Length);
        for (var index = 0; index < token.Length; index++)
        {
            if (token[index] != '~')
            {
                decoded.Append(token[index]);
                continue;
            }
            index++;
            if (index >= token.Length || token[index] is not ('0' or '1'))
            {
                throw Invalid("Replacement paths contain an invalid JSON Pointer escape.");
            }
            decoded.Append(token[index] == '0' ? '~' : '/');
        }
        return decoded.ToString();
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
