using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vairas.ChatBackend.Persistence.Migrations;

/// <summary>Limits the role of a message to the values the service knows.</summary>
public partial class MessageRoleCheck : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Sql.Read("message-role-check.sql"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE chat_message DROP CONSTRAINT message_role_known;");
    }
}
