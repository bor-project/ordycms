using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Data.Context;

public partial class ContentDbContext : DbContext
{
    /// <summary>
    /// ctor
    /// </summary>
    public ContentDbContext(DbContextOptions<ContentDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<ArrayDefinition> ArrayDefinitions { get; set; }

    public virtual DbSet<ArrayItem> ArrayItems { get; set; }

    public virtual DbSet<ConstraintApplicability> ConstraintApplicabilities { get; set; }

    public virtual DbSet<ConstraintDefinition> ConstraintDefinitions { get; set; }

    public virtual DbSet<ContentActivation> ContentActivations { get; set; }

    public virtual DbSet<ContentItem> ContentItems { get; set; }

    public virtual DbSet<ContentRemoval> ContentRemovals { get; set; }

    public virtual DbSet<ContentRevision> ContentRevisions { get; set; }

    public virtual DbSet<ContentRoot> ContentRoots { get; set; }

    public virtual DbSet<DataValue> DataValues { get; set; }

    public virtual DbSet<DesignEdge> DesignEdges { get; set; }

    public virtual DbSet<DesignNode> DesignNodes { get; set; }

    public virtual DbSet<EnumerationItem> EnumerationItems { get; set; }

    public virtual DbSet<InstanceReference> InstanceReferences { get; set; }

    public virtual DbSet<LiteralBinary> LiteralBinaries { get; set; }

    public virtual DbSet<LiteralBoolean> LiteralBooleans { get; set; }

    public virtual DbSet<LiteralDecimal> LiteralDecimals { get; set; }

    public virtual DbSet<LiteralInteger> LiteralIntegers { get; set; }

    public virtual DbSet<LiteralText> LiteralTexts { get; set; }

    public virtual DbSet<LiteralTimestamp> LiteralTimestamps { get; set; }

    public virtual DbSet<LiteralUuid> LiteralUuids { get; set; }

    public virtual DbSet<LiteralValue> LiteralValues { get; set; }

    public virtual DbSet<ModelActivation> ModelActivations { get; set; }

    public virtual DbSet<ModelDefinition> ModelDefinitions { get; set; }

    public virtual DbSet<ModelDesign> ModelDesigns { get; set; }

    public virtual DbSet<ModelType> ModelTypes { get; set; }

    public virtual DbSet<ModelVersion> ModelVersions { get; set; }

    public virtual DbSet<ObjectMember> ObjectMembers { get; set; }

    public virtual DbSet<PropertyConstraint> PropertyConstraints { get; set; }

    public virtual DbSet<PropertyDefinition> PropertyDefinitions { get; set; }

    public virtual DbSet<RevisionLayout> RevisionLayouts { get; set; }

    public virtual DbSet<StaticInstance> StaticInstances { get; set; }

    public virtual DbSet<TypeConstraint> TypeConstraints { get; set; }

    public virtual DbSet<TypeDefinition> TypeDefinitions { get; set; }

    public virtual DbSet<TypeEnumeration> TypeEnumerations { get; set; }

    public virtual DbSet<ValueKind> ValueKinds { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ArrayDefinition>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("array_definition_pkey");

            entity.ToTable("array_definition", "content");

            entity.HasIndex(e => e.TypeDefinitionId, "array_definition_identity_key").IsUnique();

            entity.HasIndex(e => e.ItemTypeId, "array_definition_item_type_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ItemTypeId).HasColumnName("item_type_id");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.ItemType).WithMany(p => p.ArrayDefinitionItemTypes)
                .HasForeignKey(d => d.ItemTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("array_definition_item_type_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithOne(p => p.ArrayDefinitionTypeDefinition)
                .HasForeignKey<ArrayDefinition>(d => d.TypeDefinitionId)
                .HasConstraintName("array_definition_type_definition_id_fkey");
        });

        modelBuilder.Entity<ArrayItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("array_item_pkey");

            entity.ToTable("array_item", "content");

            entity.HasIndex(e => new { e.ArrayValueId, e.Position }, "array_item_identity_key").IsUnique();

            entity.HasIndex(e => e.ItemValueId, "array_item_value_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ArrayValueId).HasColumnName("array_value_id");
            entity.Property(e => e.ItemValueId).HasColumnName("item_value_id");
            entity.Property(e => e.Position).HasColumnName("position");

            entity.HasOne(d => d.ArrayValue).WithMany(p => p.ArrayItemArrayValues)
                .HasForeignKey(d => d.ArrayValueId)
                .HasConstraintName("array_item_array_value_id_fkey");

            entity.HasOne(d => d.ItemValue).WithMany(p => p.ArrayItemItemValues)
                .HasForeignKey(d => d.ItemValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("array_item_item_value_id_fkey");
        });

        modelBuilder.Entity<ConstraintApplicability>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("constraint_applicability_pkey");

            entity.ToTable("constraint_applicability", "content");

            entity.HasIndex(e => e.ValueKindCode, "IX_constraint_applicability_value_kind_code");

            entity.HasIndex(e => new { e.ConstraintCode, e.ValueKindCode }, "constraint_applicability_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasIdentityOptions(12L, null, null, null, null, null)
                .HasColumnName("id");
            entity.Property(e => e.ConstraintCode)
                .HasMaxLength(32)
                .HasColumnName("constraint_code");
            entity.Property(e => e.ValueKindCode)
                .HasMaxLength(32)
                .HasColumnName("value_kind_code");

            entity.HasOne(d => d.ConstraintCodeNavigation).WithMany(p => p.ConstraintApplicabilities)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ConstraintCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("constraint_applicability_constraint_code_fkey");

            entity.HasOne(d => d.ValueKindCodeNavigation).WithMany(p => p.ConstraintApplicabilities)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ValueKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("constraint_applicability_value_kind_code_fkey");
        });

        modelBuilder.Entity<ConstraintDefinition>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("constraint_definition_pkey");

            entity.ToTable("constraint_definition", "content");

            entity.HasIndex(e => e.ArgumentKindCode, "IX_constraint_definition_argument_kind_code");

            entity.HasIndex(e => e.Code, "constraint_definition_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasIdentityOptions(9L, null, null, null, null, null)
                .HasColumnName("id");
            entity.Property(e => e.ArgumentKindCode)
                .HasMaxLength(32)
                .HasColumnName("argument_kind_code");
            entity.Property(e => e.Code)
                .HasMaxLength(32)
                .HasColumnName("code");

            entity.HasOne(d => d.ArgumentKindCodeNavigation).WithMany(p => p.ConstraintDefinitions)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ArgumentKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("constraint_definition_argument_kind_code_fkey");
        });

        modelBuilder.Entity<ContentActivation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("content_activation_pkey");

            entity.ToTable("content_activation", "content");

            entity.HasIndex(e => e.ContentRevisionId, "content_activation_content_revision_idx");

            entity.HasIndex(e => new { e.ContentItemId, e.Sequence }, "content_activation_item_sequence_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentItemId).HasColumnName("content_item_id");
            entity.Property(e => e.ContentRevisionId).HasColumnName("content_revision_id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("clock_timestamp()")
                .HasColumnName("created_at");
            entity.Property(e => e.Sequence).HasColumnName("sequence");

            entity.HasOne(d => d.ContentItem).WithMany(p => p.ContentActivations)
                .HasForeignKey(d => d.ContentItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_activation_content_item_id_fkey");

            entity.HasOne(d => d.ContentRevision).WithMany(p => p.ContentActivations)
                .HasForeignKey(d => d.ContentRevisionId)
                .HasConstraintName("content_activation_content_revision_id_fkey");
        });

        modelBuilder.Entity<ContentItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("content_item_pkey");

            entity.ToTable("content_item", "content");

            entity.HasIndex(e => e.PublicId, "content_item_public_id_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.PublicId)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("public_id");
        });

        modelBuilder.Entity<ContentRemoval>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("content_removal_pkey");

            entity.ToTable("content_removal", "content");

            entity.HasIndex(e => e.ContentItemId, "content_removal_item_idx").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentItemId).HasColumnName("content_item_id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("transaction_timestamp()")
                .HasColumnName("created_at");

            entity.HasOne(d => d.ContentItem).WithOne(p => p.ContentRemoval)
                .HasForeignKey<ContentRemoval>(d => d.ContentItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_removal_content_item_id_fkey");
        });

