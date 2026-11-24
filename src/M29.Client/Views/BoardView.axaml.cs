using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class BoardView : UserControl
{
    private const string DragPrefix = "m29-job:";
    private TopLevel? _topLevel;

    public BoardView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private BoardViewModel? Board => DataContext as BoardViewModel;

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is Window window) window.Activated += OnWindowActivated;
        if (Board is { } board) await board.LoadAsync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is Window window) window.Activated -= OnWindowActivated;
        base.OnDetachedFromVisualTree(e);
    }

    private async void OnWindowActivated(object? sender, EventArgs e)
    {
        if (Board is { } board) await board.LoadAsync();
    }

    private async void OnReloadClick(object? sender, RoutedEventArgs e)
    {
        if (Board is { } board) await board.LoadAsync();
    }

    private async void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { Tag: JobCardViewModel card } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(DragPrefix + card.Id));
        await DragDrop.DoDragDropAsync(e, transfer, DragDropEffects.Move);
    }

    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DraggedJobId(e) is not null && ColumnAt(e) is not null ? DragDropEffects.Move : DragDropEffects.None;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Board is not { } board || DraggedJobId(e) is not { } jobId || ColumnAt(e) is not { } column) return;

        var card = board.Columns.SelectMany(c => c.Cards).FirstOrDefault(c => c.Id == jobId);
        if (card is null) return;

        var targetCard = (e.Source as Visual)?.FindAncestorOfType<Border>(includeSelf: true) is { Tag: JobCardViewModel over } ? over : null;
        var position = targetCard is null ? column.Cards.Count(c => c.Id != jobId) : targetCard.Job.Position;
        await board.MoveAsync(card, column.Id, position);
    }

    private static int? DraggedJobId(DragEventArgs e) =>
        e.DataTransfer.TryGetText() is { } text && text.StartsWith(DragPrefix, StringComparison.Ordinal)
        && int.TryParse(text[DragPrefix.Length..], out var id) ? id : null;

    private static BoardColumnViewModel? ColumnAt(DragEventArgs e)
    {
        for (var visual = e.Source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Control { Tag: BoardColumnViewModel column }) return column;
        }

        return null;
    }
}
