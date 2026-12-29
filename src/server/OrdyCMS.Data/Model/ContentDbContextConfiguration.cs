using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OrdyCMS.Data.Entity;

namespace OrdyCMS.Data.Context;

public partial class ContentDbContext
{
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        ConfigureBusinessKeys(modelBuilder);
        ConfigureDefaults(modelBuilder);
        ConfigureChecks(modelBuilder);
        ConfigureVersionRelations(modelBuilder);
        modelBuilder.Entity<ValueKind>().Property(entity => entity.Id).HasIdentityOptions(startValue: 10);
        modelBuilder.Entity<ConstraintDefinition>().Property(entity => entity.Id).HasIdentityOptions(startValue: 9);
        modelBuilder.Entity<ConstraintApplicability>().Property(entity => entity.Id).HasIdentityOptions(startValue: 12);
        ConfigureCatalogs(modelBuilder);
    }

    private static void ConfigureBusinessKeys(ModelBuilder modelBuilder)
    {
        ConfigureBusinessKey<ArrayDefinition>(modelBuilder, entity => entity.TypeDefinitionId, "array_definition_identity_key");
        ConfigureBusinessKey<ArrayItem>(modelBuilder, entity => new { entity.ArrayValueId, entity.Position }, "array_item_identity_key");
        ConfigureBusinessKey<ConstraintApplicability>(modelBuilder, entity => new { entity.ConstraintCode, entity.ValueKindCode }, "constraint_applicability_identity_key");
        ConfigureBusinessKey<ConstraintDefinition>(modelBuilder, entity => entity.Code, "constraint_definition_identity_key");
        ConfigureBusinessKey<ContentRoot>(modelBuilder, entity => entity.ContentRevisionId, "content_root_identity_key");
        ConfigureBusinessKey<LiteralBinary>(modelBuilder, entity => entity.LiteralValueId, "literal_binary_identity_key");
        ConfigureBusinessKey<LiteralBoolean>(modelBuilder, entity => entity.LiteralValueId, "literal_boolean_identity_key");
        ConfigureBusinessKey<LiteralDecimal>(modelBuilder, entity => entity.LiteralValueId, "literal_decimal_identity_key");
        ConfigureBusinessKey<LiteralInteger>(modelBuilder, entity => entity.LiteralValueId, "literal_integer_identity_key");
        ConfigureBusinessKey<LiteralText>(modelBuilder, entity => entity.LiteralValueId, "literal_text_identity_key");
        ConfigureBusinessKey<LiteralTimestamp>(modelBuilder, entity => entity.LiteralValueId, "literal_timestamp_identity_key");
        ConfigureBusinessKey<LiteralUuid>(modelBuilder, entity => entity.LiteralValueId, "literal_uuid_identity_key");
        ConfigureBusinessKey<ObjectMember>(modelBuilder, entity => new { entity.ObjectValueId, entity.PropertyDefinitionId }, "object_member_identity_key");
        ConfigureBusinessKey<PropertyConstraint>(modelBuilder, entity => new { entity.PropertyDefinitionId, entity.ConstraintCode }, "property_constraint_identity_key");
        ConfigureBusinessKey<TypeConstraint>(modelBuilder, entity => new { entity.TypeDefinitionId, entity.ConstraintCode }, "type_constraint_identity_key");
        ConfigureBusinessKey<TypeEnumeration>(modelBuilder, entity => entity.TypeDefinitionId, "type_enumeration_identity_key");
        ConfigureBusinessKey<ValueKind>(modelBuilder, entity => entity.Code, "value_kind_identity_key");
    }

    private static void ConfigureBusinessKey<TEntity>(
        ModelBuilder modelBuilder,
        Expression<Func<TEntity, object?>> keyExpression,
        string name)
        where TEntity : class
    {
        var entity = modelBuilder.Entity<TEntity>();
        var key = entity.HasAlternateKey(keyExpression).HasName(name);
        var indexes = entity.Metadata.GetIndexes()
            .Where(index => index.IsUnique && index.Properties.SequenceEqual(key.Metadata.Properties))
            .ToArray();
        foreach (var index in indexes)
        {
            entity.Metadata.RemoveIndex(index);
        }
    }

    private static void ConfigureDefaults(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PropertyDefinition>().Property(entity => entity.IsRequired).HasDefaultValue(false);
        modelBuilder.Entity<ModelDefinition>().Property(entity => entity.PublicId).HasDefaultValueSql("gen_random_uuid()");
        modelBuilder.Entity<ContentItem>().Property(entity => entity.PublicId).HasDefaultValueSql("gen_random_uuid()");
        modelBuilder.Entity<ModelVersion>().Property(entity => entity.Version).HasDefaultValue(0L).ValueGeneratedOnAdd();
        modelBuilder.Entity<ModelVersion>().Property(entity => entity.CreatedAt).HasDefaultValueSql("transaction_timestamp()").ValueGeneratedOnAdd();
        modelBuilder.Entity<ModelVersion>().Property(entity => entity.CreatedTransactionId).HasDefaultValueSql("pg_current_xact_id()::text::bigint").ValueGeneratedOnAdd();
        modelBuilder.Entity<ContentRevision>().Property(entity => entity.Version).HasDefaultValue(0L).ValueGeneratedOnAdd();
        modelBuilder.Entity<ContentRevision>().Property(entity => entity.CreatedAt).HasDefaultValueSql("transaction_timestamp()").ValueGeneratedOnAdd();
        modelBuilder.Entity<ContentRevision>().Property(entity => entity.CreatedTransactionId).HasDefaultValueSql("pg_current_xact_id()::text::bigint").ValueGeneratedOnAdd();
        modelBuilder.Entity<ModelActivation>().Property(entity => entity.Sequence).HasDefaultValue(0L).ValueGeneratedOnAdd();
        modelBuilder.Entity<ModelActivation>().Property(entity => entity.CreatedAt).HasDefaultValueSql("clock_timestamp()").ValueGeneratedOnAdd();
        modelBuilder.Entity<ContentActivation>().Property(entity => entity.Sequence).HasDefaultValue(0L).ValueGeneratedOnAdd();
        modelBuilder.Entity<ContentActivation>().Property(entity => entity.CreatedAt).HasDefaultValueSql("clock_timestamp()").ValueGeneratedOnAdd();
    }

    private static void ConfigureVersionRelations(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ModelVersion>().HasOne(entity => entity.ModelDefinition)
            .WithMany(entity => entity.ModelVersions)
            .HasForeignKey(entity => entity.ModelDefinitionId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ModelType>().HasOne(entity => entity.ModelVersion)
            .WithMany(entity => entity.ModelTypes)
            .HasForeignKey(entity => entity.ModelVersionId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ModelType>().HasOne(entity => entity.TypeDefinition)
            .WithMany(entity => entity.ModelTypes)
            .HasForeignKey(entity => entity.TypeDefinitionId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ContentRevision>().HasOne(entity => entity.ModelVersion)
            .WithMany(entity => entity.ContentRevisions)
            .HasForeignKey(entity => entity.ModelVersionId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ModelActivation>().HasOne(entity => entity.ModelDefinition)
            .WithMany(entity => entity.ModelActivations)
            .HasForeignKey(entity => entity.ModelDefinitionId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ModelActivation>().HasOne(entity => entity.ModelVersion)
            .WithMany(entity => entity.ModelActivations)
            .HasForeignKey(entity => entity.ModelVersionId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ContentActivation>().HasOne(entity => entity.ContentItem)
            .WithMany(entity => entity.ContentActivations)
            .HasForeignKey(entity => entity.ContentItemId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ContentActivation>().HasOne(entity => entity.ContentRevision)
            .WithMany(entity => entity.ContentActivations)
            .HasForeignKey(entity => entity.ContentRevisionId)
            .OnDelete(DeleteBehavior.NoAction);
    }

    private static void ConfigureChecks(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DesignNode>().ToTable(table =>
        {
            table.HasCheckConstraint("design_node_digest_check", "octet_length(digest) = 32");
            table.HasCheckConstraint("design_node_children_check", """
                (child_count = 0 AND height = 0)
                OR (kind IN ('array', 'object') AND child_count > 0 AND height BETWEEN 1 AND 128)
                """);
            table.HasCheckConstraint("design_node_value_check", """
                CASE num_nonnulls(text_value, number_value, boolean_value, data_value_id, source_revision_id)
                    WHEN 0 THEN kind IN ('array', 'object', 'null')
                    WHEN 1 THEN
                        (kind = 'text' AND text_value IS NOT NULL)
                        OR (kind = 'number' AND number_value IS NOT NULL)
                        OR (kind = 'boolean' AND boolean_value IS NOT NULL)
                        OR (kind = 'value' AND data_value_id IS NOT NULL)
                        OR (kind = 'source' AND source_revision_id IS NOT NULL)
                    ELSE false
                END
                """);
        });
        modelBuilder.Entity<DesignEdge>().ToTable(table =>
        {
            table.HasCheckConstraint("design_edge_position_check", "position >= 0");
            table.HasCheckConstraint("design_edge_name_check", "member_name <> ''");
        });
        modelBuilder.Entity<RevisionLayout>().ToTable(table =>
        {
            table.HasCheckConstraint("revision_layout_type_check", "shared_type ~ '^[a-z][a-z0-9_]*$'");
        });
        modelBuilder.Entity<ModelDefinition>().ToTable(table =>
        {
            table.HasCheckConstraint("model_definition_code_check", "code ~ '^[a-z][a-z0-9_]*$'");
        });
        modelBuilder.Entity<ModelVersion>().ToTable(table =>
        {
            table.HasCheckConstraint("model_version_created_at_check", "isfinite(created_at)");
            table.HasCheckConstraint("model_version_version_check", "version > 0");
            table.HasCheckConstraint("model_version_created_transaction_id_check", "created_transaction_id > 0");
        });
        modelBuilder.Entity<TypeDefinition>().ToTable(table =>
            table.HasCheckConstraint("type_definition_code_check", "code ~ '^[a-z][a-z0-9_]*$'"));
        modelBuilder.Entity<PropertyDefinition>().ToTable(table =>
            table.HasCheckConstraint("property_definition_code_check", "code ~ '^[a-z][a-z0-9_]*$'"));
        modelBuilder.Entity<LiteralValue>().ToTable(table =>
            table.HasCheckConstraint("literal_value_value_kind_code_check",
                "value_kind_code IN ('text', 'integer', 'decimal', 'boolean', 'timestamp', 'uuid', 'binary')"));
        modelBuilder.Entity<LiteralDecimal>().ToTable(table =>
            table.HasCheckConstraint("literal_decimal_value_check", "value::text NOT IN ('NaN', 'Infinity', '-Infinity')"));
        modelBuilder.Entity<LiteralTimestamp>().ToTable(table =>
            table.HasCheckConstraint("literal_timestamp_value_check", "isfinite(value)"));
        modelBuilder.Entity<EnumerationItem>().ToTable(table =>
            table.HasCheckConstraint("enumeration_item_position_check", "position >= 0"));
        modelBuilder.Entity<ContentRevision>().ToTable(table =>
        {
            table.HasCheckConstraint("content_revision_version_check", "version > 0");
            table.HasCheckConstraint("content_revision_created_at_check", "isfinite(created_at)");
            table.HasCheckConstraint("content_revision_created_transaction_id_check", "created_transaction_id > 0");
        });
        modelBuilder.Entity<ModelActivation>().ToTable(table =>
        {
            table.HasCheckConstraint("model_activation_sequence_check", "sequence > 0");
            table.HasCheckConstraint("model_activation_created_at_check", "isfinite(created_at)");
        });
        modelBuilder.Entity<ContentActivation>().ToTable(table =>
        {
            table.HasCheckConstraint("content_activation_sequence_check", "sequence > 0");
            table.HasCheckConstraint("content_activation_created_at_check", "isfinite(created_at)");
        });
        modelBuilder.Entity<ArrayItem>().ToTable(table =>
            table.HasCheckConstraint("array_item_position_check", "position >= 0"));
    }

    private static void ConfigureCatalogs(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ValueKind>().HasData(
            new { Id = 7L, Code = "text", IsScalar = true },
            new { Id = 5L, Code = "integer", IsScalar = true },
            new { Id = 4L, Code = "decimal", IsScalar = true },
            new { Id = 3L, Code = "boolean", IsScalar = true },
            new { Id = 8L, Code = "timestamp", IsScalar = true },
            new { Id = 9L, Code = "uuid", IsScalar = true },
            new { Id = 2L, Code = "binary", IsScalar = true },
            new { Id = 6L, Code = "object", IsScalar = false },
            new { Id = 1L, Code = "array", IsScalar = false });

        modelBuilder.Entity<ConstraintDefinition>().HasData(
            new { Id = 5L, Code = "min_length", ArgumentKindCode = "integer" },
            new { Id = 2L, Code = "max_length", ArgumentKindCode = "integer" },
            new { Id = 8L, Code = "pattern", ArgumentKindCode = "text" },
            new { Id = 4L, Code = "min_items", ArgumentKindCode = "integer" },
            new { Id = 1L, Code = "max_items", ArgumentKindCode = "integer" },
            new { Id = 6L, Code = "minimum", ArgumentKindCode = "decimal" },
            new { Id = 3L, Code = "maximum", ArgumentKindCode = "decimal" },
            new { Id = 7L, Code = "multiple_of", ArgumentKindCode = "decimal" });

        modelBuilder.Entity<ConstraintApplicability>().HasData(
            new { Id = 6L, ConstraintCode = "min_length", ValueKindCode = "text" },
            new { Id = 2L, ConstraintCode = "max_length", ValueKindCode = "text" },
            new { Id = 11L, ConstraintCode = "pattern", ValueKindCode = "text" },
            new { Id = 5L, ConstraintCode = "min_items", ValueKindCode = "array" },
            new { Id = 1L, ConstraintCode = "max_items", ValueKindCode = "array" },
            new { Id = 8L, ConstraintCode = "minimum", ValueKindCode = "integer" },
            new { Id = 7L, ConstraintCode = "minimum", ValueKindCode = "decimal" },
            new { Id = 4L, ConstraintCode = "maximum", ValueKindCode = "integer" },
            new { Id = 3L, ConstraintCode = "maximum", ValueKindCode = "decimal" },
            new { Id = 10L, ConstraintCode = "multiple_of", ValueKindCode = "integer" },
            new { Id = 9L, ConstraintCode = "multiple_of", ValueKindCode = "decimal" });
    }
}
