using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Services;

/// <summary>
/// Shared by <see cref="DailyReportService"/> (applies the configured
/// default automatically when an item has no manual title override yet)
/// and the Daily Report page's per-item suggestion buttons (let the user
/// pick a different composition for one item, same logic either way).
/// </summary>
public static class ParentTitleComposer
{
    /// <summary>Returns null when there's no parent title to compose from, or the strategy is RawTitle.</summary>
    public static string? Compose(ParentTitleStrategy strategy, string? parentTitle, string childTitle)
    {
        if (string.IsNullOrWhiteSpace(parentTitle))
        {
            return null;
        }

        return strategy switch
        {
            ParentTitleStrategy.ParentTitle => parentTitle,
            ParentTitleStrategy.ParentTitlePlusChildTitle => $"{parentTitle} - {childTitle}",
            ParentTitleStrategy.ParentPrefixPlusChildTitle => BuildPrefixed(parentTitle, childTitle) ?? parentTitle,
            _ => null,
        };
    }

    /// <summary>
    /// Takes everything except the parent title's last " - "-delimited
    /// segment (the ticket/site prefix, whatever shape it is — 1 segment,
    /// 2, or more) and appends the child's own title instead of the
    /// parent's trailing description. Deliberately structural (just "drop
    /// the last segment"), not pattern-matching specific ticket/site text
    /// shapes — a regex-based attempt at that was tried before and removed
    /// for missing real-world title shapes. Returns null when there's no
    /// discernible prefix to extract (fewer than 2 segments).
    /// </summary>
    public static string? BuildPrefixed(string parentTitle, string childTitle)
    {
        var segments = parentTitle.Split(" - ", StringSplitOptions.None);
        if (segments.Length < 2)
        {
            return null;
        }

        var prefix = string.Join(" - ", segments[..^1]);
        return $"{prefix} - {childTitle}";
    }
}
