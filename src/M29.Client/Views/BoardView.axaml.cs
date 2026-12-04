using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using M29.Client.ViewModels;

namespace M29.Client.Views;

public partial class BoardView : UserControl
{
    private const double DragThreshold = 4;
    private static readonly Cursor DragCursor = new(StandardCursorType.DragMove);
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private TopLevel? _topLevel;
    private BoardViewModel? _liveBoard;
    private Border? _pressedCard;
    private Point _pressPoint;
    private Point _grabOffset;
    private bool _dragging;

    public BoardView()
    {
        InitializeComponent();
    }

    private BoardViewModel? Board => DataContext as BoardViewModel;

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is Window window) window.Activated += OnWindowActivated;
        if (Board is { } board)
        {
            _liveBoard = board;
            await board.AttachLiveAsync();
            await board.LoadAsync();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is Window window) window.Activated -= OnWindowActivated;
        base.OnDetachedFromVisualTree(e);
        _liveBoard?.DetachLive();
        _liveBoard = null;
    }

    private async void OnWindowActivated(object? sender, EventArgs e)
    {
        if (Board is { } board)
        {
            await board.LoadAsync();
            await board.AttachLiveAsync();
        }
    }

    private async void OnReloadClick(object? sender, RoutedEventArgs e)
    {
        if (Board is { } board) await board.LoadAsync();
    }

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: JobCardViewModel } card || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;

        _pressedCard = card;
        _pressPoint = e.GetPosition(this);
        _grabOffset = e.GetPosition(card);
        e.Pointer.Capture(card);
    }

    private void OnCardPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressedCard is not { } card || sender != card) return;

        var point = e.GetPosition(this);
        if (!_dragging)
        {
            var moved = point - _pressPoint;
            if (Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold) return;
            StartDrag(card);
        }

        if (Board is { } board && TaggedAncestor<BoardColumnViewModel>(this.InputHitTest(point) as Visual) is { } over)
        {
            _ = board.DragOverAsync((JobCardViewModel)card.Tag!, over.Id);
        }

        Canvas.SetLeft(DragGhost, point.X - _grabOffset.X);
        Canvas.SetTop(DragGhost, point.Y - _grabOffset.Y);
    }

    private async void OnCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressedCard is not { Tag: JobCardViewModel card } || sender != _pressedCard) return;

        var wasDragging = _dragging;
        if (wasDragging && Board is { } dragBoard) _ = dragBoard.EndDragAsync();
        var target = this.InputHitTest(e.GetPosition(this)) as Visual;
        e.Pointer.Capture(null);
        EndDrag();
        if (wasDragging && Board is { } board && TaggedAncestor<BoardColumnViewModel>(target) is { } column)
        {
            var targetCard = TaggedAncestor<JobCardViewModel>(target);
            var position = targetCard is null ? column.Cards.Count(c => c.Id != card.Id) : targetCard.Job.Position;
            await board.MoveAsync(card, column.Id, position);
        }
    }

    private void OnCardPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_dragging && Board is { } board) _ = board.EndDragAsync();
        EndDrag();
    }

    private void StartDrag(Border card)
    {
        _dragging = true;
        card.Classes.Add("dragged");
        card.Cursor = DragCursor;
        DragGhost.Content = card.Tag;
        DragGhost.Width = card.Bounds.Width;
        DragGhost.IsVisible = true;
    }

    private void EndDrag()
    {
        if (_pressedCard is { } card)
        {
            card.Classes.Remove("dragged");
            card.Cursor = HandCursor;
        }

        DragGhost.IsVisible = false;
        DragGhost.Content = null;
        _pressedCard = null;
        _dragging = false;
    }

    private static T? TaggedAncestor<T>(Visual? visual) where T : class
    {
        for (; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Control { Tag: T tagged }) return tagged;
        }

        return null;
    }
}
