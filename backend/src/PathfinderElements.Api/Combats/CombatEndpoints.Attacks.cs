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
    private const int MaximumNpcAttackTokenLength = 2048;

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

        var preview = combat.PreviewNpcAttack(request.SequenceIndex, request.TargetCombatantId);
        if (preview is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["attack"] = ["invalidNpcAttackPreview"] });
        }
        context.Response.Headers.CacheControl = "no-store";
        var proof = new NpcAttackProof(combat.Id, combat.Version, request.SequenceIndex, request.TargetCombatantId, null);
        return Results.Ok(new { preview.AttackerId, preview.TargetId, preview.SequenceName, preview.Attacks,
            PreviewToken = ProtectNpcAttack(protection, proof) });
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
        if (proof is not { Amount: null } || combat.ReviewNpcAttack(proof.SequenceIndex, proof.TargetCombatantId,
            request.Amount) is not { } hitPoints)
        {
            return InvalidNpcAttackReview();
        }

        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { HitPoints = hitPoints, ConfirmationToken = ProtectNpcAttack(protection, proof with { Amount = request.Amount }) });
    }

    private static IResult InvalidNpcAttackReview()
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["attack"] = ["invalidNpcAttackReview"] });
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
    internal sealed record NpcAttackPreviewRequest([property: JsonRequired] int SequenceIndex, Guid TargetCombatantId);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    internal sealed record NpcAttackReviewRequest(string? PreviewToken, [property: JsonRequired] int Amount);

    private sealed record NpcAttackProof(Guid CombatId, Guid Version, int SequenceIndex, Guid TargetCombatantId, int? Amount);
}
