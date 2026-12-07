using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PathfinderElements.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCombatTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "turn_state",
                table: "combats",
                type: "jsonb",
                nullable: true);

            migrationBuilder.Sql("""
                WITH existing_orders AS (
                    SELECT combat.id, jsonb_agg(entry.value -> 'combatantId' ORDER BY entry.ordinality) AS turn_order
                    FROM combats AS combat
                    CROSS JOIN LATERAL jsonb_array_elements(
                        CASE WHEN jsonb_typeof(combat.initiative #> '{confirmation,order}') = 'array'
                            THEN combat.initiative #> '{confirmation,order}' ELSE '[]'::jsonb END
                    ) WITH ORDINALITY AS entry(value, ordinality)
                    WHERE combat.status = 'Active'
                    GROUP BY combat.id
                )
                UPDATE combats AS combat
                SET turn_state = jsonb_build_object(
                    'round', 1, 'activeCombatantId', existing_orders.turn_order -> 0,
                    'order', existing_orders.turn_order, 'surpriseCombatantIds', '[]'::jsonb
                ), version = gen_random_uuid()
                FROM existing_orders
                WHERE combat.id = existing_orders.id;
                """);

            migrationBuilder.CreateTable(
                name: "combat_turn_commands",
                columns: table => new
                {
                    combat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    action = table.Column<string>(type: "text", nullable: false),
                    executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    change = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_combat_turn_commands", x => new { x.combat_id, x.request_id });
                    table.ForeignKey(
                        name: "FK_combat_turn_commands_combats_combat_id",
                        column: x => x.combat_id,
                        principalTable: "combats",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_combat_turn_commands_combat_id_sequence",
                table: "combat_turn_commands",
                columns: new[] { "combat_id", "sequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "combat_turn_commands");

            migrationBuilder.DropColumn(
                name: "turn_state",
                table: "combats");
        }
    }
}
