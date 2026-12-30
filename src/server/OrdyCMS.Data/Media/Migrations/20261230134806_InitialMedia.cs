using System;
using OrdyCMS.Data.PostgreSql;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace OrdyCMS.Data.Media.Migrations;

/// <inheritdoc />
public partial class _20261230134806_InitialMedia : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "media");

        migrationBuilder.CreateTable(
            name: "asset",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                public_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_asset", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "blob",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                storage_key = table.Column<Guid>(type: "uuid", nullable: false),
                sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                mime_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_blob", x => x.id);
                table.CheckConstraint("positive_size", "size > 0");
                table.CheckConstraint("sha256_length", "octet_length(sha256) = 32");
            });

        migrationBuilder.CreateTable(
            name: "folder",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                public_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_folder", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "reference",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                asset_id = table.Column<long>(type: "bigint", nullable: false),
                content_revision_id = table.Column<long>(type: "bigint", nullable: false),
                field = table.Column<string>(type: "character varying(117)", maxLength: 117, nullable: false),
                max_size_mb = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference", x => x.id);
                table.CheckConstraint("valid_limit", "max_size_mb > 0");
                table.ForeignKey(
                    name: "FK_reference_asset_asset_id",
                    column: x => x.asset_id,
                    principalSchema: "media",
                    principalTable: "asset",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "removal",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                asset_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_removal", x => x.id);
                table.ForeignKey(
                    name: "FK_removal_asset_asset_id",
                    column: x => x.asset_id,
                    principalSchema: "media",
                    principalTable: "asset",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "revision",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                asset_id = table.Column<long>(type: "bigint", nullable: false),
                blob_id = table.Column<long>(type: "bigint", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                alt = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_revision", x => x.id);
                table.UniqueConstraint("AK_revision_asset_id_version", x => new { x.asset_id, x.version });
                table.CheckConstraint("name_required", "btrim(name) <> ''");
                table.CheckConstraint("positive_version", "version > 0");
                table.ForeignKey(
                    name: "FK_revision_asset_asset_id",
                    column: x => x.asset_id,
                    principalSchema: "media",
                    principalTable: "asset",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_revision_blob_blob_id",
                    column: x => x.blob_id,
                    principalSchema: "media",
                    principalTable: "blob",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "folder_removal",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                folder_id = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_folder_removal", x => x.id);
                table.ForeignKey(
                    name: "FK_folder_removal_folder_folder_id",
                    column: x => x.folder_id,
                    principalSchema: "media",
                    principalTable: "folder",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "folder_revision",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                folder_id = table.Column<long>(type: "bigint", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false),
                parent_id = table.Column<long>(type: "bigint", nullable: true),
                name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_folder_revision", x => x.id);
                table.CheckConstraint("distinct_parent", "folder_id <> parent_id");
                table.CheckConstraint("folder_name_required", "btrim(name) <> ''");
                table.CheckConstraint("positive_folder_version", "version > 0");
                table.ForeignKey(
                    name: "FK_folder_revision_folder_folder_id",
                    column: x => x.folder_id,
                    principalSchema: "media",
                    principalTable: "folder",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_folder_revision_folder_parent_id",
                    column: x => x.parent_id,
                    principalSchema: "media",
                    principalTable: "folder",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "placement",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                asset_id = table.Column<long>(type: "bigint", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                folder_id = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_placement", x => x.id);
                table.CheckConstraint("positive_placement", "sequence > 0");
                table.ForeignKey(
                    name: "FK_placement_asset_asset_id",
                    column: x => x.asset_id,
                    principalSchema: "media",
                    principalTable: "asset",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_placement_folder_folder_id",
                    column: x => x.folder_id,
                    principalSchema: "media",
                    principalTable: "folder",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "reference_kind",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                reference_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reference_kind", x => x.id);
                table.ForeignKey(
                    name: "FK_reference_kind_reference_reference_id",
                    column: x => x.reference_id,
                    principalSchema: "media",
                    principalTable: "reference",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "publication",
            schema: "media",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                asset_id = table.Column<long>(type: "bigint", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_publication", x => x.id);
                table.CheckConstraint("positive_sequence", "sequence > 0");
                table.ForeignKey(
                    name: "FK_publication_asset_asset_id",
                    column: x => x.asset_id,
                    principalSchema: "media",
                    principalTable: "asset",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_publication_revision_asset_id_version",
                    columns: x => new { x.asset_id, x.version },
                    principalSchema: "media",
                    principalTable: "revision",
                    principalColumns: new[] { "asset_id", "version" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_asset_public_id",
            schema: "media",
            table: "asset",
            column: "public_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_blob_storage_key",
            schema: "media",
            table: "blob",
            column: "storage_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_folder_public_id",
            schema: "media",
            table: "folder",
            column: "public_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_folder_removal_folder_id",
            schema: "media",
            table: "folder_removal",
            column: "folder_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_folder_revision_folder_id_version",
            schema: "media",
            table: "folder_revision",
            columns: new[] { "folder_id", "version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_folder_revision_parent_id",
            schema: "media",
            table: "folder_revision",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "IX_placement_asset_id_sequence",
            schema: "media",
            table: "placement",
            columns: new[] { "asset_id", "sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_placement_folder_id",
            schema: "media",
            table: "placement",
            column: "folder_id");

        migrationBuilder.CreateIndex(
            name: "IX_publication_asset_id_sequence",
            schema: "media",
            table: "publication",
            columns: new[] { "asset_id", "sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_publication_asset_id_version",
            schema: "media",
            table: "publication",
            columns: new[] { "asset_id", "version" });

        migrationBuilder.CreateIndex(
            name: "IX_reference_asset_id_content_revision_id_field",
            schema: "media",
            table: "reference",
            columns: new[] { "asset_id", "content_revision_id", "field" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_reference_content_revision_id",
            schema: "media",
            table: "reference",
            column: "content_revision_id");

        migrationBuilder.CreateIndex(
            name: "IX_reference_kind_reference_id_kind",
            schema: "media",
            table: "reference_kind",
            columns: new[] { "reference_id", "kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_removal_asset_id",
            schema: "media",
            table: "removal",
            column: "asset_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_revision_blob_id",
            schema: "media",
            table: "revision",
            column: "blob_id");

        MediaInitialBehaviorV1.Up(migrationBuilder);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "folder_removal",
            schema: "media");

        migrationBuilder.DropTable(
            name: "folder_revision",
            schema: "media");

        migrationBuilder.DropTable(
            name: "placement",
            schema: "media");

        migrationBuilder.DropTable(
            name: "publication",
            schema: "media");

        migrationBuilder.DropTable(
            name: "reference_kind",
            schema: "media");

        migrationBuilder.DropTable(
            name: "removal",
            schema: "media");

        migrationBuilder.DropTable(
            name: "folder",
            schema: "media");

        migrationBuilder.DropTable(
            name: "revision",
            schema: "media");

        migrationBuilder.DropTable(
            name: "reference",
            schema: "media");

        migrationBuilder.DropTable(
            name: "blob",
            schema: "media");

        migrationBuilder.DropTable(
            name: "asset",
            schema: "media");

        MediaInitialBehaviorV1.Down(migrationBuilder);
    }
}
