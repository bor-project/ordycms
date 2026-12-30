using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OrdyCMS.Content;
using OrdyCMS.Data.Media;

namespace OrdyCMS.Media;

internal sealed class MediaWriter : IMediaWriter
{
    private readonly MediaDbContext _database;
    private readonly IMediaFiles _files;
    private readonly IMediaReader _reader;
    private readonly ILogger<MediaWriter> _logger;

    /// <summary>
    /// ctor
    /// </summary>
    public MediaWriter(
        MediaDbContext database,
        IMediaFiles files,
        IMediaReader reader,
        ILogger<MediaWriter> logger)
    {
        _database = database;
        _files = files;
        _reader = reader;
        _logger = logger;
    }

    public async Task<MediaInfo> SaveAsync(
        Guid? publicId,
        MediaUpload upload,
        CancellationToken token)
    {
        if (publicId is null && upload.Source is null)
        {
            throw new ContentRequestException(ContentError.InvalidRequest, "Выберите файл для загрузки.");
        }
        if (publicId.HasValue && upload.FolderId.HasValue)
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Для смены папки откройте файл и выберите «Переместить».");
        }
        var alt = upload.Alt?.Trim() ?? "";
        var name = upload.Name?.Trim();
        if (name?.Length > 160 || alt.Length > 500 || name?.Any(char.IsControl) == true || alt.Contains('\0'))
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Проверьте название и описание. В названии допускается до 160 символов, в описании до 500.");
        }
        var fileName = upload.FileName ?? "";
        var stored = upload.Source is null ? null :
            await _files.SaveAsync(upload.Source, fileName, token).ConfigureAwait(false);
        var committing = false;
        try
        {
            await using var tx = await _database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var revision = publicId.HasValue
                ? await NextAsync(publicId.Value, upload, token).ConfigureAwait(false)
                : NewRevision(fileName);
            if (upload.FolderId.HasValue)
            {
                await MediaFolders.PlaceNewAsync(_database, revision.Asset, upload.FolderId.Value, token).ConfigureAwait(false);
            }
            if (stored is not null)
            {
                revision.Blob = new MediaBlob
                {
                    StorageKey = stored.Key,
                    Sha256 = stored.Sha256,
                    FileName = stored.FileName,
                    Size = stored.Size,
                    Kind = stored.Kind,
                    MimeType = stored.MimeType
                };
            }
            if (name is not null)
            {
                revision.Name = name;
            }
            if (upload.Alt is not null)
            {
                revision.Alt = alt;
            }
            if (string.IsNullOrWhiteSpace(revision.Name))
            {
                throw new ContentRequestException(ContentError.InvalidRequest, "Введите название файла.");
            }
            _database.Revisions.Add(revision);
            await _database.SaveChangesAsync(token).ConfigureAwait(false);
            var id = publicId ?? revision.Asset.PublicId;
            var version = MediaNumbers.Format(revision.Version);
            var result = await _reader.GetAsync(id, version, false, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            committing = true;
            await tx.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return result;
        }
        finally
        {
            if (stored is not null && !committing)
            {
                await DiscardAsync(stored.Key).ConfigureAwait(false);
            }
        }
    }

    private static MediaRevision NewRevision(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName).Trim();
        if (name.Length > 160)
        {
            var end = char.IsHighSurrogate(name[159]) ? 159 : 160;
            name = name[..end];
        }
        var asset = new MediaAsset { PublicId = Guid.NewGuid() };
        return new MediaRevision { Asset = asset, Version = 1, Name = name, Alt = "" };
    }

    private async Task<MediaRevision> NextAsync(
        Guid publicId,
        MediaUpload upload,
        CancellationToken token)
    {
        var basis = MediaNumbers.Parse(upload.BaseVersion);
        var expected = MediaNumbers.Parse(upload.ExpectedLatestVersion);
        var state = await LockAsync(publicId, token).ConfigureAwait(false);
        if (state.Latest != expected)
        {
            throw MediaNumbers.Changed();
        }
        var previous = await _database.Revisions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.AssetId == state.Id && row.Version == basis, token).ConfigureAwait(false)
            ?? throw MediaNumbers.Missing();
        return new MediaRevision
        {
            AssetId = state.Id,
            Version = state.Latest + 1,
            BlobId = previous.BlobId,
            Name = previous.Name,
            Alt = previous.Alt
        };
    }

    private async Task DiscardAsync(Guid key)
    {
        try
        {
            await _files.DiscardAsync(key, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Cannot discard unreferenced media file {StorageKey}", key);
        }
    }

    public async Task<MediaInfo> PublishAsync(
        Guid publicId,
        PublishMedia request,
        CancellationToken token)
    {
        var expected = MediaNumbers.Parse(request.ExpectedSequence, true);
        var version = request.Version is null ? default(long?) : MediaNumbers.Parse(request.Version);
        await using var tx = await _database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var state = await LockAsync(publicId, token).ConfigureAwait(false);
        if (state.Sequence != expected)
        {
            throw MediaNumbers.Changed();
        }
        var blob = version is null ? null : await _database.Revisions.AsNoTracking()
            .Where(row => row.AssetId == state.Id && row.Version == version)
            .Select(row => row.Blob).SingleOrDefaultAsync(token).ConfigureAwait(false)
            ?? throw MediaNumbers.Missing();
        await MediaBindings.CheckUsagesAsync(_database, state.Id, blob, token).ConfigureAwait(false);
        var publication = new MediaPublication
        {
            AssetId = state.Id,
            Sequence = state.Sequence + 1,
            Version = version
        };
        _database.Publications.Add(publication);
        await _database.SaveChangesAsync(token).ConfigureAwait(false);
        var result = await _reader.GetAsync(publicId, request.Version, false, token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
        return result;
    }

    public async Task RemoveAsync(
        Guid publicId,
        RemoveMedia request,
        CancellationToken token)
    {
        var latest = MediaNumbers.Parse(request.ExpectedLatestVersion);
        var sequence = MediaNumbers.Parse(request.ExpectedSequence, true);
        await using var tx = await _database.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        var state = await LockAsync(publicId, token).ConfigureAwait(false);
        if (state.Latest != latest || state.Sequence != sequence)
        {
            throw MediaNumbers.Changed();
        }
        await MediaBindings.CheckUsagesAsync(_database, state.Id, null, token).ConfigureAwait(false);
        var removal = new MediaRemoval { AssetId = state.Id };
        _database.Removals.Add(removal);
        await _database.SaveChangesAsync(token).ConfigureAwait(false);
        await tx.CommitAsync(token).ConfigureAwait(false);
    }

    private sealed record State(long Id, long Latest, long Sequence);

    private async Task<State> LockAsync(Guid publicId, CancellationToken token)
    {
        var ids = new[] { publicId };
        await MediaBindings.LockAsync(_database, ids, token).ConfigureAwait(false);
        return await _database.Assets.Where(row => row.PublicId == publicId && row.Removal == null)
            .Select(row => new State(row.Id, row.Revisions.Max(entry => entry.Version),
                row.Publications.Max(entry => (long?)entry.Sequence) ?? 0))
            .SingleOrDefaultAsync(token).ConfigureAwait(false) ?? throw MediaNumbers.Missing();
    }
}
