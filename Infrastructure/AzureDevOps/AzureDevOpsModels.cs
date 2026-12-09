using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkReportTool.Infrastructure.AzureDevOps;

// Shapes of the Azure DevOps REST API responses this client consumes.
// "Fields" stays a raw JsonElement dictionary because ADO field reference
// names ("System.Title", "Custom.<guid>") aren't valid C# identifiers.

internal sealed record WiqlResult(
    [property: JsonPropertyName("workItems")] List<WorkItemRef> WorkItems);

internal sealed record WorkItemRef(
    [property: JsonPropertyName("id")] int Id);

internal sealed record WorkItemBatchResult(
    [property: JsonPropertyName("value")] List<WorkItemRecord> Value);

internal sealed record WorkItemRecord(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("fields")] Dictionary<string, JsonElement> Fields);

internal sealed record WorkItemUpdatesResult(
    [property: JsonPropertyName("value")] List<WorkItemUpdateRecord> Value);

/// <summary>
/// One revision transition from the workitems/{id}/updates endpoint. Fields
/// here map to {oldValue, newValue} pairs, unlike the flat field dictionary
/// used elsewhere, so it's kept as its own raw JsonElement shape.
/// </summary>
internal sealed record WorkItemUpdateRecord(
    [property: JsonPropertyName("fields")] Dictionary<string, JsonElement>? Fields,
    [property: JsonPropertyName("relations")] WorkItemUpdateRelations? Relations);

internal sealed record WorkItemUpdateRelations(
    [property: JsonPropertyName("added")] List<JsonElement>? Added,
    [property: JsonPropertyName("removed")] List<JsonElement>? Removed);
