using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vairas.ChatBackend.Persistence.Migrations;

/// <summary>
/// Adds the two functions the service asks whether a person has already used an idempotency key to open or to
/// archive a conversation, in any school. No table changes.
/// </summary>
public partial class RequestKeyLookup : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Sql.Read("request-key-lookup.sql"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "DROP FUNCTION chat_creation_key_used(uuid,uuid); DROP FUNCTION chat_archive_key_used(uuid,uuid);"
        );
    }
}