        modelBuilder.Entity<ContentRevision>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("content_revision_pkey");

            entity.ToTable("content_revision", "content");

            entity.HasIndex(e => new { e.ContentItemId, e.Version }, "content_revision_item_version_key").IsUnique();

            entity.HasIndex(e => e.ModelVersionId, "content_revision_model_version_idx");

            entity.HasIndex(e => e.TypeDefinitionId, "content_revision_type_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentItemId).HasColumnName("content_item_id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("transaction_timestamp()")
                .HasColumnName("created_at");
            entity.Property(e => e.CreatedTransactionId)
                .HasDefaultValueSql("((pg_current_xact_id())::text)::bigint")
                .HasColumnName("created_transaction_id");
            entity.Property(e => e.ModelVersionId).HasColumnName("model_version_id");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.ContentItem).WithMany(p => p.ContentRevisions)
                .HasForeignKey(d => d.ContentItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_revision_content_item_id_fkey");

            entity.HasOne(d => d.ModelVersion).WithMany(p => p.ContentRevisions)
                .HasForeignKey(d => d.ModelVersionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_revision_model_version_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.ContentRevisions)
                .HasForeignKey(d => d.TypeDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_revision_type_definition_id_fkey");
        });

        modelBuilder.Entity<ContentRoot>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("content_root_pkey");

