using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PathfinderElements.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPreparedMaxHitPointsOverrides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "max_hit_points_revision",
                table: "monster_templates",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.AddColumn<int>(
                name: "local_max_hit_points",
                table: "encounter_participants",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "local_max_hit_points_revision",
                table: "encounter_participants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "max_hit_points_revision",
                table: "character_templates",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "max_hit_points_revision",
                table: "monster_templates");

            migrationBuilder.DropColumn(
                name: "local_max_hit_points",
                table: "encounter_participants");

            migrationBuilder.DropColumn(
                name: "local_max_hit_points_revision",
                table: "encounter_participants");

            migrationBuilder.DropColumn(
                name: "max_hit_points_revision",
                table: "character_templates");
        }
    }
}
