using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Vairas.ChatBackend.Persistence.Migrations;
[DbContext(typeof(ChatDbContext))]
[Migration("20261201100000_RejectedPreviewAudit")]
public partial class RejectedPreviewAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Sql.Read("rejected-preview-audit.sql"));
    protected override void Down(MigrationBuilder migrationBuilder) => throw new NotSupportedException("The guard is replaced forward only.");
}
