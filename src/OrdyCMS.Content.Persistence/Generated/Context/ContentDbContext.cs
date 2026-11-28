using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Content.Persistence.Generated.Entities;

namespace OrdyCMS.Content.Persistence.Generated.Context;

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

    public virtual DbSet<ConstraintDefinition> ConstraintDefinitions { get; set; }

    public virtual DbSet<ContentItem> ContentItems { get; set; }

    public virtual DbSet<ContentRoot> ContentRoots { get; set; }

    public virtual DbSet<DataValue> DataValues { get; set; }

    public virtual DbSet<EnumerationItem> EnumerationItems { get; set; }

    public virtual DbSet<LiteralBinary> LiteralBinaries { get; set; }

    public virtual DbSet<LiteralBoolean> LiteralBooleans { get; set; }

    public virtual DbSet<LiteralDecimal> LiteralDecimals { get; set; }

    public virtual DbSet<LiteralInteger> LiteralIntegers { get; set; }

    public virtual DbSet<LiteralText> LiteralTexts { get; set; }

    public virtual DbSet<LiteralTimestamp> LiteralTimestamps { get; set; }

    public virtual DbSet<LiteralUuid> LiteralUuids { get; set; }

    public virtual DbSet<LiteralValue> LiteralValues { get; set; }

    public virtual DbSet<ModelVersion> ModelVersions { get; set; }

    public virtual DbSet<ObjectMember> ObjectMembers { get; set; }

    public virtual DbSet<PropertyConstraint> PropertyConstraints { get; set; }

    public virtual DbSet<PropertyDefinition> PropertyDefinitions { get; set; }

    public virtual DbSet<TypeConstraint> TypeConstraints { get; set; }

    public virtual DbSet<TypeDefinition> TypeDefinitions { get; set; }

    public virtual DbSet<TypeEnumeration> TypeEnumerations { get; set; }

    public virtual DbSet<ValueKind> ValueKinds { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ArrayDefinition>(entity =>
        {
            entity.HasKey(e => e.TypeDefinitionId).HasName("array_definition_pkey");

            entity.ToTable("array_definition", "content");

            entity.HasIndex(e => e.ItemTypeId, "array_definition_item_type_idx");

            entity.Property(e => e.TypeDefinitionId)
                .ValueGeneratedNever()
                .HasColumnName("type_definition_id");
            entity.Property(e => e.ItemTypeId).HasColumnName("item_type_id");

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
            entity.HasKey(e => new { e.ArrayValueId, e.Position }).HasName("array_item_pkey");

            entity.ToTable("array_item", "content");

            entity.HasIndex(e => e.ItemValueId, "array_item_value_idx");

            entity.Property(e => e.ArrayValueId).HasColumnName("array_value_id");
            entity.Property(e => e.Position).HasColumnName("position");
            entity.Property(e => e.ItemValueId).HasColumnName("item_value_id");

            entity.HasOne(d => d.ArrayValue).WithMany(p => p.ArrayItemArrayValues)
                .HasForeignKey(d => d.ArrayValueId)
                .HasConstraintName("array_item_array_value_id_fkey");

            entity.HasOne(d => d.ItemValue).WithMany(p => p.ArrayItemItemValues)
                .HasForeignKey(d => d.ItemValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("array_item_item_value_id_fkey");
        });

        modelBuilder.Entity<ConstraintDefinition>(entity =>
        {
            entity.HasKey(e => e.Code).HasName("constraint_definition_pkey");

            entity.ToTable("constraint_definition", "content");

            entity.Property(e => e.Code)
                .HasMaxLength(32)
                .HasColumnName("code");
            entity.Property(e => e.ArgumentKindCode)
                .HasMaxLength(32)
                .HasColumnName("argument_kind_code");

            entity.HasOne(d => d.ArgumentKindCodeNavigation).WithMany(p => p.ConstraintDefinitions)
                .HasForeignKey(d => d.ArgumentKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("constraint_definition_argument_kind_code_fkey");

            entity.HasMany(d => d.ValueKindCodes).WithMany(p => p.ConstraintCodes)
                .UsingEntity<Dictionary<string, object>>(
                    "ConstraintApplicability",
                    r => r.HasOne<ValueKind>().WithMany()
                        .HasForeignKey("ValueKindCode")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("constraint_applicability_value_kind_code_fkey"),
                    l => l.HasOne<ConstraintDefinition>().WithMany()
                        .HasForeignKey("ConstraintCode")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("constraint_applicability_constraint_code_fkey"),
                    j =>
                    {
                        j.HasKey("ConstraintCode", "ValueKindCode").HasName("constraint_applicability_pkey");
                        j.ToTable("constraint_applicability", "content");
                        j.IndexerProperty<string>("ConstraintCode")
                            .HasMaxLength(32)
                            .HasColumnName("constraint_code");
                        j.IndexerProperty<string>("ValueKindCode")
                            .HasMaxLength(32)
                            .HasColumnName("value_kind_code");
                    });
        });

        modelBuilder.Entity<ContentItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("content_item_pkey");

            entity.ToTable("content_item", "content");

            entity.HasIndex(e => e.TypeDefinitionId, "content_item_type_idx");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Revision).HasColumnName("revision");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.ContentItems)
                .HasForeignKey(d => d.TypeDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_item_type_definition_id_fkey");
        });

        modelBuilder.Entity<ContentRoot>(entity =>
        {
            entity.HasKey(e => e.ContentItemId).HasName("content_root_pkey");

            entity.ToTable("content_root", "content");

            entity.HasIndex(e => e.RootValueId, "content_root_root_value_id_key").IsUnique();

            entity.Property(e => e.ContentItemId)
                .ValueGeneratedNever()
                .HasColumnName("content_item_id");
            entity.Property(e => e.RootValueId).HasColumnName("root_value_id");

            entity.HasOne(d => d.ContentItem).WithOne(p => p.ContentRoot)
                .HasForeignKey<ContentRoot>(d => d.ContentItemId)
                .HasConstraintName("content_root_content_item_id_fkey");

            entity.HasOne(d => d.RootValue).WithOne(p => p.ContentRoot)
                .HasForeignKey<ContentRoot>(d => d.RootValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("content_root_root_value_id_fkey");
        });

        modelBuilder.Entity<DataValue>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("data_value_pkey");

            entity.ToTable("data_value", "content");

            entity.HasIndex(e => e.ContentItemId, "data_value_content_item_idx");

            entity.HasIndex(e => e.LiteralValueId, "data_value_literal_idx");

            entity.HasIndex(e => e.TypeDefinitionId, "data_value_type_idx");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.ContentItemId).HasColumnName("content_item_id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.ContentItem).WithMany(p => p.DataValues)
                .HasForeignKey(d => d.ContentItemId)
                .HasConstraintName("data_value_content_item_id_fkey");

            entity.HasOne(d => d.LiteralValue).WithMany(p => p.DataValues)
                .HasForeignKey(d => d.LiteralValueId)
                .HasConstraintName("data_value_literal_value_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.DataValues)
                .HasForeignKey(d => d.TypeDefinitionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("data_value_type_definition_id_fkey");
        });

        modelBuilder.Entity<EnumerationItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("enumeration_item_pkey");

            entity.ToTable("enumeration_item", "content");

            entity.HasIndex(e => e.LiteralValueId, "enumeration_item_literal_idx");

            entity.HasIndex(e => new { e.TypeDefinitionId, e.LiteralValueId }, "enumeration_item_type_definition_id_literal_value_id_key").IsUnique();

            entity.HasIndex(e => new { e.TypeDefinitionId, e.Position }, "enumeration_item_type_definition_id_position_key").IsUnique();

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.LiteralValueId).HasColumnName("literal_value_id");
            entity.Property(e => e.Position).HasColumnName("position");
            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");

            entity.HasOne(d => d.LiteralValue).WithMany(p => p.EnumerationItems)
                .HasForeignKey(d => d.LiteralValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("enumeration_item_literal_value_id_fkey");

            entity.HasOne(d => d.TypeDefinition).WithMany(p => p.EnumerationItems)
                .HasForeignKey(d => d.TypeDefinitionId)
                .HasConstraintName("enumeration_item_type_definition_id_fkey");
        });

        modelBuilder.Entity<LiteralBinary>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_binary_pkey");

            entity.ToTable("literal_binary", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralBinary)
                .HasForeignKey<LiteralBinary>(d => d.LiteralValueId)
                .HasConstraintName("literal_binary_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralBoolean>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_boolean_pkey");

            entity.ToTable("literal_boolean", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralBoolean)
                .HasForeignKey<LiteralBoolean>(d => d.LiteralValueId)
                .HasConstraintName("literal_boolean_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralDecimal>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_decimal_pkey");

            entity.ToTable("literal_decimal", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralDecimal)
                .HasForeignKey<LiteralDecimal>(d => d.LiteralValueId)
                .HasConstraintName("literal_decimal_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralInteger>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_integer_pkey");

            entity.ToTable("literal_integer", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralInteger)
                .HasForeignKey<LiteralInteger>(d => d.LiteralValueId)
                .HasConstraintName("literal_integer_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralText>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_text_pkey");

            entity.ToTable("literal_text", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralText)
                .HasForeignKey<LiteralText>(d => d.LiteralValueId)
                .HasConstraintName("literal_text_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralTimestamp>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_timestamp_pkey");

            entity.ToTable("literal_timestamp", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralTimestamp)
                .HasForeignKey<LiteralTimestamp>(d => d.LiteralValueId)
                .HasConstraintName("literal_timestamp_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralUuid>(entity =>
        {
            entity.HasKey(e => e.LiteralValueId).HasName("literal_uuid_pkey");

            entity.ToTable("literal_uuid", "content");

            entity.Property(e => e.LiteralValueId)
                .ValueGeneratedNever()
                .HasColumnName("literal_value_id");
            entity.Property(e => e.Value).HasColumnName("value");

            entity.HasOne(d => d.LiteralValue).WithOne(p => p.LiteralUuid)
                .HasForeignKey<LiteralUuid>(d => d.LiteralValueId)
                .HasConstraintName("literal_uuid_literal_value_id_fkey");
        });

        modelBuilder.Entity<LiteralValue>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("literal_value_pkey");

            entity.ToTable("literal_value", "content");

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.ValueKindCode)
                .HasMaxLength(32)
                .HasColumnName("value_kind_code");

            entity.HasOne(d => d.ValueKindCodeNavigation).WithMany(p => p.LiteralValues)
                .HasForeignKey(d => d.ValueKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("literal_value_value_kind_code_fkey");
        });

        modelBuilder.Entity<ModelVersion>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("model_version_pkey");

            entity.ToTable("model_version", "content");

            entity.HasIndex(e => new { e.Code, e.Version }, "model_version_code_version_key").IsUnique();

            entity.Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()")
                .HasColumnName("id");
            entity.Property(e => e.Code)
                .HasMaxLength(128)
                .HasColumnName("code");
            entity.Property(e => e.IsPublished).HasColumnName("is_published");
            entity.Property(e => e.Revision).HasColumnName("revision");
            entity.Property(e => e.Version).HasColumnName("version");
        });

        modelBuilder.Entity<ObjectMember>(entity =>
        {
            entity.HasKey(e => new { e.ObjectValueId, e.PropertyDefinitionId }).HasName("object_member_pkey");

            entity.ToTable("object_member", "content");

            entity.HasIndex(e => e.PropertyDefinitionId, "object_member_property_idx");

            entity.HasIndex(e => e.MemberValueId, "object_member_value_idx");

            entity.Property(e => e.ObjectValueId).HasColumnName("object_value_id");
            entity.Property(e => e.PropertyDefinitionId).HasColumnName("property_definition_id");
            entity.Property(e => e.MemberValueId).HasColumnName("member_value_id");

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
            entity.HasKey(e => new { e.PropertyDefinitionId, e.ConstraintCode }).HasName("property_constraint_pkey");

            entity.ToTable("property_constraint", "content");

            entity.HasIndex(e => e.ArgumentValueId, "property_constraint_argument_idx");

            entity.Property(e => e.PropertyDefinitionId).HasColumnName("property_definition_id");
            entity.Property(e => e.ConstraintCode)
                .HasMaxLength(32)
                .HasColumnName("constraint_code");
            entity.Property(e => e.ArgumentValueId).HasColumnName("argument_value_id");

            entity.HasOne(d => d.ArgumentValue).WithMany(p => p.PropertyConstraints)
                .HasForeignKey(d => d.ArgumentValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("property_constraint_argument_value_id_fkey");

            entity.HasOne(d => d.ConstraintCodeNavigation).WithMany(p => p.PropertyConstraints)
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
                .HasDefaultValueSql("gen_random_uuid()")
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

        modelBuilder.Entity<TypeConstraint>(entity =>
        {
            entity.HasKey(e => new { e.TypeDefinitionId, e.ConstraintCode }).HasName("type_constraint_pkey");

            entity.ToTable("type_constraint", "content");

            entity.HasIndex(e => e.ArgumentValueId, "type_constraint_argument_idx");

            entity.Property(e => e.TypeDefinitionId).HasColumnName("type_definition_id");
            entity.Property(e => e.ConstraintCode)
                .HasMaxLength(32)
                .HasColumnName("constraint_code");
            entity.Property(e => e.ArgumentValueId).HasColumnName("argument_value_id");

            entity.HasOne(d => d.ArgumentValue).WithMany(p => p.TypeConstraints)
                .HasForeignKey(d => d.ArgumentValueId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("type_constraint_argument_value_id_fkey");

            entity.HasOne(d => d.ConstraintCodeNavigation).WithMany(p => p.TypeConstraints)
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
                .HasDefaultValueSql("gen_random_uuid()")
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
                .HasForeignKey(d => d.ValueKindCode)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("type_definition_value_kind_code_fkey");
        });

        modelBuilder.Entity<TypeEnumeration>(entity =>
        {
            entity.HasKey(e => e.TypeDefinitionId).HasName("type_enumeration_pkey");

            entity.ToTable("type_enumeration", "content");

            entity.Property(e => e.TypeDefinitionId)
                .ValueGeneratedNever()
                .HasColumnName("type_definition_id");

            entity.HasOne(d => d.TypeDefinition).WithOne(p => p.TypeEnumeration)
                .HasForeignKey<TypeEnumeration>(d => d.TypeDefinitionId)
                .HasConstraintName("type_enumeration_type_definition_id_fkey");
        });

        modelBuilder.Entity<ValueKind>(entity =>
        {
            entity.HasKey(e => e.Code).HasName("value_kind_pkey");

            entity.ToTable("value_kind", "content");

            entity.Property(e => e.Code)
                .HasMaxLength(32)
                .HasColumnName("code");
            entity.Property(e => e.IsScalar).HasColumnName("is_scalar");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
