using Microsoft.EntityFrameworkCore.Migrations;
namespace Vairas.ChatBackend.Persistance.Migrations;
public partial class AuditActor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Sql.Read("audit-actor.sql"));
    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException("The audit projection is replaced forward only.");
}
