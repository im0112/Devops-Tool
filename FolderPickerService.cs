using Microsoft.Win32;
using WorkReportTool.Domain.Abstractions;

namespace WorkReportTool;

public sealed class FolderPickerService : IFolderPickerService
{
    public string? PickFolder(string? initialDirectory)
    {
        var dialog = new OpenFolderDialog
        {
            InitialDirectory = string.IsNullOrWhiteSpace(initialDirectory) ? null : initialDirectory,
        };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
