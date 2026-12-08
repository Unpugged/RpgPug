using System.Collections.Specialized;
using System.Windows;
using System.Windows.Threading;
using RpgCiaBuilder.App.ViewModels;

namespace RpgCiaBuilder.App;

/// <summary>
/// View-only code: drag-and-drop forwarding and log auto-scroll. All behaviour lives in <see cref="MainViewModel"/>.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.LogEntries.CollectionChanged -= ScrollLogToEnd;
            if (e.NewValue is MainViewModel vm) vm.LogEntries.CollectionChanged += ScrollLogToEnd;
        };
    }

    private bool _scrollPending;

    // Runs inside CollectionChanged, before the ListBox has seen the new item. Scrolling (a layout pass) here makes
    // the item generator throw, so defer it, and coalesce bursts of log lines into one scroll.
    private void ScrollLogToEnd(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _scrollPending) return;
        _scrollPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _scrollPending = false;
            if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[^1]);
        });
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths &&
            DataContext is MainViewModel vm &&
            vm.LoadGameCommand.CanExecute(paths[0]))
        {
            vm.LoadGameCommand.Execute(paths[0]);
        }
    }
}
