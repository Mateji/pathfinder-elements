using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using PathfinderElements.Api.Combats;

namespace PathfinderElements.Api.Persistence;

internal static class CombatMapping
{
    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web);

    internal static void Configure(ModelBuilder modelBuilder)
    {
        var combats = modelBuilder.Entity<Combat>();
        combats.ToTable("combats", table => table.HasCheckConstraint("ck_combats_status",
            "(status IN ('Active', 'Paused') AND closed_at IS NULL) OR (status IN ('Completed', 'Aborted') AND closed_at IS NOT NULL)"));
        combats.HasKey(combat => combat.Id);
        combats.Property(combat => combat.Id).HasColumnName("id").ValueGeneratedNever();
        combats.Property(combat => combat.OwnerUserId).HasColumnName("owner_user_id").IsConcurrencyToken();
        combats.Property(combat => combat.SourceEncounterId).HasColumnName("source_encounter_id");
        combats.Property(combat => combat.StartRequestId).HasColumnName("start_request_id");
        combats.Property(combat => combat.Name).HasColumnName("name").HasMaxLength(256);
        combats.Property(combat => combat.StartedAt).HasColumnName("started_at");
        combats.Property(combat => combat.ClosedAt).HasColumnName("closed_at");
        combats.Property(combat => combat.Status).HasColumnName("status").HasConversion<string>();
        combats.Property(combat => combat.Version).HasColumnName("version").IsConcurrencyToken();
        combats.Property(combat => combat.Initiative).HasColumnName("initiative").HasColumnType("jsonb")
            .HasConversion(
                initiative => JsonSerializer.Serialize(initiative, SnapshotJson),
                json => JsonSerializer.Deserialize<CombatInitiative>(json, SnapshotJson));
        combats.Property(combat => combat.TurnState).HasColumnName("turn_state").HasColumnType("jsonb")
            .HasConversion(state => JsonSerializer.Serialize(state, SnapshotJson),
                json => JsonSerializer.Deserialize<CombatTurnState>(json, SnapshotJson));
        combats.HasOne<IdentityUser>().WithMany().HasForeignKey(combat => combat.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        combats.HasIndex(combat => new { combat.SourceEncounterId, combat.StartRequestId }).IsUnique();
        combats.HasIndex(combat => combat.SourceEncounterId).IsUnique().HasFilter("closed_at IS NULL");

        var participants = combats.Property(combat => combat.Participants).HasColumnName("participants").HasColumnType("jsonb")
            .HasConversion(participants => JsonSerializer.Serialize(participants, SnapshotJson),
                json => JsonSerializer.Deserialize<ImmutableArray<CombatantSnapshot>>(json, SnapshotJson));
        participants.Metadata.SetValueComparer(new ValueComparer<ImmutableArray<CombatantSnapshot>>(
            (left, right) => left.Equals(right), value => value.GetHashCode(), value => value));

        var commands = modelBuilder.Entity<CombatTurnCommand>();
        commands.ToTable("combat_turn_commands");
        commands.HasKey(command => new { command.CombatId, command.RequestId });
        commands.HasOne<Combat>().WithMany().HasForeignKey(command => command.CombatId).OnDelete(DeleteBehavior.Cascade);
        commands.HasIndex(command => new { command.CombatId, command.Sequence });
        commands.Property(command => command.CombatId).HasColumnName("combat_id");
        commands.Property(command => command.RequestId).HasColumnName("request_id");
        commands.Property(command => command.Sequence).HasColumnName("sequence").UseIdentityAlwaysColumn();
        commands.Property(command => command.Action).HasColumnName("action").HasConversion<string>();
        commands.Property(command => command.ExecutedAt).HasColumnName("executed_at");
        commands.Property(command => command.Change).HasColumnName("change").HasColumnType("jsonb")
            .HasConversion(change => JsonSerializer.Serialize(change, SnapshotJson),
                json => JsonSerializer.Deserialize<CombatTurnChange>(json, SnapshotJson)!);
    }
}
