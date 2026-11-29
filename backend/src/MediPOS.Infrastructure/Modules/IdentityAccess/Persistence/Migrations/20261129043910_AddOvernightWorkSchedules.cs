using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence.Migrations;

/// <inheritdoc />
public partial class AddOvernightWorkSchedules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_work_schedules_window",
            table: "work_schedules");

        migrationBuilder.AddCheckConstraint(
            name: "ck_work_schedules_window",
            table: "work_schedules",
            sql: "start_time < TIME '24:00:00' AND end_time < TIME '24:00:00' AND start_time <> end_time");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_work_schedules_window",
            table: "work_schedules");

        migrationBuilder.AddCheckConstraint(
            name: "ck_work_schedules_window",
            table: "work_schedules",
            sql: "start_time < end_time AND end_time < TIME '24:00:00'");
    }
}
