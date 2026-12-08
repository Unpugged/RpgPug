namespace RpgCiaBuilder.App.Services;

/// <summary>Everything the view model needs from the windowing layer, so it stays testable and UI-free.</summary>
public interface IDialogService
{
    string? PickFolder(string title, string? initialFolder);
    string? OpenFile(string title, string filter, string? initialFolder);
    string? SaveFile(string title, string filter, string defaultFileName, string? initialFolder);
    void ShowError(string title, string message);
    void RevealInExplorer(string path);
}
