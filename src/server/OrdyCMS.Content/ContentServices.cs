using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using OrdyCMS.Content.Contracts;

namespace OrdyCMS.Content;

public interface IContentReader
{
    Task<ContentPage<ModelSummaryDto>> ListModelsAsync(string? after, int limit, CancellationToken cancellationToken);
    Task<ContentPage<ModelVersionDto>> ListModelVersionsAsync(Guid publicId, string? before, int limit, CancellationToken cancellationToken);
    Task<ModelSchemaDto> GetModelVersionAsync(string id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SharedAreaDto>> ListSharedAreasAsync(string id, CancellationToken token);
    Task<ContentPage<ContentItemDto>> ListItemsAsync(
        string? after,
        int limit,
        CancellationToken cancellationToken,
        bool sitesOnly = false);
    Task<ContentItemDto> GetItemAsync(Guid publicId, CancellationToken cancellationToken);
    Task<ContentPage<ContentRevisionDto>> ListRevisionsAsync(Guid publicId, string? before, int limit, CancellationToken cancellationToken);
    Task<ContentRevisionDto> GetRevisionAsync(Guid publicId, string version, CancellationToken cancellationToken);
    Task<IReadOnlyList<ContentValueDto>> GetValuesAsync(Guid publicId, IReadOnlyList<string> ids, CancellationToken cancellationToken);
}

public interface IContentWriter
{
    Task<ContentRevisionDto> CreateAsync(CreateContentRequest request, CancellationToken cancellationToken);
    Task<ContentRevisionDto> ReviseAsync(Guid publicId, CreateRevisionRequest request, CancellationToken cancellationToken);
    Task<ActivationDto> ActivateContentAsync(Guid publicId, ActivationRequest request, CancellationToken cancellationToken);
    Task<ActivationDto> ActivateModelAsync(Guid publicId, ActivationRequest request, CancellationToken cancellationToken);
}

public sealed class ContentOptions
{
    public int MaxNodes { get; set; } = 1_000;
    public int MaxDepth { get; set; } = 64;
    public int MaxChanges { get; set; } = 100;
    public int MaxValuesPerBatch { get; set; } = 100;
    public int MaxPageSize { get; set; } = 100;
    public int MaxBinaryBytes { get; set; } = 1_048_576;
    public int MaxTextLength { get; set; } = 1_048_576;
    public int MaxSchemaTypes { get; set; } = 128;
    public int MaxSchemaProperties { get; set; } = 128;
    public int MaxSchemaElements { get; set; } = 2048;
    public int MaxSchemaEnumValues { get; set; } = 128;
    public int MaxSchemaPatternLength { get; set; } = 4096;
    public long MaxRequestBytes { get; set; } = 2_097_152;
}

public enum ContentError
{
    InvalidRequest,
    NotFound,
    Conflict
}

public sealed class ContentRequestException : Exception
{
    /// <summary>
    /// ctor
    /// </summary>
    public ContentRequestException(ContentError error, string message) : base(message)
    {
        Error = error;
    }

    public ContentError Error { get; }
}

public static class ContentModuleExtensions
{
    public static IServiceCollection AddContentModule(this IServiceCollection services, Action<ContentOptions>? configure = null)
    {
        var options = services.AddOptions<ContentOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }
        options.Validate(value => value.MaxNodes > 0 && value.MaxDepth > 0 && value.MaxChanges > 0
            && value.MaxValuesPerBatch > 0 && value.MaxPageSize > 0 && value.MaxBinaryBytes > 0
            && value.MaxTextLength > 0 && value.MaxRequestBytes > 0, "Content limits must be positive.").ValidateOnStart();
        options.Validate(value => value.MaxDepth <= 256, "Content depth limit must not exceed 256.");
        options.Validate(value => value.MaxSchemaTypes > 0 && value.MaxSchemaProperties > 0 && value.MaxSchemaElements > 0
            && value.MaxSchemaEnumValues > 0 && value.MaxSchemaPatternLength > 0, "Schema limits must be positive.");
        services.AddSchemaAuthoring();
        services.AddScoped<IContentReader, ContentReader>();
        services.AddScoped<IContentWriter, ContentWriter>();
        services.AddScoped<IContentRemovalWriter, ContentRemovalWriter>();
        return services;
    }
}

internal static class ContentIdentifiers
{
    public static long Positive(string? value, string name)
    {
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, $"{name} must be a positive integer string.");
        }
        return number;
    }

    public static long NonNegative(string? value, string name)
    {
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 0)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, $"{name} must be a nonnegative integer string.");
        }
        return number;
    }

    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
}
