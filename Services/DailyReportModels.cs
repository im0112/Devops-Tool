namespace WorkReportTool.Services;

// Scriban's default renamer maps these PascalCase properties to the
// snake_case names the templates reference (TodayItems -> today_items, etc).

public sealed record DailyReportModel(
    string Today,
    IReadOnlyList<TodayItemModel> TodayItems,
    IReadOnlyList<AssignedItemModel> AssignedItems);

public sealed record TodayItemModel(
    int Index,
    int Id,
    string Title,
    string ExportTitle,
    int Percent,
    string Status,
    double Hours,
    double HoursToday,
    int? ParentId,
    string? ParentTitle);

public sealed record AssignedItemModel(
    int Index,
    int LocalId,
    int? Id,
    string? TicketRef,
    string Site,
    string Title,
    string? CheckinDate,
    string? CreatedDate,
    string Status);
