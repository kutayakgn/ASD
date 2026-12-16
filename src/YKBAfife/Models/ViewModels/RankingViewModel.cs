using YKBAfife.Models.Components;

namespace YKBAfife.Models.ViewModels;

public sealed class RankingTableQuery
{
    public const int AllCategories = 0;
    public const int DefaultCategory = 1001;

    public string Tab { get; set; } = RankingTabs.CategoryTrim;
    public string RankingType { get; set; } = RankingTypes.Trimmed;
    public int CategoryCode { get; set; } = DefaultCategory;
    public int PageSize { get; set; } = 10;
    public int Page { get; set; } = 1;
}

public sealed class RankingTableViewModel
{
    public string Tab { get; init; } = RankingTabs.CategoryTrim;
    public string RankingType { get; init; } = RankingTypes.Trimmed;
    public const string AllCategoriesLabel = "Tüm Kategoriler";
    public int CategoryCode { get; init; } = RankingTableQuery.DefaultCategory;
    public bool IncludesAllCategories => CategoryCode == RankingTableQuery.AllCategories;
    private RankingCategoryOptionViewModel? SelectedCategory =>
        Categories.FirstOrDefault(category => category.CategoryCode == CategoryCode);
    public string CategoryLabel => SelectedCategory?.CategoryName ?? AllCategoriesLabel;
    public string DisplayNameHeader => IncludesAllCategories
        ? "Adı Soyadı / Tiyatro Adı"
        : SelectedCategory?.HasRoleAndPhoto == true ? "Adı Soyadı" : "Tiyatro Adı";
    public int PageSize { get; init; } = 10;
    public int CurrentPage { get; init; } = 1;
    public int TotalCount { get; init; }
    public IReadOnlyList<RankingCategoryOptionViewModel> Categories { get; init; } = [];
    public IReadOnlyList<RankingRowViewModel> Rows { get; init; } = [];
}

public sealed class RankingRowViewModel
{
    public int? Position { get; init; }
    public Guid PlayAwardCategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string PlayName { get; init; } = string.Empty;
    public int TotalScore { get; init; }
    public int ViewCount { get; init; }
    public double? Variance { get; init; }
    public int? ConfidenceValue { get; init; }
    public double? MetricValue { get; init; }
}

public sealed class RankingCategoryOptionViewModel
{
    public int CategoryCode { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public bool HasRoleAndPhoto { get; init; }
}

public sealed class RankingsDashboardViewModel
{
    public ComplexTableViewModel Table { get; init; } = new();
}

public static class RankingTabs
{
    public const string CategoryTrim = "category-trim";
    public const string CategoryArithmetic = "category-arithmetic";
    public const string Confidence = "confidence";
    public const string AllGames = "all-games";

    public static readonly IReadOnlyList<string> All =
        [CategoryTrim, CategoryArithmetic, Confidence, AllGames];
}

public static class RankingTypes
{
    public const string Trimmed = "trimmed";
    public const string Arithmetic = "arithmetic";
    public const string Confidence = "confidence";

    public static readonly IReadOnlyList<string> All = [Trimmed, Arithmetic, Confidence];
}
public sealed class RankingVoteTableQuery
{
    public Guid PlayAwardCategoryId { get; set; }
    public string SortBy { get; set; } = RankingVoteSortColumns.JuryName;
    public string SortDirection { get; set; } = "asc";
    public int Page { get; set; } = 1;
}

public sealed class RankingVoteTableViewModel
{
    public const int PageSize = 10;
    public Guid PlayAwardCategoryId { get; init; }
    public string PlayName { get; init; } = string.Empty;
    public string SortBy { get; init; } = RankingVoteSortColumns.JuryName;
    public string SortDirection { get; init; } = "asc";
    public int CurrentPage { get; init; } = 1;
    public int TotalCount { get; init; }
    public IReadOnlyList<RankingVoteRowViewModel> Rows { get; init; } = [];
}

public sealed class RankingVoteRowViewModel
{
    public Guid VoteId { get; init; }
    public string JuryFullName { get; init; } = string.Empty;
    public int Score { get; init; }
}

public sealed class RankingVoteModalViewModel
{
    public string PlayName { get; init; } = string.Empty;
    public ComplexTableViewModel Table { get; init; } = new();
}

public static class RankingVoteSortColumns
{
    public const string JuryName = "juryName";
    public const string Score = "score";
}
