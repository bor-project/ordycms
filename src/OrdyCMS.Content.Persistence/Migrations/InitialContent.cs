using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace OrdyCMS.Content.Persistence.Migrations;

[DbContext(typeof(ContentMigrationDbContext))]
[Migration("20261128000100_InitialContent")]
public sealed class InitialContent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(ReadScript("001_initial.up.sql"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(ReadScript("001_initial.down.sql"));
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        ContentMigrationModel.Configure(modelBuilder);
    }

    private static string ReadScript(string name)
    {
        using (var stream = typeof(InitialContent).Assembly.GetManifestResourceStream($"OrdyCMS.Content.Database.{name}")
            ?? throw new InvalidOperationException($"Migration resource '{name}' was not found."))
        {
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd();
            }
        }
    }
}
