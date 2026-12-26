using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vairas.ChatBackend.Persistence.Migrations;

/// <summary>
/// Stores the status of a conversation, the role of a message, the status of a run and the effect and status of a
/// tool invocation as text holding the C# name of the value, and drops the five enum types. No value changes: the
/// labels of the types already were those names.
/// </summary>
public partial class EnumsAsText : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Sql.Read("enums-as-text.sql"));
    }

    /// <summary>Unlike the earlier migrations this one removes nothing, so it can be rolled back.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Sql.Read("enums-as-text-rollback.sql"));
    }
}