            entity.ToTable("content_root", "content");

            entity.HasIndex(e => e.ContentRevisionId, "content_root_identity_key").IsUnique();

            entity.HasIndex(e => e.RootValueId, "content_root_root_value_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentRevisionId).HasColumnName("content_revision_id");
            entity.Property(e => e.RootValueId).HasColumnName("root_value_id");

            entity.HasOne(d => d.ContentRevision).WithOne(p => p.ContentRoot)
                .HasForeignKey<ContentRoot>(d => d.ContentRevisionId)
                .HasConstraintName("content_root_content_revision_id_fkey");

            entity.HasOne(d => d.RootValue).WithMany(p => p.ContentRoots)
                .HasForeignKey(d => d.RootValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_root_root_value_id_fkey");
        });

        modelBuilder.Entity<DataValue>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("data_value_pkey");

            entity.ToTable("data_value", "content");

            entity.HasIndex(e => e.ContentRevisionId, "data_value_content_revision_idx");

            entity.HasIndex(e => e.LiteralValueId, "data_value_literal_idx");

            entity.HasIndex(e => e.TypeDefinitionId, "data_value_type_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentRevisionId).HasColumnName("content_revision_id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.ContentRevision).WithMany(p => p.DataValues)
                .HasForeignKey(d => d.ContentRevisionId)
                .HasConstraintName("data_value_content_revision_id_fkey");

            entity.HasOne(d => d.LiteralValue).WithMany(p => p.DataValues)
                .HasForeignKey(d => d.LiteralValueId)
                .HasConstraintName("data_value_literal_value_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.DataValues)
                .HasForeignKey(d => d.TypeDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("data_value_type_definition_id_fkey");
        });

        modelBuilder.Entity<DesignEdge>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("design_edge_pkey");

            entity.ToTable("design_edge", "content");

            entity.HasIndex(e => e.ChildId, "design_edge_child_idx");

            entity.HasIndex(e => new { e.ParentId, e.MemberName }, "design_edge_name_idx").IsUnique();

