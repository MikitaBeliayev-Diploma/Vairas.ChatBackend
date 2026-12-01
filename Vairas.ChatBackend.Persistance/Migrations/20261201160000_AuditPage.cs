using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Vairas.ChatBackend.Persistance.Migrations;
[DbContext(typeof(ChatDbContext))]
[Migration("20261201160000_AuditPage")]
public partial class AuditPage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Sql.Read("audit-page.sql"));
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP FUNCTION chat_audit_page(uuid,int,timestamptz,text,text,uuid);");
}
