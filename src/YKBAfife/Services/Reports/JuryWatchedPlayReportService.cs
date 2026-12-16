using Microsoft.EntityFrameworkCore;
using YKBAfife.Data;
using YKBAfife.Models.ViewModels;

namespace YKBAfife.Services.Reports;

public sealed class JuryWatchedPlayReportService(AfifeContext context) : IJuryWatchedPlayReportService
{
    public async Task<JuryWatchedPlayTableViewModel> GetPageAsync(
        JuryWatchedPlayTableQuery query,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(query);
        var allWatchedPlays = BuildWatchedPlays(normalized.JuryId);
        var watchedIds = allWatchedPlays.Select(row => row.PlayId);
        var assignments =
            from assignment in context.JuryAssignedPlays
            join play in context.Plays on assignment.PlayId equals play.Id
            where assignment.IsPublished && play.IsPublished
            select assignment;

        var jury = await JuryQuery(normalized.JuryId)
            .Select(user => new
            {
                Name = (user.FirstName + " " + user.LastName).Trim(),
                AssignedCount = assignments.Count(a => a.JuryId == user.Id),
                WatchedAssignedCount = assignments.Count(a => a.JuryId == user.Id && watchedIds.Contains(a.PlayId))
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (jury is null)
        {
            return new JuryWatchedPlayTableViewModel { JuryId = normalized.JuryId };
        }

        var watchedPlays = ApplySearch(allWatchedPlays, normalized.Search);
        var totalCount = await watchedPlays.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)JuryWatchedPlayTableViewModel.PageSize));
        var currentPage = Math.Min(normalized.Page, totalPages);
        var rows = await ApplySorting(watchedPlays, normalized.SortDirection)
            .Skip((currentPage - 1) * JuryWatchedPlayTableViewModel.PageSize)
            .Take(JuryWatchedPlayTableViewModel.PageSize)
            .ToListAsync(cancellationToken);

        return new JuryWatchedPlayTableViewModel
        {
            JuryId = normalized.JuryId,
            JuryName = jury.Name,
            AssignedCount = jury.AssignedCount,
            WatchedAssignedCount = jury.WatchedAssignedCount,
            Search = normalized.Search,
            SortDirection = normalized.SortDirection,
            CurrentPage = currentPage,
            TotalCount = totalCount,
            Rows = rows
        };
    }

    public async Task<JuryWatchedPlayExportViewModel> GetExportAsync(
        JuryWatchedPlayTableQuery query,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(query);
        var juryName = await JuryQuery(normalized.JuryId)
            .Select(user => (user.FirstName + " " + user.LastName).Trim())
            .SingleOrDefaultAsync(cancellationToken);
        if (juryName is null)
        {
            return new JuryWatchedPlayExportViewModel { JuryId = normalized.JuryId };
        }

        var watchedPlays = ApplySearch(BuildWatchedPlays(normalized.JuryId), normalized.Search);
        var rows = await ApplySorting(watchedPlays, normalized.SortDirection)
            .ToListAsync(cancellationToken);

        return new JuryWatchedPlayExportViewModel
        {
            JuryId = normalized.JuryId,
            JuryName = juryName,
            Rows = rows
        };
    }

    private IQueryable<Models.Entities.User> JuryQuery(Guid juryId) =>
        context.Users
            .AsNoTracking()
            .Where(user => user.Id == juryId && user.IsPublished && user.RoleCode == 2);

    private IQueryable<JuryWatchedPlayRowViewModel> BuildWatchedPlays(Guid juryId)
    {
        var votedPlays =
            from vote in context.JuryVotes.AsNoTracking()
            join category in context.PlayAwardCategories.AsNoTracking()
                on vote.PlayAwardCategoryId equals category.Id
            join play in context.Plays.AsNoTracking()
                on category.PlayId equals play.Id
            where vote.JuryId == juryId
               && vote.IsPublished
               && vote.IsActive
               && category.IsPublished
               && category.IsActive
               && play.IsPublished
            select new WatchedPlayEvent
            {
                PlayId = play.Id,
                PlayName = play.PlayName,
                Slug = play.Slug,
                WatchedAt = vote.UpdatedAt ?? vote.CreatedAt
            };

        var ticketedPlays =
            from ticket in context.JuryGameTicketFees.AsNoTracking()
            join play in context.Plays.AsNoTracking()
                on ticket.PlayId equals play.Id
            where ticket.UserId == juryId
               && ticket.IsPublished
               && play.IsPublished
            select new WatchedPlayEvent
            {
                PlayId = play.Id,
                PlayName = play.PlayName,
                Slug = play.Slug,
                WatchedAt = ticket.UpdatedAt ?? ticket.CreatedAt
            };

        return votedPlays
            .Concat(ticketedPlays)
            .GroupBy(item => new { item.PlayId, item.PlayName, item.Slug })
            .Select(group => new JuryWatchedPlayRowViewModel
            {
                PlayId = group.Key.PlayId,
                PlayName = group.Key.PlayName,
                Slug = group.Key.Slug,
                IsGroupPlay = context.JuryAssignedPlays.Any(assignment =>
                    assignment.IsPublished && assignment.JuryId == juryId && assignment.PlayId == group.Key.PlayId),
                WatchedAt = group.Max(item => item.WatchedAt)
            });
    }

    private static IQueryable<JuryWatchedPlayRowViewModel> ApplySearch(
        IQueryable<JuryWatchedPlayRowViewModel> query, string search) =>
        string.IsNullOrWhiteSpace(search)
            ? query
            : query.Where(row => EF.Functions.Like(row.PlayName, $"%{search}%"));

    private static IOrderedQueryable<JuryWatchedPlayRowViewModel> ApplySorting(
        IQueryable<JuryWatchedPlayRowViewModel> query,
        string sortDirection) =>
        sortDirection == "desc"
            ? query.OrderByDescending(row => row.PlayName).ThenBy(row => row.PlayId)
            : query.OrderBy(row => row.PlayName).ThenBy(row => row.PlayId);

    private static JuryWatchedPlayTableQuery Normalize(JuryWatchedPlayTableQuery query) => new()
    {
        JuryId = query.JuryId,
        Search = query.Search?.Trim() ?? string.Empty,
        SortBy = JuryWatchedPlaySortColumns.PlayName,
        SortDirection = string.Equals(query.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "desc"
            : "asc",
        Page = Math.Max(1, query.Page)
    };

    private sealed class WatchedPlayEvent
    {
        public Guid PlayId { get; init; }
        public string PlayName { get; init; } = string.Empty;
        public string Slug { get; init; } = string.Empty;
        public DateTime? WatchedAt { get; init; }
    }
}
