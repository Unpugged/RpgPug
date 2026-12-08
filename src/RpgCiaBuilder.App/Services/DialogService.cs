using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace RpgCiaBuilder.App.Services;

public sealed class DialogService : IDialogService
{
    public string? PickFolder(string title, string? initialFolder)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (ExistingFolder(initialFolder) is { } folder) dialog.InitialDirectory = folder;
        return dialog.ShowDialog(Owner) == true ? dialog.FolderName : null;
    }

    public string? OpenFile(string title, string filter, string? initialFolder)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        if (ExistingFolder(initialFolder) is { } folder) dialog.InitialDirectory = folder;
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialFolder)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = defaultFileName, OverwritePrompt = true };
        if (ExistingFolder(initialFolder) is { } folder) dialog.InitialDirectory = folder;
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public void ShowError(string title, string message) =>
        MessageBox.Show(Owner!, message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public void RevealInExplorer(string path)
    {
        var psi = File.Exists(path)
            ? new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", path } }
            : new ProcessStartInfo("explorer.exe") { ArgumentList = { path } };
        Process.Start(psi);
    }

    private static Window? Owner => Application.Current?.MainWindow;

    private static string? ExistingFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Directory.Exists(path)) return path;
        var parent = Path.GetDirectoryName(path);
        return parent is not null && Directory.Exists(parent) ? parent : null;
    }
}
