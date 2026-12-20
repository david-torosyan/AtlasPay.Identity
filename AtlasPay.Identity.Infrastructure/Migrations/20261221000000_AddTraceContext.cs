using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasPay.Identity.Infrastructure.Migrations;

public partial class AddTraceContext : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
            migrationBuilder.AddColumn<string>(
                name: "TraceParent",
                table: "OutboxMessages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TraceState",
                table: "OutboxMessages",
                type: "text",
                nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
            migrationBuilder.DropColumn(name: "TraceParent", table: "OutboxMessages");
            migrationBuilder.DropColumn(name: "TraceState", table: "OutboxMessages");
    }
}
