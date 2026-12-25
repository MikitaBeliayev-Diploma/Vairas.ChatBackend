using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Vairas.ChatBackend.Persistence.Migrations;
[DbContext(typeof(ChatDbContext))]
[Migration("20261202100000_AuditPageCursor")]
public partial class AuditPageCursor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Sql.Read("audit-page-cursor.sql"));
    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException("The audit page function is replaced forward only.");
}
