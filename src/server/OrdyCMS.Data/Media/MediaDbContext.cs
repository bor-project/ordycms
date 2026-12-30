using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using OrdyCMS.Data.PostgreSql;

namespace OrdyCMS.Data.Media;

public sealed class MediaDbContext : DbContext
{
    /// <summary>
    /// ctor
    /// </summary>
    public MediaDbContext(DbContextOptions<MediaDbContext> options) : base(options)
    {
    }

    public DbSet<MediaAsset> Assets => Set<MediaAsset>();
    public DbSet<MediaBlob> Blobs => Set<MediaBlob>();
    public DbSet<MediaRevision> Revisions => Set<MediaRevision>();
    public DbSet<MediaPublication> Publications => Set<MediaPublication>();
    public DbSet<MediaRemoval> Removals => Set<MediaRemoval>();
    public DbSet<MediaReference> References => Set<MediaReference>();
    public DbSet<MediaFolder> Folders => Set<MediaFolder>();
    public DbSet<MediaFolderRevision> FolderRevisions => Set<MediaFolderRevision>();
    public DbSet<MediaFolderRemoval> FolderRemovals => Set<MediaFolderRemoval>();
    public DbSet<MediaPlacement> Placements => Set<MediaPlacement>();

    public static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        options.ReplaceService<IMigrationsSqlGenerator, ContentMigrationsSqlGenerator>();
        options.UseNpgsql(connectionString, postgres =>
            postgres.MigrationsHistoryTable("__EFMigrationsHistory", "media_migrations"));
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("media");
        builder.UseIdentityAlwaysColumns();
        var asset = builder.Entity<MediaAsset>();
        asset.ToTable("asset");
        asset.HasIndex(row => row.PublicId).IsUnique();

        var blob = builder.Entity<MediaBlob>();
        blob.ToTable("blob", table =>
        {
            table.HasCheckConstraint("positive_size", "size > 0");
            table.HasCheckConstraint("sha256_length", "octet_length(sha256) = 32");
        });
        blob.Property(row => row.MimeType).HasMaxLength(100);
        blob.Property(row => row.FileName).HasMaxLength(255);
        blob.Property(row => row.Kind).HasMaxLength(32);
        blob.HasIndex(row => row.StorageKey).IsUnique();

        var revision = builder.Entity<MediaRevision>();
        revision.ToTable("revision", table =>
        {
            table.HasCheckConstraint("positive_version", "version > 0");
            table.HasCheckConstraint("name_required", "btrim(name) <> ''");
        });
        revision.HasAlternateKey(row => new { row.AssetId, row.Version });
        revision.Property(row => row.Name).HasMaxLength(160);
        revision.Property(row => row.Alt).HasMaxLength(500);
        revision.Property(row => row.CreatedAt).HasDefaultValueSql("now()");
        revision.HasOne(row => row.Asset).WithMany(row => row.Revisions).HasForeignKey(row => row.AssetId);
        revision.HasOne(row => row.Blob).WithMany().HasForeignKey(row => row.BlobId);

        var publication = builder.Entity<MediaPublication>();
        publication.ToTable("publication", table =>
        {
            table.HasCheckConstraint("positive_sequence", "sequence > 0");
        });
        publication.HasIndex(row => new { row.AssetId, row.Sequence }).IsUnique();
        publication.Property(row => row.CreatedAt).HasDefaultValueSql("now()");
        publication.HasOne<MediaAsset>().WithMany(row => row.Publications).HasForeignKey(row => row.AssetId);
        publication.HasOne<MediaRevision>().WithMany()
            .HasForeignKey(row => new { row.AssetId, row.Version })
            .HasPrincipalKey(row => new { row.AssetId, row.Version });

        var removal = builder.Entity<MediaRemoval>();
        removal.ToTable("removal");
        removal.Property(row => row.CreatedAt).HasDefaultValueSql("now()");
        removal.HasOne<MediaAsset>().WithOne(row => row.Removal).HasForeignKey<MediaRemoval>(row => row.AssetId);

        var reference = builder.Entity<MediaReference>();
        reference.ToTable("reference", table =>
        {
            table.HasCheckConstraint("valid_limit", "max_size_mb > 0");
        });
        reference.Property(row => row.Field).HasMaxLength(117);
        reference.HasIndex(row => new { row.AssetId, row.ContentRevisionId, row.Field }).IsUnique();
        reference.HasIndex(row => row.ContentRevisionId);
        reference.HasOne(row => row.Asset).WithMany().HasForeignKey(row => row.AssetId);
        var kind = builder.Entity<MediaReferenceKind>();
        kind.ToTable("reference_kind");
        kind.Property(row => row.Kind).HasMaxLength(32);
        kind.HasIndex(row => new { row.ReferenceId, row.Kind }).IsUnique();
        kind.HasOne<MediaReference>().WithMany(row => row.Kinds).HasForeignKey(row => row.ReferenceId);

        ConfigureFolders(builder);

        foreach (var type in builder.Model.GetEntityTypes())
        {
            foreach (var property in type.GetProperties())
            {
                var column = JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name);
                property.SetColumnName(column);
            }
            foreach (var key in type.GetForeignKeys())
            {
                key.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }

    private static void ConfigureFolders(ModelBuilder builder)
    {
        var folder = builder.Entity<MediaFolder>();
        folder.ToTable("folder");
        folder.HasIndex(row => row.PublicId).IsUnique();

        var revision = builder.Entity<MediaFolderRevision>();
        revision.ToTable("folder_revision", table =>
        {
            table.HasCheckConstraint("positive_folder_version", "version > 0");
            table.HasCheckConstraint("distinct_parent", "folder_id <> parent_id");
            table.HasCheckConstraint("folder_name_required", "btrim(name) <> ''");
        });
        revision.HasIndex(row => new { row.FolderId, row.Version }).IsUnique();
        revision.Property(row => row.Name).HasMaxLength(160);
        revision.Property(row => row.CreatedAt).HasDefaultValueSql("now()");
        revision.HasOne(row => row.Folder).WithMany(row => row.Revisions).HasForeignKey(row => row.FolderId);
        revision.HasOne(row => row.Parent).WithMany().HasForeignKey(row => row.ParentId);

        var removal = builder.Entity<MediaFolderRemoval>();
        removal.ToTable("folder_removal");
        removal.Property(row => row.CreatedAt).HasDefaultValueSql("now()");
        removal.HasOne<MediaFolder>().WithOne(row => row.Removal).HasForeignKey<MediaFolderRemoval>(row => row.FolderId);

        var placement = builder.Entity<MediaPlacement>();
        placement.ToTable("placement", table =>
        {
            table.HasCheckConstraint("positive_placement", "sequence > 0");
        });
        placement.HasIndex(row => new { row.AssetId, row.Sequence }).IsUnique();
        placement.Property(row => row.CreatedAt).HasDefaultValueSql("now()");
        placement.HasOne(row => row.Asset).WithMany(row => row.Placements).HasForeignKey(row => row.AssetId);
        placement.HasOne(row => row.Folder).WithMany().HasForeignKey(row => row.FolderId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAppendOnly();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    private void EnsureAppendOnly()
    {
        if (ChangeTracker.Entries().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Media tables accept INSERT only.");
        }
    }
}
