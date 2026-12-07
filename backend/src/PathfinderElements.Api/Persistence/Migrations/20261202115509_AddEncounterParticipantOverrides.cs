using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PathfinderElements.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEncounterParticipantOverrides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "max_hit_points_baseline",
                table: "encounter_participants",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "max_hit_points_override",
                table: "encounter_participants",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_baseline",
                table: "encounter_participants",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_override",
                table: "encounter_participants",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_encounter_participants_hp_override",
                table: "encounter_participants",
                sql: "(max_hit_points_override IS NULL) = (max_hit_points_baseline IS NULL) AND max_hit_points_override > 0 AND max_hit_points_baseline > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_encounter_participants_name_override",
                table: "encounter_participants",
                sql: "(name_override IS NULL) = (name_baseline IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_encounter_participants_hp_override",
                table: "encounter_participants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_encounter_participants_name_override",
                table: "encounter_participants");

            migrationBuilder.DropColumn(
                name: "max_hit_points_baseline",
                table: "encounter_participants");

            migrationBuilder.DropColumn(
                name: "max_hit_points_override",
                table: "encounter_participants");

            migrationBuilder.DropColumn(
                name: "name_baseline",
                table: "encounter_participants");

            migrationBuilder.DropColumn(
                name: "name_override",
                table: "encounter_participants");
        }
    }
}
