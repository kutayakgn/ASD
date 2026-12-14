using YKBAfife.Models.Entities;

namespace YKBAfife.Helpers;

public static class CandidateCategoryPolicy
{
    private static readonly int[] PreviousProductionVersionExcludedCodes = [1002, 1007, 1008, 1009, 1010, 1011];

    public const int BestPlayCategoryCode = 1001;
    public const int BestDirectorCategoryCode = 1002;
    public const int BestActressCategoryCode = 1003;
    public const int BestActorCategoryCode = 1004;
    public const int BestSupportingActressCategoryCode = 1005;
    public const int BestSupportingActorCategoryCode = 1006;

    public static bool IsSystemManaged(int categoryCode) =>
        categoryCode is BestPlayCategoryCode or BestDirectorCategoryCode;

    public static bool IsExcludedForPreviousProductionVersion(int categoryCode) =>
        PreviousProductionVersionExcludedCodes.Contains(categoryCode);

    public static bool IsAllowedForProductionVersion(int categoryCode, bool previousProductionVersion) =>
        !previousProductionVersion || !IsExcludedForPreviousProductionVersion(categoryCode);

    public static IQueryable<PlayAwardCategory> WhereAllowedForProductionVersion(
        this IQueryable<PlayAwardCategory> candidates) =>
        candidates.Where(candidate => candidate.Play.SourceForm == null ||
            !candidate.Play.SourceForm.PreviousProductionVersion ||
            !PreviousProductionVersionExcludedCodes.Contains(candidate.AwardCategoryCode));

    // Count current slots even when temporarily inactive, so reactivation cannot create a third player.
    public static bool CanAddCast(int categoryCode, int roleCode, string? role, bool isActive, int currentCount) =>
        SupportsRoleAndPhoto(categoryCode) && roleCode > 0 && !string.IsNullOrWhiteSpace(role) &&
        isActive && currentCount == 1;

    // The additional player gets a later Form slot. Replacing either player keeps that slot.
    public static IQueryable<CastMember> CastMembers(this IQueryable<PlayAwardCategory> candidates) =>
        from candidate in candidates
        where candidate.IsPublished && candidate.IsCurrent && candidate.RoleCode > 0 &&
              candidate.AwardCategoryCode >= BestActressCategoryCode &&
              candidate.AwardCategoryCode <= BestSupportingActorCategoryCode
        join partner in candidates
            on new { candidate.PlayId, candidate.AwardCategoryCode, candidate.RoleCode }
            equals new { partner.PlayId, partner.AwardCategoryCode, partner.RoleCode }
        where partner.Id != candidate.Id && partner.IsPublished && partner.IsCurrent
        select new CastMember
        {
            CandidateId = candidate.Id,
            State = candidate.SourceFormCandidateOrder < partner.SourceFormCandidateOrder ? "Castlı Oyuncu" :
                candidate.SourceFormCandidateOrder > partner.SourceFormCandidateOrder ? "Cast Aday (Yedek)" : "Cast Aday"
        };

    public sealed class CastMember
    {
        public Guid CandidateId { get; init; }
        public required string State { get; init; }
    }

    public static bool SupportsRoleAndPhoto(int categoryCode) =>
        categoryCode is BestActressCategoryCode or
            BestActorCategoryCode or
            BestSupportingActressCategoryCode or
            BestSupportingActorCategoryCode;
}
