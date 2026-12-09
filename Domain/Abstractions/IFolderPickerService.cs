namespace WorkReportTool.Domain.Abstractions;

public interface IFolderPickerService
{
    /// <summary>Shows the native folder picker. Returns null if the user cancels.</summary>
    string? PickFolder(string? initialDirectory);
}