            entity.HasIndex(e => new { e.ParentId, e.Position }, "design_edge_position_idx").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ChildId).HasColumnName("child_id");
            entity.Property(e => e.MemberName).HasColumnName("member_name");
            entity.Property(e => e.ParentId).HasColumnName("parent_id");
            entity.Property(e => e.Position).HasColumnName("position");

            entity.HasOne(d => d.Child).WithMany(p => p.DesignEdgeChildren)
                .HasForeignKey(d => d.ChildId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("design_edge_child_id_fkey");

            entity.HasOne(d => d.Parent).WithMany(p => p.DesignEdgeParents)
                .HasForeignKey(d => d.ParentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("design_edge_parent_id_fkey");
        });

        modelBuilder.Entity<DesignNode>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("design_node_pkey");

            entity.ToTable("design_node", "content");

            entity.HasIndex(e => e.Digest, "design_node_digest_idx").IsUnique();

            entity.HasIndex(e => e.SourceRevisionId, "design_node_revision_idx");

            entity.HasIndex(e => e.DataValueId, "design_node_value_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.BooleanValue).HasColumnName("boolean_value");
            entity.Property(e => e.ChildCount).HasColumnName("child_count");
            entity.Property(e => e.DataValueId).HasColumnName("data_value_id");
            entity.Property(e => e.Digest).HasColumnName("digest");
            entity.Property(e => e.Height).HasColumnName("height");
            entity.Property(e => e.Kind).HasColumnName("kind");
            entity.Property(e => e.NumberValue).HasColumnName("number_value");
            entity.Property(e => e.SourceRevisionId).HasColumnName("source_revision_id");
            entity.Property(e => e.TextValue).HasColumnName("text_value");

            entity.HasOne(d => d.DataValue).WithMany(p => p.DesignNodes)
                .HasForeignKey(d => d.DataValueId)
                .HasConstraintName("design_node_data_value_id_fkey");

            entity.HasOne(d => d.SourceRevision).WithMany(p => p.DesignNodes)
                .HasForeignKey(d => d.SourceRevisionId)
                .HasConstraintName("design_node_source_revision_id_fkey");
        });

        modelBuilder.Entity<EnumerationItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("enumeration_item_pkey");

            entity.ToTable("enumeration_item", "content");

            entity.HasIndex(e => e.LiteralValueId, "enumeration_item_literal_idx");

            entity.HasIndex(e => new { e.TypeDefinitionId, e.LiteralValueId }, "enumeration_item_type_definition_id_literal_value_id_key").IsUnique();

            entity.HasIndex(e => new { e.TypeDefinitionId, e.Position }, "enumeration_item_type_definition_id_position_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Position).HasColumnName("position");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.LiteralValue).WithMany(p => p.EnumerationItems)
                .HasForeignKey(d => d.LiteralValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("enumeration_item_literal_value_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.EnumerationItems)
                .HasPrincipalKey(p => p.TypeDefinitionId)
                .HasForeignKey(d => d.TypeDefinitionId)
                .HasConstraintName("enumeration_item_type_definition_id_fkey");
        });

        modelBuilder.Entity<InstanceReference>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("instance_reference_pkey");

            entity.ToTable("instance_reference", "content");

            entity.HasIndex(e => e.TargetContentItemId, "instance_reference_target_idx");

            entity.HasIndex(e => e.DataValueId, "instance_reference_value_idx").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.DataValueId).HasColumnName("data_value_id");
            entity.Property(e => e.TargetContentItemId).HasColumnName("target_content_item_id");

            entity.HasOne(d => d.DataValue).WithOne(p => p.InstanceReference)
                .HasForeignKey<InstanceReference>(d => d.DataValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instance_reference_data_value_id_fkey");

            entity.HasOne(d => d.TargetContentItem).WithMany(p => p.InstanceReferences)
                .HasForeignKey(d => d.TargetContentItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("instance_reference_target_content_item_id_fkey");
        });

        modelBuilder.Entity<LiteralBinary>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_binary_pkey");

            entity.ToTable("literal_binary", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_binary_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralBinary)
                .HasForeignKey<LiteralBinary>(d => d.LiteralValueId)
                .HasConstraintName("literal_binary_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralBoolean>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_boolean_pkey");

            entity.ToTable("literal_boolean", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_boolean_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralBoolean)
                .HasForeignKey<LiteralBoolean>(d => d.LiteralValueId)
                .HasConstraintName("literal_boolean_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralDecimal>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_decimal_pkey");

            entity.ToTable("literal_decimal", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_decimal_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralDecimal)
                .HasForeignKey<LiteralDecimal>(d => d.LiteralValueId)
                .HasConstraintName("literal_decimal_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralInteger>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_integer_pkey");

            entity.ToTable("literal_integer", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_integer_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralInteger)
                .HasForeignKey<LiteralInteger>(d => d.LiteralValueId)
                .HasConstraintName("literal_integer_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralText>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_text_pkey");

            entity.ToTable("literal_text", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_text_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralText)
                .HasForeignKey<LiteralText>(d => d.LiteralValueId)
                .HasConstraintName("literal_text_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralTimestamp>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_timestamp_pkey");

            entity.ToTable("literal_timestamp", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_timestamp_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralTimestamp)
                .HasForeignKey<LiteralTimestamp>(d => d.LiteralValueId)
                .HasConstraintName("literal_timestamp_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralUuid>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_uuid_pkey");

            entity.ToTable("literal_uuid", "content");

            entity.HasIndex(e => e.LiteralValueId, "literal_uuid_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralUuid)
                .HasForeignKey<LiteralUuid>(d => d.LiteralValueId)
                .HasConstraintName("literal_uuid_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralValue>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_value_pkey");

            entity.ToTable("literal_value", "content");

            entity.HasIndex(e => e.ValueKindCode, "IX_literal_value_value_kind_code");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ValueKindCode)
                .HasMaxLength(32)
                .HasColumnName("value_kind_code");

            entity.HasOne(d => d.ValueKindCodeNavigation).WithMany(p => p.LiteralValues)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ValueKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("literal_value_value_kind_code_fkey");
        });

        modelBuilder.Entity<ModelActivation>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("model_activation_pkey");

            entity.ToTable("model_activation", "content");

            entity.HasIndex(e => new { e.ModelDefinitionId, e.Sequence }, "model_activation_definition_sequence_key").IsUnique();

            entity.HasIndex(e => e.ModelVersionId, "model_activation_model_version_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("clock_timestamp()")
                .HasColumnName("created_at");
            entity.Property(e => e.ModelDefinitionId).HasColumnName("model_definition_id");
            entity.Property(e => e.ModelVersionId).HasColumnName("model_version_id");
            entity.Property(e => e.Sequence).HasColumnName("sequence");

            entity.HasOne(d => d.ModelDefinition).WithMany(p => p.ModelActivations)
                .HasForeignKey(d => d.ModelDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("model_activation_model_definition_id_fkey");

            entity.HasOne(d => d.ModelVersion).WithMany(p => p.ModelActivations)
                .HasForeignKey(d => d.ModelVersionId)
                .HasConstraintName("model_activation_model_version_id_fkey");
        });

        modelBuilder.Entity<ModelDefinition>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("model_definition_pkey");

            entity.ToTable("model_definition", "content");

            entity.HasIndex(e => e.Code, "model_definition_code_key").IsUnique();

            entity.HasIndex(e => e.PublicId, "model_definition_public_id_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.Code)
                .HasMaxLength(128)
                .HasColumnName("code");
            entity.Property(e => e.PublicId)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("public_id");
        });

        modelBuilder.Entity<ModelDesign>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("model_design_pkey");

            entity.ToTable("model_design", "content");

            entity.HasIndex(e => e.RootNodeId, "model_design_root_idx");

            entity.HasIndex(e => e.ModelVersionId, "model_design_version_idx").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ModelVersionId).HasColumnName("model_version_id");
            entity.Property(e => e.RootNodeId).HasColumnName("root_node_id");

            entity.HasOne(d => d.ModelVersion).WithOne(p => p.ModelDesign)
                .HasForeignKey<ModelDesign>(d => d.ModelVersionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("model_design_model_version_id_fkey");

            entity.HasOne(d => d.RootNode).WithMany(p => p.ModelDesigns)
                .HasForeignKey(d => d.RootNodeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("model_design_root_node_id_fkey");
        });

        modelBuilder.Entity<ModelType>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("model_type_pkey");

            entity.ToTable("model_type", "content");

            entity.HasIndex(e => new { e.ModelVersionId, e.TypeDefinitionId }, "model_type_model_version_id_type_definition_id_key").IsUnique();

            entity.HasIndex(e => e.TypeDefinitionId, "model_type_type_definition_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ModelVersionId).HasColumnName("model_version_id");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.ModelVersion).WithMany(p => p.ModelTypes)
                .HasForeignKey(d => d.ModelVersionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("model_type_model_version_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.ModelTypes)
                .HasForeignKey(d => d.TypeDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("model_type_type_definition_id_fkey");
        });

        modelBuilder.Entity<ModelVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("model_version_pkey");

            entity.ToTable("model_version", "content");

            entity.HasIndex(e => new { e.ModelDefinitionId, e.Version }, "model_version_definition_version_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("transaction_timestamp()")
                .HasColumnName("created_at");
            entity.Property(e => e.CreatedTransactionId)
                .HasDefaultValueSql("((pg_current_xact_id())::text)::bigint")
                .HasColumnName("created_transaction_id");
            entity.Property(e => e.ModelDefinitionId).HasColumnName("model_definition_id");
            entity.Property(e => e.Version).HasColumnName("version");

            entity.HasOne(d => d.ModelDefinition).WithMany(p => p.ModelVersions)
                .HasForeignKey(d => d.ModelDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("model_version_model_definition_id_fkey");
        });

        modelBuilder.Entity<ObjectMember>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("object_member_pkey");

            entity.ToTable("object_member", "content");

            entity.HasIndex(e => new { e.ObjectValueId, e.PropertyDefinitionId }, "object_member_identity_key").IsUnique();

            entity.HasIndex(e => e.PropertyDefinitionId, "object_member_property_idx");

            entity.HasIndex(e => e.MemberValueId, "object_member_value_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.MemberValueId).HasColumnName("member_value_id");
            entity.Property(e => e.ObjectValueId).HasColumnName("object_value_id");
            entity.Property(e => e.PropertyDefinitionId).HasColumnName("property_definition_id");

            entity.HasOne(d => d.MemberValue).WithMany(p => p.ObjectMemberMemberValues)
                .HasForeignKey(d => d.MemberValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("object_member_member_value_id_fkey");

            entity.HasOne(d => d.ObjectValue).WithMany(p => p.ObjectMemberObjectValues)
                .HasForeignKey(d => d.ObjectValueId)
                .HasConstraintName("object_member_object_value_id_fkey");

            entity.HasOne(d => d.PropertyDefinition).WithMany(p => p.ObjectMembers)
                .HasForeignKey(d => d.PropertyDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("object_member_property_definition_id_fkey");
        });

        modelBuilder.Entity<PropertyConstraint>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("property_constraint_pkey");

            entity.ToTable("property_constraint", "content");

            entity.HasIndex(e => e.ConstraintCode, "IX_property_constraint_constraint_code");

            entity.HasIndex(e => e.ArgumentValueId, "property_constraint_argument_idx");

            entity.HasIndex(e => new { e.PropertyDefinitionId, e.ConstraintCode }, "property_constraint_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ArgumentValueId).HasColumnName("argument_value_id");
            entity.Property(e => e.ConstraintCode)
                .HasMaxLength(32)
                .HasColumnName("constraint_code");
            entity.Property(e => e.PropertyDefinitionId).HasColumnName("property_definition_id");

            entity.HasOne(d => d.ArgumentValue).WithMany(p => p.PropertyConstraints)
                .HasForeignKey(d => d.ArgumentValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("property_constraint_argument_value_id_fkey");

            entity.HasOne(d => d.ConstraintCodeNavigation).WithMany(p => p.PropertyConstraints)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ConstraintCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("property_constraint_constraint_code_fkey");

            entity.HasOne(d => d.PropertyDefinition).WithMany(p => p.PropertyConstraints)
                .HasForeignKey(d => d.PropertyDefinitionId)
                .HasConstraintName("property_constraint_property_definition_id_fkey");
        });

        modelBuilder.Entity<PropertyDefinition>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("property_definition_pkey");

            entity.ToTable("property_definition", "content");

            entity.HasIndex(e => new { e.OwnerTypeId, e.Code }, "property_definition_owner_type_id_code_key").IsUnique();

            entity.HasIndex(e => e.ValueTypeId, "property_definition_value_type_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.Code)
                .HasMaxLength(128)
                .HasColumnName("code");
            entity.Property(e => e.IsRequired).HasColumnName("is_required");
            entity.Property(e => e.OwnerTypeId).HasColumnName("owner_type_id");
            entity.Property(e => e.ValueTypeId).HasColumnName("value_type_id");

            entity.HasOne(d => d.OwnerType).WithMany(p => p.PropertyDefinitionOwnerTypes)
                .HasForeignKey(d => d.OwnerTypeId)
                .HasConstraintName("property_definition_owner_type_id_fkey");

            entity.HasOne(d => d.ValueType).WithMany(p => p.PropertyDefinitionValueTypes)
                .HasForeignKey(d => d.ValueTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("property_definition_value_type_id_fkey");
        });

        modelBuilder.Entity<RevisionLayout>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("revision_layout_pkey");

            entity.ToTable("revision_layout", "content");

            entity.HasIndex(e => e.ContentRevisionId, "revision_layout_revision_idx").IsUnique();

            entity.HasIndex(e => e.RootNodeId, "revision_layout_root_idx");

            entity.HasIndex(e => e.SharedType, "revision_layout_shared_idx");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentRevisionId).HasColumnName("content_revision_id");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.RootNodeId).HasColumnName("root_node_id");
            entity.Property(e => e.SharedType).HasColumnName("shared_type");

            entity.HasOne(d => d.ContentRevision).WithOne(p => p.RevisionLayout)
                .HasForeignKey<RevisionLayout>(d => d.ContentRevisionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("revision_layout_content_revision_id_fkey");

            entity.HasOne(d => d.RootNode).WithMany(p => p.RevisionLayouts)
                .HasForeignKey(d => d.RootNodeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("revision_layout_root_node_id_fkey");
        });

        modelBuilder.Entity<StaticInstance>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("static_instance_pkey");

            entity.ToTable("static_instance", "content");

            entity.HasIndex(e => e.ContentRevisionId, "static_instance_revision_idx").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ContentRevisionId).HasColumnName("content_revision_id");

            entity.HasOne(d => d.ContentRevision).WithOne(p => p.StaticInstance)
                .HasForeignKey<StaticInstance>(d => d.ContentRevisionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("static_instance_content_revision_id_fkey");
        });

        modelBuilder.Entity<TypeConstraint>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("type_constraint_pkey");

            entity.ToTable("type_constraint", "content");

            entity.HasIndex(e => e.ConstraintCode, "IX_type_constraint_constraint_code");

            entity.HasIndex(e => e.ArgumentValueId, "type_constraint_argument_idx");

            entity.HasIndex(e => new { e.TypeDefinitionId, e.ConstraintCode }, "type_constraint_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.ArgumentValueId).HasColumnName("argument_value_id");
            entity.Property(e => e.ConstraintCode)
                .HasMaxLength(32)
                .HasColumnName("constraint_code");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.ArgumentValue).WithMany(p => p.TypeConstraints)
                .HasForeignKey(d => d.ArgumentValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("type_constraint_argument_value_id_fkey");

            entity.HasOne(d => d.ConstraintCodeNavigation).WithMany(p => p.TypeConstraints)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ConstraintCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("type_constraint_constraint_code_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.TypeConstraints)
                .HasForeignKey(d => d.TypeDefinitionId)
                .HasConstraintName("type_constraint_type_definition_id_fkey");
        });

        modelBuilder.Entity<TypeDefinition>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("type_definition_pkey");

            entity.ToTable("type_definition", "content");

            entity.HasIndex(e => e.ValueKindCode, "type_definition_kind_idx");

            entity.HasIndex(e => new { e.ModelVersionId, e.Code }, "type_definition_model_version_id_code_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.Code)
                .HasMaxLength(128)
                .HasColumnName("code");
            entity.Property(e => e.ModelVersionId).HasColumnName("model_version_id");
            entity.Property(e => e.ValueKindCode)
                .HasMaxLength(32)
                .HasColumnName("value_kind_code");

            entity.HasOne(d => d.ModelVersion).WithMany(p => p.TypeDefinitions)
                .HasForeignKey(d => d.ModelVersionId)
                .HasConstraintName("type_definition_model_version_id_fkey");

            entity.HasOne(d => d.ValueKindCodeNavigation).WithMany(p => p.TypeDefinitions)
                .HasPrincipalKey(p => p.Code)
                .HasForeignKey(d => d.ValueKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("type_definition_value_kind_code_fkey");
        });

        modelBuilder.Entity<TypeEnumeration>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("type_enumeration_pkey");

            entity.ToTable("type_enumeration", "content");

            entity.HasIndex(e => e.TypeDefinitionId, "type_enumeration_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.TypeDefinition).WithOne(p => p.TypeEnumeration)
                .HasForeignKey<TypeEnumeration>(d => d.TypeDefinitionId)
                .HasConstraintName("type_enumeration_type_definition_id_fkey");
        });

        modelBuilder.Entity<ValueKind>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("value_kind_pkey");

            entity.ToTable("value_kind", "content");

            entity.HasIndex(e => e.Code, "value_kind_identity_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasIdentityOptions(10L, null, null, null, null, null)
                .HasColumnName("id");
            entity.Property(e => e.Code)
                .HasMaxLength(32)
                .HasColumnName("code");
            entity.Property(e => e.IsScalar).HasColumnName("is_scalar");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
