using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class CaptureTicketFiscalIdentity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ticket_legal_entity_id",
            table: "sales",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ticket_legal_name",
            table: "sales",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ticket_ruc",
            table: "sales",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ticket_legal_entity_id",
            table: "sales");

        migrationBuilder.DropColumn(
            name: "ticket_legal_name",
            table: "sales");

        migrationBuilder.DropColumn(
            name: "ticket_ruc",
            table: "sales");
    }
}
