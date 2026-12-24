using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CompilePalX;

public delegate void ListReorderEventHandler(object sender, ListReorderEventArgs e);

/// <summary>Reports that the user dragged a list row from one position to another.</summary>
public sealed class ListReorderEventArgs : RoutedEventArgs
{
    public ListReorderEventArgs(RoutedEvent routedEvent, object source, int oldIndex, int newIndex) : base(routedEvent, source)
    {
        OldIndex = oldIndex;
        NewIndex = newIndex;
    }

    public int OldIndex { get; }

    /// <summary>The position the row should end up at, counted after it has been taken out of its old position.</summary>
    public int NewIndex { get; }
}

/// <summary>
/// Lets the rows of a <see cref="ListBox"/> be dragged into a new order.
/// <para>
/// Set <c>ListReorder.Enabled</c> on the list and handle <c>ListReorder.Moved</c> to move the item in the
/// underlying collection. The list itself is never changed here, so it must show its items in collection
/// order, without sorting, filtering or grouping.
/// </para>
/// <para>
/// A drag only starts once the pointer has travelled the system drag distance, and never from a button,
/// check box, text box or scroll bar inside a row, so those keep working as usual.
/// </para>
/// </summary>
public static class ListReorder
{
    private const string DataFormat = "CompilePalX.ListReorder";
    private const double ScrollEdge = 22;

    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(ListReorder), new PropertyMetadata(false, OnEnabledChanged));

    /// <summary>Raised on the list when a row was dropped at a new position.</summary>
    public static readonly RoutedEvent MovedEvent = EventManager.RegisterRoutedEvent(
        "Moved", RoutingStrategy.Direct, typeof(ListReorderEventHandler), typeof(ListReorder));

    private static ListBox? pressedList;
    private static object? pressedItem;
    private static Point pressedAt;
    private static ListBox? draggingList;
    private static object? draggingItem;
    private static InsertionAdorner? insertion;

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    public static void AddMovedHandler(DependencyObject element, ListReorderEventHandler handler) =>
        (element as UIElement)?.AddHandler(MovedEvent, handler);

    public static void RemoveMovedHandler(DependencyObject element, ListReorderEventHandler handler) =>
        (element as UIElement)?.RemoveHandler(MovedEvent, handler);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListBox list)
            return;

        if ((bool)e.NewValue)
        {
            list.AllowDrop = true;
            list.PreviewMouseLeftButtonDown += OnMouseDown;
            list.PreviewMouseLeftButtonUp += OnMouseUp;
            list.PreviewMouseMove += OnMouseMove;
            list.DragEnter += OnDragOver;
            list.DragOver += OnDragOver;
            list.DragLeave += OnDragLeave;
            list.Drop += OnDrop;
        }
        else
        {
            list.PreviewMouseLeftButtonDown -= OnMouseDown;
            list.PreviewMouseLeftButtonUp -= OnMouseUp;
            list.PreviewMouseMove -= OnMouseMove;
            list.DragEnter -= OnDragOver;
            list.DragOver -= OnDragOver;
            list.DragLeave -= OnDragLeave;
            list.Drop -= OnDrop;
        }
    }

    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var list = (ListBox)sender;
        pressedItem = null;
        ListBoxItem? row = FindRow(list, e.OriginalSource as DependencyObject);
        if (row == null)
            return;

        pressedList = list;
        pressedItem = list.ItemContainerGenerator.ItemFromContainer(row);
        pressedAt = e.GetPosition(list);
    }

    private static void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        pressedItem = null;
    }

    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        var list = (ListBox)sender;
        if (pressedItem == null || !ReferenceEquals(pressedList, list))
            return;

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            pressedItem = null;
            return;
        }

        Vector travelled = e.GetPosition(list) - pressedAt;
        if (Math.Abs(travelled.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(travelled.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        draggingList = list;
        draggingItem = pressedItem;
        pressedItem = null;
        try
        {
            DragDrop.DoDragDrop(list, new DataObject(DataFormat, true), DragDropEffects.Move);
        }
        finally
        {
            draggingList = null;
            draggingItem = null;
            HideInsertion();
        }
    }

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        var list = (ListBox)sender;
        if (!IsOwnDrag(list, e))
            return;

        Point position = e.GetPosition(list);
        ShowInsertion(list, InsertionIndex(list, position));
        ScrollNearEdge(list, position);
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private static void OnDragLeave(object sender, DragEventArgs e)
    {
        if (ReferenceEquals(draggingList, sender))
            HideInsertion();
    }

    private static void OnDrop(object sender, DragEventArgs e)
    {
        var list = (ListBox)sender;
        if (!IsOwnDrag(list, e))
            return;

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        HideInsertion();

        int oldIndex = list.Items.IndexOf(draggingItem);
        int insertAt = InsertionIndex(list, e.GetPosition(list));
        int newIndex = insertAt > oldIndex ? insertAt - 1 : insertAt;
        if (oldIndex >= 0 && newIndex != oldIndex)
            list.RaiseEvent(new ListReorderEventArgs(MovedEvent, list, oldIndex, newIndex));
    }

    private static bool IsOwnDrag(ListBox list, DragEventArgs e) =>
        ReferenceEquals(draggingList, list) && draggingItem != null && e.Data.GetDataPresent(DataFormat);

    /// <summary>The row under <paramref name="source"/>, or null when the press landed on a control inside the row.</summary>
    private static ListBoxItem? FindRow(ListBox list, DependencyObject? source)
    {
        while (source != null && !ReferenceEquals(source, list))
        {
            if (source is ButtonBase or TextBoxBase or ScrollBar or Thumb)
                return null;
            if (source is ListBoxItem row)
                return row;
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }
        return null;
    }

    /// <summary>The index a row dropped at <paramref name="position"/> would be inserted before.</summary>
    private static int InsertionIndex(ListBox list, Point position)
    {
        for (int i = 0; i < list.Items.Count; i++)
        {
            if (list.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement row)
                continue;

            double top = row.TranslatePoint(new Point(0, 0), list).Y;
            if (position.Y < top + row.ActualHeight / 2)
                return i;
        }
        return list.Items.Count;
    }

    private static void ShowInsertion(ListBox list, int index)
    {
        double y;
        if (index < list.Items.Count && list.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement next)
            y = next.TranslatePoint(new Point(0, 0), list).Y;
        else if (list.Items.Count > 0 && list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) is FrameworkElement last)
            y = last.TranslatePoint(new Point(0, last.ActualHeight), list).Y;
        else
            return;

        if (insertion != null && ReferenceEquals(insertion.AdornedElement, list))
        {
            insertion.MoveTo(y);
            return;
        }

        HideInsertion();
        AdornerLayer? layer = AdornerLayer.GetAdornerLayer(list);
        if (layer == null)
            return;

        insertion = new InsertionAdorner(list, y);
        layer.Add(insertion);
    }

    private static void HideInsertion()
    {
        if (insertion == null)
            return;

        AdornerLayer.GetAdornerLayer(insertion.AdornedElement)?.Remove(insertion);
        insertion = null;
    }

    private static void ScrollNearEdge(ListBox list, Point position)
    {
        ScrollViewer? scroller = FindScrollViewer(list);
        if (scroller == null)
            return;

        if (position.Y < ScrollEdge)
            scroller.LineUp();
        else if (position.Y > list.ActualHeight - ScrollEdge)
            scroller.LineDown();
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer scroller)
                return scroller;
            if (FindScrollViewer(child) is { } nested)
                return nested;
        }
        return null;
    }

    /// <summary>The line that shows where a dragged row will land.</summary>
    private sealed class InsertionAdorner : Adorner
    {
        private double y;

        public InsertionAdorner(UIElement adornedElement, double y) : base(adornedElement)
        {
            this.y = y;
            IsHitTestVisible = false;
        }

        public void MoveTo(double value)
        {
            if (Math.Abs(value - y) < 0.5)
                return;

            y = value;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            Brush accent = Application.Current?.TryFindResource("MahApps.Brushes.Accent") as Brush ?? Brushes.DeepPink;
            double width = AdornedElement.RenderSize.Width;
            double line = Math.Clamp(y, 1, Math.Max(1, AdornedElement.RenderSize.Height - 1));
            drawingContext.DrawRoundedRectangle(accent, null, new Rect(4, line - 1.5, Math.Max(0, width - 8), 3), 1.5, 1.5);
        }
    }
}
