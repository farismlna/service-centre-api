using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceCentre.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TicketPartsDeleteOrphans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TicketParts_ServiceTickets_TicketId",
                table: "TicketParts");

            migrationBuilder.AddForeignKey(
                name: "FK_TicketParts_ServiceTickets_TicketId",
                table: "TicketParts",
                column: "TicketId",
                principalTable: "ServiceTickets",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TicketParts_ServiceTickets_TicketId",
                table: "TicketParts");

            migrationBuilder.AddForeignKey(
                name: "FK_TicketParts_ServiceTickets_TicketId",
                table: "TicketParts",
                column: "TicketId",
                principalTable: "ServiceTickets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
