using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace OrdyCMS.Data.Migrations;

/// <inheritdoc />
public partial class _20261230084951_InitialContent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "content");

        migrationBuilder.CreateTable(
            name: "content_item",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                public_id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()")
            },
            constraints: table =>
            {
                table.PrimaryKey("content_item_pkey", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "model_definition",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                public_id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()")
            },
            constraints: table =>
            {
                table.PrimaryKey("model_definition_pkey", x => x.id);
                table.CheckConstraint("model_definition_code_check", "code ~ '^[a-z][a-z0-9_]*$'");
            });

        migrationBuilder.CreateTable(
            name: "value_kind",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'10', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_scalar = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("value_kind_pkey", x => x.id);
                table.UniqueConstraint("value_kind_identity_key", x => x.code);
            });

        migrationBuilder.CreateTable(
            name: "content_removal",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_item_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "transaction_timestamp()")
            },
            constraints: table =>
            {
                table.PrimaryKey("content_removal_pkey", x => x.id);
                table.ForeignKey(
                    name: "content_removal_content_item_id_fkey",
                    column: x => x.content_item_id,
                    principalSchema: "content",
                    principalTable: "content_item",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "model_version",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                model_definition_id = table.Column<long>(type: "bigint", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "transaction_timestamp()"),
                created_transaction_id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "pg_current_xact_id()::text::bigint")
            },
            constraints: table =>
            {
                table.PrimaryKey("model_version_pkey", x => x.id);
                table.CheckConstraint("model_version_created_at_check", "isfinite(created_at)");
                table.CheckConstraint("model_version_created_transaction_id_check", "created_transaction_id > 0");
                table.CheckConstraint("model_version_version_check", "version > 0");
                table.ForeignKey(
                    name: "model_version_model_definition_id_fkey",
                    column: x => x.model_definition_id,
                    principalSchema: "content",
                    principalTable: "model_definition",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "constraint_definition",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'9', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                argument_kind_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("constraint_definition_pkey", x => x.id);
                table.UniqueConstraint("constraint_definition_identity_key", x => x.code);
                table.ForeignKey(
                    name: "constraint_definition_argument_kind_code_fkey",
                    column: x => x.argument_kind_code,
                    principalSchema: "content",
                    principalTable: "value_kind",
                    principalColumn: "code");
            });

        migrationBuilder.CreateTable(
            name: "literal_value",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                value_kind_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_value_pkey", x => x.id);
                table.CheckConstraint("literal_value_value_kind_code_check", "value_kind_code IN ('text', 'integer', 'decimal', 'boolean', 'timestamp', 'uuid', 'binary')");
                table.ForeignKey(
                    name: "literal_value_value_kind_code_fkey",
                    column: x => x.value_kind_code,
                    principalSchema: "content",
                    principalTable: "value_kind",
                    principalColumn: "code");
            });

        migrationBuilder.CreateTable(
            name: "model_activation",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                model_definition_id = table.Column<long>(type: "bigint", nullable: false),
                model_version_id = table.Column<long>(type: "bigint", nullable: true),
                sequence = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
            },
            constraints: table =>
            {
                table.PrimaryKey("model_activation_pkey", x => x.id);
                table.CheckConstraint("model_activation_created_at_check", "isfinite(created_at)");
                table.CheckConstraint("model_activation_sequence_check", "sequence > 0");
                table.ForeignKey(
                    name: "model_activation_model_definition_id_fkey",
                    column: x => x.model_definition_id,
                    principalSchema: "content",
                    principalTable: "model_definition",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "model_activation_model_version_id_fkey",
                    column: x => x.model_version_id,
                    principalSchema: "content",
                    principalTable: "model_version",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "type_definition",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                model_version_id = table.Column<long>(type: "bigint", nullable: false),
                code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                value_kind_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("type_definition_pkey", x => x.id);
                table.CheckConstraint("type_definition_code_check", "code ~ '^[a-z][a-z0-9_]*$'");
                table.ForeignKey(
                    name: "type_definition_model_version_id_fkey",
                    column: x => x.model_version_id,
                    principalSchema: "content",
                    principalTable: "model_version",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "type_definition_value_kind_code_fkey",
                    column: x => x.value_kind_code,
                    principalSchema: "content",
                    principalTable: "value_kind",
                    principalColumn: "code");
            });

        migrationBuilder.CreateTable(
            name: "constraint_applicability",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'12', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                constraint_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                value_kind_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("constraint_applicability_pkey", x => x.id);
                table.UniqueConstraint("constraint_applicability_identity_key", x => new { x.constraint_code, x.value_kind_code });
                table.ForeignKey(
                    name: "constraint_applicability_constraint_code_fkey",
                    column: x => x.constraint_code,
                    principalSchema: "content",
                    principalTable: "constraint_definition",
                    principalColumn: "code");
                table.ForeignKey(
                    name: "constraint_applicability_value_kind_code_fkey",
                    column: x => x.value_kind_code,
                    principalSchema: "content",
                    principalTable: "value_kind",
                    principalColumn: "code");
            });

        migrationBuilder.CreateTable(
            name: "literal_binary",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_binary_pkey", x => x.id);
                table.UniqueConstraint("literal_binary_identity_key", x => x.literal_value_id);
                table.ForeignKey(
                    name: "literal_binary_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "literal_boolean",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_boolean_pkey", x => x.id);
                table.UniqueConstraint("literal_boolean_identity_key", x => x.literal_value_id);
                table.ForeignKey(
                    name: "literal_boolean_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "literal_decimal",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<decimal>(type: "numeric", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_decimal_pkey", x => x.id);
                table.UniqueConstraint("literal_decimal_identity_key", x => x.literal_value_id);
                table.CheckConstraint("literal_decimal_value_check", "value::text NOT IN ('NaN', 'Infinity', '-Infinity')");
                table.ForeignKey(
                    name: "literal_decimal_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "literal_integer",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_integer_pkey", x => x.id);
                table.UniqueConstraint("literal_integer_identity_key", x => x.literal_value_id);
                table.ForeignKey(
                    name: "literal_integer_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "literal_text",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_text_pkey", x => x.id);
                table.UniqueConstraint("literal_text_identity_key", x => x.literal_value_id);
                table.ForeignKey(
                    name: "literal_text_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "literal_timestamp",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_timestamp_pkey", x => x.id);
                table.UniqueConstraint("literal_timestamp_identity_key", x => x.literal_value_id);
                table.CheckConstraint("literal_timestamp_value_check", "isfinite(value)");
                table.ForeignKey(
                    name: "literal_timestamp_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "literal_uuid",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                value = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("literal_uuid_pkey", x => x.id);
                table.UniqueConstraint("literal_uuid_identity_key", x => x.literal_value_id);
                table.ForeignKey(
                    name: "literal_uuid_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "array_definition",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false),
                item_type_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("array_definition_pkey", x => x.id);
                table.UniqueConstraint("array_definition_identity_key", x => x.type_definition_id);
                table.ForeignKey(
                    name: "array_definition_item_type_id_fkey",
                    column: x => x.item_type_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "array_definition_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "content_revision",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_item_id = table.Column<long>(type: "bigint", nullable: false),
                model_version_id = table.Column<long>(type: "bigint", nullable: false),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "transaction_timestamp()"),
                created_transaction_id = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "pg_current_xact_id()::text::bigint")
            },
            constraints: table =>
            {
                table.PrimaryKey("content_revision_pkey", x => x.id);
                table.CheckConstraint("content_revision_created_at_check", "isfinite(created_at)");
                table.CheckConstraint("content_revision_created_transaction_id_check", "created_transaction_id > 0");
                table.CheckConstraint("content_revision_version_check", "version > 0");
                table.ForeignKey(
                    name: "content_revision_content_item_id_fkey",
                    column: x => x.content_item_id,
                    principalSchema: "content",
                    principalTable: "content_item",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "content_revision_model_version_id_fkey",
                    column: x => x.model_version_id,
                    principalSchema: "content",
                    principalTable: "model_version",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "content_revision_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "model_type",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                model_version_id = table.Column<long>(type: "bigint", nullable: false),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("model_type_pkey", x => x.id);
                table.ForeignKey(
                    name: "model_type_model_version_id_fkey",
                    column: x => x.model_version_id,
                    principalSchema: "content",
                    principalTable: "model_version",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "model_type_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "property_definition",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                owner_type_id = table.Column<long>(type: "bigint", nullable: false),
                code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                value_type_id = table.Column<long>(type: "bigint", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("property_definition_pkey", x => x.id);
                table.CheckConstraint("property_definition_code_check", "code ~ '^[a-z][a-z0-9_]*$'");
                table.ForeignKey(
                    name: "property_definition_owner_type_id_fkey",
                    column: x => x.owner_type_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "property_definition_value_type_id_fkey",
                    column: x => x.value_type_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "type_constraint",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false),
                constraint_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                argument_value_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("type_constraint_pkey", x => x.id);
                table.UniqueConstraint("type_constraint_identity_key", x => new { x.type_definition_id, x.constraint_code });
                table.ForeignKey(
                    name: "type_constraint_argument_value_id_fkey",
                    column: x => x.argument_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "type_constraint_constraint_code_fkey",
                    column: x => x.constraint_code,
                    principalSchema: "content",
                    principalTable: "constraint_definition",
                    principalColumn: "code");
                table.ForeignKey(
                    name: "type_constraint_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "type_enumeration",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("type_enumeration_pkey", x => x.id);
                table.UniqueConstraint("type_enumeration_identity_key", x => x.type_definition_id);
                table.ForeignKey(
                    name: "type_enumeration_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "content_activation",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_item_id = table.Column<long>(type: "bigint", nullable: false),
                content_revision_id = table.Column<long>(type: "bigint", nullable: true),
                sequence = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
            },
            constraints: table =>
            {
                table.PrimaryKey("content_activation_pkey", x => x.id);
                table.CheckConstraint("content_activation_created_at_check", "isfinite(created_at)");
                table.CheckConstraint("content_activation_sequence_check", "sequence > 0");
                table.ForeignKey(
                    name: "content_activation_content_item_id_fkey",
                    column: x => x.content_item_id,
                    principalSchema: "content",
                    principalTable: "content_item",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "content_activation_content_revision_id_fkey",
                    column: x => x.content_revision_id,
                    principalSchema: "content",
                    principalTable: "content_revision",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "data_value",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_revision_id = table.Column<long>(type: "bigint", nullable: false),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false),
                literal_value_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("data_value_pkey", x => x.id);
                table.ForeignKey(
                    name: "data_value_content_revision_id_fkey",
                    column: x => x.content_revision_id,
                    principalSchema: "content",
                    principalTable: "content_revision",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "data_value_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "data_value_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_definition",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "static_instance",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_revision_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("static_instance_pkey", x => x.id);
                table.ForeignKey(
                    name: "static_instance_content_revision_id_fkey",
                    column: x => x.content_revision_id,
                    principalSchema: "content",
                    principalTable: "content_revision",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "property_constraint",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                property_definition_id = table.Column<long>(type: "bigint", nullable: false),
                constraint_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                argument_value_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("property_constraint_pkey", x => x.id);
                table.UniqueConstraint("property_constraint_identity_key", x => new { x.property_definition_id, x.constraint_code });
                table.ForeignKey(
                    name: "property_constraint_argument_value_id_fkey",
                    column: x => x.argument_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "property_constraint_constraint_code_fkey",
                    column: x => x.constraint_code,
                    principalSchema: "content",
                    principalTable: "constraint_definition",
                    principalColumn: "code");
                table.ForeignKey(
                    name: "property_constraint_property_definition_id_fkey",
                    column: x => x.property_definition_id,
                    principalSchema: "content",
                    principalTable: "property_definition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "enumeration_item",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                type_definition_id = table.Column<long>(type: "bigint", nullable: false),
                literal_value_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("enumeration_item_pkey", x => x.id);
                table.CheckConstraint("enumeration_item_position_check", "position >= 0");
                table.ForeignKey(
                    name: "enumeration_item_literal_value_id_fkey",
                    column: x => x.literal_value_id,
                    principalSchema: "content",
                    principalTable: "literal_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "enumeration_item_type_definition_id_fkey",
                    column: x => x.type_definition_id,
                    principalSchema: "content",
                    principalTable: "type_enumeration",
                    principalColumn: "type_definition_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "array_item",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                array_value_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                item_value_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("array_item_pkey", x => x.id);
                table.UniqueConstraint("array_item_identity_key", x => new { x.array_value_id, x.position });
                table.CheckConstraint("array_item_position_check", "position >= 0");
                table.ForeignKey(
                    name: "array_item_array_value_id_fkey",
                    column: x => x.array_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "array_item_item_value_id_fkey",
                    column: x => x.item_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "content_root",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_revision_id = table.Column<long>(type: "bigint", nullable: false),
                root_value_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("content_root_pkey", x => x.id);
                table.UniqueConstraint("content_root_identity_key", x => x.content_revision_id);
                table.ForeignKey(
                    name: "content_root_content_revision_id_fkey",
                    column: x => x.content_revision_id,
                    principalSchema: "content",
                    principalTable: "content_revision",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "content_root_root_value_id_fkey",
                    column: x => x.root_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "design_node",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                digest = table.Column<byte[]>(type: "bytea", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                height = table.Column<int>(type: "integer", nullable: false),
                child_count = table.Column<int>(type: "integer", nullable: false),
                text_value = table.Column<string>(type: "text", nullable: true),
                number_value = table.Column<long>(type: "bigint", nullable: true),
                boolean_value = table.Column<bool>(type: "boolean", nullable: true),
                data_value_id = table.Column<long>(type: "bigint", nullable: true),
                source_revision_id = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("design_node_pkey", x => x.id);
                table.CheckConstraint("design_node_children_check", "(child_count = 0 AND height = 0)\nOR (kind IN ('array', 'object') AND child_count > 0 AND height BETWEEN 1 AND 128)");
                table.CheckConstraint("design_node_digest_check", "octet_length(digest) = 32");
                table.CheckConstraint("design_node_value_check", "CASE num_nonnulls(text_value, number_value, boolean_value, data_value_id, source_revision_id)\n    WHEN 0 THEN kind IN ('array', 'object', 'null')\n    WHEN 1 THEN\n        (kind = 'text' AND text_value IS NOT NULL)\n        OR (kind = 'number' AND number_value IS NOT NULL)\n        OR (kind = 'boolean' AND boolean_value IS NOT NULL)\n        OR (kind = 'value' AND data_value_id IS NOT NULL)\n        OR (kind = 'source' AND source_revision_id IS NOT NULL)\n    ELSE false\nEND");
                table.ForeignKey(
                    name: "design_node_data_value_id_fkey",
                    column: x => x.data_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "design_node_source_revision_id_fkey",
                    column: x => x.source_revision_id,
                    principalSchema: "content",
                    principalTable: "content_revision",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "instance_reference",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                data_value_id = table.Column<long>(type: "bigint", nullable: false),
                target_content_item_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("instance_reference_pkey", x => x.id);
                table.ForeignKey(
                    name: "instance_reference_data_value_id_fkey",
                    column: x => x.data_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "instance_reference_target_content_item_id_fkey",
                    column: x => x.target_content_item_id,
                    principalSchema: "content",
                    principalTable: "content_item",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "object_member",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                object_value_id = table.Column<long>(type: "bigint", nullable: false),
                property_definition_id = table.Column<long>(type: "bigint", nullable: false),
                member_value_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("object_member_pkey", x => x.id);
                table.UniqueConstraint("object_member_identity_key", x => new { x.object_value_id, x.property_definition_id });
                table.ForeignKey(
                    name: "object_member_member_value_id_fkey",
                    column: x => x.member_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "object_member_object_value_id_fkey",
                    column: x => x.object_value_id,
                    principalSchema: "content",
                    principalTable: "data_value",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "object_member_property_definition_id_fkey",
                    column: x => x.property_definition_id,
                    principalSchema: "content",
                    principalTable: "property_definition",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "design_edge",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                parent_id = table.Column<long>(type: "bigint", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                member_name = table.Column<string>(type: "text", nullable: true),
                child_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("design_edge_pkey", x => x.id);
                table.CheckConstraint("design_edge_name_check", "member_name <> ''");
                table.CheckConstraint("design_edge_position_check", "position >= 0");
                table.ForeignKey(
                    name: "design_edge_child_id_fkey",
                    column: x => x.child_id,
                    principalSchema: "content",
                    principalTable: "design_node",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "design_edge_parent_id_fkey",
                    column: x => x.parent_id,
                    principalSchema: "content",
                    principalTable: "design_node",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "model_design",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                model_version_id = table.Column<long>(type: "bigint", nullable: false),
                root_node_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("model_design_pkey", x => x.id);
                table.ForeignKey(
                    name: "model_design_model_version_id_fkey",
                    column: x => x.model_version_id,
                    principalSchema: "content",
                    principalTable: "model_version",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "model_design_root_node_id_fkey",
                    column: x => x.root_node_id,
                    principalSchema: "content",
                    principalTable: "design_node",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "revision_layout",
            schema: "content",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                content_revision_id = table.Column<long>(type: "bigint", nullable: false),
                root_node_id = table.Column<long>(type: "bigint", nullable: false),
                shared_type = table.Column<string>(type: "text", nullable: true),
                name = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("revision_layout_pkey", x => x.id);
                table.CheckConstraint("revision_layout_type_check", "shared_type ~ '^[a-z][a-z0-9_]*$'");
                table.ForeignKey(
                    name: "revision_layout_content_revision_id_fkey",
                    column: x => x.content_revision_id,
                    principalSchema: "content",
                    principalTable: "content_revision",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "revision_layout_root_node_id_fkey",
                    column: x => x.root_node_id,
                    principalSchema: "content",
                    principalTable: "design_node",
                    principalColumn: "id");
            });

        migrationBuilder.InsertData(
            schema: "content",
            table: "value_kind",
            columns: new[] { "id", "code", "is_scalar" },
            values: new object[,]
            {
                { 1L, "array", false },
                { 2L, "binary", true },
                { 3L, "boolean", true },
                { 4L, "decimal", true },
                { 5L, "integer", true },
                { 6L, "object", false },
                { 7L, "text", true },
                { 8L, "timestamp", true },
                { 9L, "uuid", true }
            });

        migrationBuilder.InsertData(
            schema: "content",
            table: "constraint_definition",
            columns: new[] { "id", "argument_kind_code", "code" },
            values: new object[,]
            {
                { 1L, "integer", "max_items" },
                { 2L, "integer", "max_length" },
                { 3L, "decimal", "maximum" },
                { 4L, "integer", "min_items" },
                { 5L, "integer", "min_length" },
                { 6L, "decimal", "minimum" },
                { 7L, "decimal", "multiple_of" },
                { 8L, "text", "pattern" }
            });

        migrationBuilder.InsertData(
            schema: "content",
            table: "constraint_applicability",
            columns: new[] { "id", "constraint_code", "value_kind_code" },
            values: new object[,]
            {
                { 1L, "max_items", "array" },
                { 2L, "max_length", "text" },
                { 3L, "maximum", "decimal" },
                { 4L, "maximum", "integer" },
                { 5L, "min_items", "array" },
                { 6L, "min_length", "text" },
                { 7L, "minimum", "decimal" },
                { 8L, "minimum", "integer" },
                { 9L, "multiple_of", "decimal" },
                { 10L, "multiple_of", "integer" },
                { 11L, "pattern", "text" }
            });

        migrationBuilder.CreateIndex(
            name: "array_definition_item_type_idx",
            schema: "content",
            table: "array_definition",
            column: "item_type_id");

        migrationBuilder.CreateIndex(
            name: "array_item_value_idx",
            schema: "content",
            table: "array_item",
            column: "item_value_id");

        migrationBuilder.CreateIndex(
            name: "IX_constraint_applicability_value_kind_code",
            schema: "content",
            table: "constraint_applicability",
            column: "value_kind_code");

        migrationBuilder.CreateIndex(
            name: "IX_constraint_definition_argument_kind_code",
            schema: "content",
            table: "constraint_definition",
            column: "argument_kind_code");

        migrationBuilder.CreateIndex(
            name: "content_activation_content_revision_idx",
            schema: "content",
            table: "content_activation",
            column: "content_revision_id");

        migrationBuilder.CreateIndex(
            name: "content_activation_item_sequence_key",
            schema: "content",
            table: "content_activation",
            columns: new[] { "content_item_id", "sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "content_item_public_id_key",
            schema: "content",
            table: "content_item",
            column: "public_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "content_removal_item_idx",
            schema: "content",
            table: "content_removal",
            column: "content_item_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "content_revision_item_version_key",
            schema: "content",
            table: "content_revision",
            columns: new[] { "content_item_id", "version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "content_revision_model_version_idx",
            schema: "content",
            table: "content_revision",
            column: "model_version_id");

        migrationBuilder.CreateIndex(
            name: "content_revision_type_idx",
            schema: "content",
            table: "content_revision",
            column: "type_definition_id");

        migrationBuilder.CreateIndex(
            name: "content_root_root_value_idx",
            schema: "content",
            table: "content_root",
            column: "root_value_id");

        migrationBuilder.CreateIndex(
            name: "data_value_content_revision_idx",
            schema: "content",
            table: "data_value",
            column: "content_revision_id");

        migrationBuilder.CreateIndex(
            name: "data_value_literal_idx",
            schema: "content",
            table: "data_value",
            column: "literal_value_id");

        migrationBuilder.CreateIndex(
            name: "data_value_type_idx",
            schema: "content",
            table: "data_value",
            column: "type_definition_id");

        migrationBuilder.CreateIndex(
            name: "design_edge_child_idx",
            schema: "content",
            table: "design_edge",
            column: "child_id");

        migrationBuilder.CreateIndex(
            name: "design_edge_name_idx",
            schema: "content",
            table: "design_edge",
            columns: new[] { "parent_id", "member_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "design_edge_position_idx",
            schema: "content",
            table: "design_edge",
            columns: new[] { "parent_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "design_node_digest_idx",
            schema: "content",
            table: "design_node",
            column: "digest",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "design_node_revision_idx",
            schema: "content",
            table: "design_node",
            column: "source_revision_id");

        migrationBuilder.CreateIndex(
            name: "design_node_value_idx",
            schema: "content",
            table: "design_node",
            column: "data_value_id");

        migrationBuilder.CreateIndex(
            name: "enumeration_item_literal_idx",
            schema: "content",
            table: "enumeration_item",
            column: "literal_value_id");

        migrationBuilder.CreateIndex(
            name: "enumeration_item_type_definition_id_literal_value_id_key",
            schema: "content",
            table: "enumeration_item",
            columns: new[] { "type_definition_id", "literal_value_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "enumeration_item_type_definition_id_position_key",
            schema: "content",
            table: "enumeration_item",
            columns: new[] { "type_definition_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "instance_reference_target_idx",
            schema: "content",
            table: "instance_reference",
            column: "target_content_item_id");

        migrationBuilder.CreateIndex(
            name: "instance_reference_value_idx",
            schema: "content",
            table: "instance_reference",
            column: "data_value_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_literal_value_value_kind_code",
            schema: "content",
            table: "literal_value",
            column: "value_kind_code");

        migrationBuilder.CreateIndex(
            name: "model_activation_definition_sequence_key",
            schema: "content",
            table: "model_activation",
            columns: new[] { "model_definition_id", "sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "model_activation_model_version_idx",
            schema: "content",
            table: "model_activation",
            column: "model_version_id");

        migrationBuilder.CreateIndex(
            name: "model_definition_code_key",
            schema: "content",
            table: "model_definition",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "model_definition_public_id_key",
            schema: "content",
            table: "model_definition",
            column: "public_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "model_design_root_idx",
            schema: "content",
            table: "model_design",
            column: "root_node_id");

        migrationBuilder.CreateIndex(
            name: "model_design_version_idx",
            schema: "content",
            table: "model_design",
            column: "model_version_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "model_type_model_version_id_type_definition_id_key",
            schema: "content",
            table: "model_type",
            columns: new[] { "model_version_id", "type_definition_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "model_type_type_definition_idx",
            schema: "content",
            table: "model_type",
            column: "type_definition_id");

        migrationBuilder.CreateIndex(
            name: "model_version_definition_version_key",
            schema: "content",
            table: "model_version",
            columns: new[] { "model_definition_id", "version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "object_member_property_idx",
            schema: "content",
            table: "object_member",
            column: "property_definition_id");

        migrationBuilder.CreateIndex(
            name: "object_member_value_idx",
            schema: "content",
            table: "object_member",
            column: "member_value_id");

        migrationBuilder.CreateIndex(
            name: "IX_property_constraint_constraint_code",
            schema: "content",
            table: "property_constraint",
            column: "constraint_code");

        migrationBuilder.CreateIndex(
            name: "property_constraint_argument_idx",
            schema: "content",
            table: "property_constraint",
            column: "argument_value_id");

        migrationBuilder.CreateIndex(
            name: "property_definition_owner_type_id_code_key",
            schema: "content",
            table: "property_definition",
            columns: new[] { "owner_type_id", "code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "property_definition_value_type_idx",
            schema: "content",
            table: "property_definition",
            column: "value_type_id");

        migrationBuilder.CreateIndex(
            name: "revision_layout_revision_idx",
            schema: "content",
            table: "revision_layout",
            column: "content_revision_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "revision_layout_root_idx",
            schema: "content",
            table: "revision_layout",
            column: "root_node_id");

        migrationBuilder.CreateIndex(
            name: "revision_layout_shared_idx",
            schema: "content",
            table: "revision_layout",
            column: "shared_type");

        migrationBuilder.CreateIndex(
            name: "static_instance_revision_idx",
            schema: "content",
            table: "static_instance",
            column: "content_revision_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_type_constraint_constraint_code",
            schema: "content",
            table: "type_constraint",
            column: "constraint_code");

        migrationBuilder.CreateIndex(
            name: "type_constraint_argument_idx",
            schema: "content",
            table: "type_constraint",
            column: "argument_value_id");

        migrationBuilder.CreateIndex(
            name: "type_definition_kind_idx",
            schema: "content",
            table: "type_definition",
            column: "value_kind_code");

        migrationBuilder.CreateIndex(
            name: "type_definition_model_version_id_code_key",
            schema: "content",
            table: "type_definition",
            columns: new[] { "model_version_id", "code" },
            unique: true);
        global::OrdyCMS.Data.PostgreSql.ContentInitialBehaviorV1.Up(migrationBuilder);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        global::OrdyCMS.Data.PostgreSql.ContentInitialBehaviorV1.Down(migrationBuilder);
        migrationBuilder.DropTable(
            name: "array_definition",
            schema: "content");

        migrationBuilder.DropTable(
            name: "array_item",
            schema: "content");

        migrationBuilder.DropTable(
            name: "constraint_applicability",
            schema: "content");

        migrationBuilder.DropTable(
            name: "content_activation",
            schema: "content");

        migrationBuilder.DropTable(
            name: "content_removal",
            schema: "content");

        migrationBuilder.DropTable(
            name: "content_root",
            schema: "content");

        migrationBuilder.DropTable(
            name: "design_edge",
            schema: "content");

        migrationBuilder.DropTable(
            name: "enumeration_item",
            schema: "content");

        migrationBuilder.DropTable(
            name: "instance_reference",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_binary",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_boolean",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_decimal",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_integer",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_text",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_timestamp",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_uuid",
            schema: "content");

        migrationBuilder.DropTable(
            name: "model_activation",
            schema: "content");

        migrationBuilder.DropTable(
            name: "model_design",
            schema: "content");

        migrationBuilder.DropTable(
            name: "model_type",
            schema: "content");

        migrationBuilder.DropTable(
            name: "object_member",
            schema: "content");

        migrationBuilder.DropTable(
            name: "property_constraint",
            schema: "content");

        migrationBuilder.DropTable(
            name: "revision_layout",
            schema: "content");

        migrationBuilder.DropTable(
            name: "static_instance",
            schema: "content");

        migrationBuilder.DropTable(
            name: "type_constraint",
            schema: "content");

        migrationBuilder.DropTable(
            name: "type_enumeration",
            schema: "content");

        migrationBuilder.DropTable(
            name: "property_definition",
            schema: "content");

        migrationBuilder.DropTable(
            name: "design_node",
            schema: "content");

        migrationBuilder.DropTable(
            name: "constraint_definition",
            schema: "content");

        migrationBuilder.DropTable(
            name: "data_value",
            schema: "content");

        migrationBuilder.DropTable(
            name: "content_revision",
            schema: "content");

        migrationBuilder.DropTable(
            name: "literal_value",
            schema: "content");

        migrationBuilder.DropTable(
            name: "content_item",
            schema: "content");

        migrationBuilder.DropTable(
            name: "type_definition",
            schema: "content");

        migrationBuilder.DropTable(
            name: "model_version",
            schema: "content");

        migrationBuilder.DropTable(
            name: "value_kind",
            schema: "content");

        migrationBuilder.DropTable(
            name: "model_definition",
            schema: "content");
        migrationBuilder.DropSchema(name: "content");
    }
}
