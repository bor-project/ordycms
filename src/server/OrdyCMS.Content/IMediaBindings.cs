using OrdyCMS.Data.Context;

namespace OrdyCMS.Content;

public sealed record MediaBinding(
    Guid PublicId,
    string Field,
    IReadOnlyList<string> Kinds,
    int? MaxSizeMb);

public interface IMediaBindings
{
    Task BindAsync(
        ContentDbContext database,
        long revisionId,
        IReadOnlyList<MediaBinding> bindings,
        CancellationToken token);

    Task ValidatePublicationAsync(
        ContentDbContext database,
        long revisionId,
        CancellationToken token);
}
