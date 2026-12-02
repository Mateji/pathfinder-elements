using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PathfinderElements.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCombats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "combats",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<string>(type: "text", nullable: false),
                    source_encounter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<Guid>(type: "uuid", nullable: false),
                    participants = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_combats", x => x.id);
                    table.CheckConstraint("ck_combats_status", "(status = 'Active' AND closed_at IS NULL) OR (status IN ('Completed', 'Aborted') AND closed_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_combats_AspNetUsers_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_combats_owner_user_id",
                table: "combats",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_combats_source_encounter_id",
                table: "combats",
                column: "source_encounter_id",
                unique: true,
                filter: "closed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_combats_source_encounter_id_start_request_id",
                table: "combats",
                columns: new[] { "source_encounter_id", "start_request_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "combats");
        }
    }
}
