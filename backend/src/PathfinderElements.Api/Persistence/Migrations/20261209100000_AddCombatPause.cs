using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PathfinderElements.Api.Persistence.Migrations
{
    public partial class AddCombatPause : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_combats_status", table: "combats");
            migrationBuilder.AddCheckConstraint(
                name: "ck_combats_status",
                table: "combats",
                sql: "(status IN ('Active', 'Paused') AND closed_at IS NULL) OR (status IN ('Completed', 'Aborted') AND closed_at IS NOT NULL)");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM combat_turn_commands WHERE action IN ('Pause', 'Resume')) THEN
                        RAISE EXCEPTION 'Cannot downgrade while combat pause or resume entries exist.';
                    END IF;
                END;
                $$;
                """);
            migrationBuilder.DropCheckConstraint(name: "ck_combats_status", table: "combats");
            migrationBuilder.AddCheckConstraint(
                name: "ck_combats_status",
                table: "combats",
                sql: "(status = 'Active' AND closed_at IS NULL) OR (status IN ('Completed', 'Aborted') AND closed_at IS NOT NULL)");
        }
    }
}
