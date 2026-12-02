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
            "(status = 'Active' AND closed_at IS NULL) OR (status IN ('Completed', 'Aborted') AND closed_at IS NOT NULL)"));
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
        combats.HasOne<IdentityUser>().WithMany().HasForeignKey(combat => combat.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        combats.HasIndex(combat => new { combat.SourceEncounterId, combat.StartRequestId }).IsUnique();
        combats.HasIndex(combat => combat.SourceEncounterId).IsUnique().HasFilter("closed_at IS NULL");

        var participants = combats.Property(combat => combat.Participants).HasColumnName("participants").HasColumnType("jsonb")
            .HasConversion(participants => JsonSerializer.Serialize(participants, SnapshotJson),
                json => JsonSerializer.Deserialize<ImmutableArray<CombatantSnapshot>>(json, SnapshotJson));
        participants.Metadata.SetValueComparer(new ValueComparer<ImmutableArray<CombatantSnapshot>>(
            (left, right) => left.Equals(right), value => value.GetHashCode(), value => value));
    }
}
