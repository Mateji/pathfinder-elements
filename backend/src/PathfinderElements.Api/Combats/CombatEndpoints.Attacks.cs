using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static partial class CombatEndpoints
{
    private const string NpcAttackPurpose = "PathfinderElements.NpcAttack.v1";
    private const int MaximumNpcAttackTokenLength = 8192;

    private static async Task<IResult> PreviewNpcAttackAsync(Guid id, NpcAttackPreviewRequest request, HttpContext context,
        PathfinderDbContext database, IDataProtectionProvider protection)
    {
        var combat = await OwnedCombat(id, context, database).AsNoTracking().SingleOrDefaultAsync(context.RequestAborted);
        if (combat is null)
        {
            return Results.NotFound();
        }
        if (CheckVersion(context, combat) is { } error)
        {
            return error;
        }
        if (combat.Status != CombatStatus.Active || combat.TurnState is null)
        {
            return Results.Conflict(new { code = "turnNotAvailable" });
        }

        var proof = new NpcAttackProof(combat.Id, combat.Version, request.SequenceIndex, request.TargetCombatantId, null,
            TargetCombatantIds: request.TargetCombatantIds);
        if (request.PreviewToken is { } previewToken)
        {
            var existing = ReadNpcAttackProof(protection, previewToken, combat);
            if (existing is not { IsPreview: true } || existing.SequenceIndex != request.SequenceIndex ||
                existing.TargetCombatantId != request.TargetCombatantId ||
                !(existing.TargetCombatantIds ?? []).SequenceEqual(request.TargetCombatantIds ?? []))
            {
                return InvalidNpcAttackPreview();
            }
            proof = existing;
        }
        else if (request.Adjustments is { Length: > 0 })
        {
            return InvalidNpcAttackPreview();
        }

        var seed = proof.RollSeed ?? RandomNumberGenerator.GetInt32(int.MaxValue);
        var preview = combat.PreviewNpcAttack(request.SequenceIndex, proof.Targeting, seed, request.Adjustments ?? []);
        if (preview is null)
        {
            return InvalidNpcAttackPreview();
        }
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { preview.AttackerId, preview.TargetId, preview.SequenceName, preview.Attacks,
            preview.ConditionAttackPenalty, preview.ManualWeaponDamagePenalty,
            PreviewToken = ProtectNpcAttack(protection, proof with { RollSeed = seed }) });
    }

    private static async Task<IResult> ReviewNpcAttackAsync(Guid id, NpcAttackReviewRequest request, HttpContext context,
        PathfinderDbContext database, IDataProtectionProvider protection)
    {
        var combat = await OwnedCombat(id, context, database).AsNoTracking().SingleOrDefaultAsync(context.RequestAborted);
        if (combat is null)
        {
            return Results.NotFound();
        }
        if (CheckVersion(context, combat) is { } error)
        {
            return error;
        }
        if (combat.Status != CombatStatus.Active || combat.TurnState is null)
        {
            return Results.Conflict(new { code = "turnNotAvailable" });
        }

        var proof = ReadNpcAttackProof(protection, request.PreviewToken, combat);
        if (proof is not { IsPreview: true } || combat.ReviewNpcAttack(proof.SequenceIndex, proof.Targeting,
            request.Amount, request.DamageByTarget) is not { } targets)
        {
            return InvalidNpcAttackReview();
        }

        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            HitPoints = targets.Length == 1 ? targets[0].HitPoints : null,
            Targets = targets,
            ConfirmationToken = ProtectNpcAttack(protection, proof with { Amount = request.Amount, DamageByTarget = request.DamageByTarget })
        });
    }

    private static IResult InvalidNpcAttackReview()
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["attack"] = ["invalidNpcAttackReview"] });
    }

    private static IResult InvalidNpcAttackPreview()
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["attack"] = ["invalidNpcAttackPreview"] });
    }

    private static string ProtectNpcAttack(IDataProtectionProvider protection, NpcAttackProof proof)
    {
        return protection.CreateProtector(NpcAttackPurpose).Protect(JsonSerializer.Serialize(proof));
    }

    private static NpcAttackProof? ReadNpcAttackProof(IDataProtectionProvider protection, string? token, Combat combat)
    {
        if (token is not { Length: > 0 and <= MaximumNpcAttackTokenLength })
        {
            return null;
        }

        try
        {
            var proof = JsonSerializer.Deserialize<NpcAttackProof>(protection.CreateProtector(NpcAttackPurpose).Unprotect(token));
            return proof is not null && proof.CombatId == combat.Id && proof.Version == combat.Version ? proof : null;
        }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    internal sealed record NpcAttackPreviewRequest([property: JsonRequired] int SequenceIndex, Guid? TargetCombatantId,
        string? PreviewToken, NpcAttackAdjustment?[]? Adjustments, Guid[]? TargetCombatantIds);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    internal sealed record NpcAttackReviewRequest(string? PreviewToken, int? Amount, NpcAttackTargetDamage?[]? DamageByTarget);

    private sealed record NpcAttackProof(Guid CombatId, Guid Version, int SequenceIndex, Guid? TargetCombatantId, int? Amount,
        int? RollSeed = null, Guid[]? TargetCombatantIds = null, NpcAttackTargetDamage?[]? DamageByTarget = null)
    {
        [JsonIgnore]
        internal bool IsPreview => RollSeed is not null && Amount is null && DamageByTarget is null;

        [JsonIgnore]
        internal NpcAttackTargeting Targeting => new(TargetCombatantId, TargetCombatantIds);
    }
}
