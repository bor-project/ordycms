using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Contracts;
using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

internal static class WidgetNesting
{
    private const int MaxParents = 128;
    private const int MaxWidgetDepth = 8;

    public static async Task ValidateParentsAsync(
        ContentDbContext database,
        Blueprint input,
        Guid? ownerId,
        CancellationToken token)
    {
        var parents = input.AllowedParents ?? [];
        if (!input.IsPrivate)
        {
            if (parents.Count != 0)
            {
                throw Invalid("Чтобы ограничить родителей, включите приватность виджета.");
            }
            return;
        }
        if (input.Kind != "widget")
        {
            throw Invalid("Приватность доступна только для виджетов.");
        }
        if (parents.Count is < 1 or > MaxParents || parents.Distinct().Count() != parents.Count
            || parents.Any(id => id == Guid.Empty || id == ownerId))
        {
            throw Invalid("Выберите от 1 до 128 разных родителей. Сам виджет выбрать нельзя.");
        }
        var ids = parents.ToArray();
        var prefix = BlueprintCompiler.ModelPrefix("widget");
        var count = await database.ModelDefinitions.AsNoTracking()
            .Where(model => ids.Contains(model.PublicId) && model.Code.StartsWith(prefix))
            .CountAsync(model => model.ModelVersions.Any(version => version.ModelDesign != null
                && version.ModelDesign.RootNode.DesignEdgeParents.Any(edge => edge.MemberName == "blueprint")), token)
            .ConfigureAwait(false);
        if (count != ids.Length)
        {
            throw Invalid("Выберите родителей из каталога виджетов.");
        }
    }

    public static void ValidateTree(
        Blueprint root,
        Guid? ownerId,
        ContentOptions limits)
    {
        var path = new HashSet<Guid>();
        if (ownerId.HasValue)
        {
            path.Add(ownerId.Value);
        }
        var remaining = limits.MaxSchemaElements;
        Visit(root, ownerId, 0);

        void Visit(
            Blueprint parent,
            Guid? parentId,
            int depth)
        {
            var level = parent.Kind == "widget" ? depth + 1 : depth;
            if (level > MaxWidgetDepth)
            {
                throw Invalid("Сократите вложенность до 8 уровней виджетов.");
            }
            if (--remaining < 0)
            {
                throw Invalid("Сократите число вложенных виджетов и списков.");
            }
            foreach (var child in BlueprintCompiler.Rules(parent))
            {
                var target = child.Target!;
                if (target.IsPrivate && (parent.Kind != "widget" || !parentId.HasValue
                    || target.AllowedParents?.Contains(parentId.Value) != true))
                {
                    var message = $"Виджет «{target.Name}» приватный. Выберите его внутри разрешённого родителя.";
                    throw Invalid(message);
                }
                if (!path.Add(child.PublicId))
                {
                    var message = $"Виджет «{target.Name}» вложен сам в себя. Уберите его из списка.";
                    throw Invalid(message);
                }
                Visit(target, child.PublicId, level);
                path.Remove(child.PublicId);
            }
        }
    }

    private static ContentRequestException Invalid(string message) => new(ContentError.InvalidRequest, message);
}
