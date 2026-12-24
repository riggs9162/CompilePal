using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace CompilePalX;

/// <summary>What a drop target takes from the files and folders dragged onto it.</summary>
public enum FileDropKind
{
    None,
    Files,
    Folders,
    Any,
}

public delegate void FileDropEventHandler(object sender, FileDropEventArgs e);

/// <summary>The files and folders being dragged over, or dropped on, a drop target.</summary>
public sealed class FileDropEventArgs : RoutedEventArgs
{
    public FileDropEventArgs(RoutedEvent routedEvent, object source, IReadOnlyList<string> paths, bool accepted)
        : base(routedEvent, source)
    {
        Paths = paths;
        Accepted = accepted;
    }

    public IReadOnlyList<string> Paths { get; }

    /// <summary>Whether the target takes the drop. A <see cref="FileDrop.QueryEvent"/> handler may change it.</summary>
    public bool Accepted { get; set; }

    /// <summary>A short line shown on the target while the drag hovers over it.</summary>
    public string? Message { get; set; }
}

/// <summary>
/// Lets an element take files and folders dragged in from Explorer.
/// <para>
/// Set <c>FileDrop.Accept</c> on the element. While a drag hovers over it the element is outlined, and the
/// drop is reported through <c>FileDrop.Dropped</c>. A text box needs no handler: it takes the first
/// dropped path as its text. Handle <c>FileDrop.Query</c> to decide for yourself whether a drag is welcome
/// and what the hover text says.
/// </para>
/// <para>
/// Targets may be nested: the innermost target under the pointer decides, so a path box inside a window
/// that takes map files still receives its own drops.
/// </para>
/// </summary>
public static class FileDrop
{
    public static readonly DependencyProperty AcceptProperty = DependencyProperty.RegisterAttached(
        "Accept", typeof(FileDropKind), typeof(FileDrop), new PropertyMetadata(FileDropKind.None, OnAcceptChanged));

    /// <summary>File extensions a <see cref="FileDropKind.Files"/> target takes, such as ".exe;.bat". Empty takes any file.</summary>
    public static readonly DependencyProperty ExtensionsProperty = DependencyProperty.RegisterAttached(
        "Extensions", typeof(string), typeof(FileDrop), new PropertyMetadata(""));

    /// <summary>The line shown on the target while a welcome drag hovers over it.</summary>
    public static readonly DependencyProperty CaptionProperty = DependencyProperty.RegisterAttached(
        "Caption", typeof(string), typeof(FileDrop), new PropertyMetadata(""));

    /// <summary>The element to outline during a drag, when that should not be the target itself.</summary>
    public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached(
        "Highlight", typeof(UIElement), typeof(FileDrop), new PropertyMetadata(null));

    /// <summary>Raised on the target while files hover over it, to let it accept or refuse them.</summary>
    public static readonly RoutedEvent QueryEvent = EventManager.RegisterRoutedEvent(
        "Query", RoutingStrategy.Direct, typeof(FileDropEventHandler), typeof(FileDrop));

    /// <summary>Raised on the target shortly after accepted files were dropped on it.</summary>
    public static readonly RoutedEvent DroppedEvent = EventManager.RegisterRoutedEvent(
        "Dropped", RoutingStrategy.Direct, typeof(FileDropEventHandler), typeof(FileDrop));

    private static UIElement? activeTarget;
    private static DropHighlightAdorner? activeAdorner;
    private const long VerdictLifetime = 250;
    private static string? verdictKey;
    private static FileDropEventArgs? verdict;
    private static long verdictTime;
    private static int hoverCount;

    public static FileDropKind GetAccept(DependencyObject element) => (FileDropKind)element.GetValue(AcceptProperty);

    public static void SetAccept(DependencyObject element, FileDropKind value) => element.SetValue(AcceptProperty, value);

    public static string GetExtensions(DependencyObject element) => (string)element.GetValue(ExtensionsProperty);

    public static void SetExtensions(DependencyObject element, string value) => element.SetValue(ExtensionsProperty, value);

    public static string GetCaption(DependencyObject element) => (string)element.GetValue(CaptionProperty);

    public static void SetCaption(DependencyObject element, string value) => element.SetValue(CaptionProperty, value);

    public static UIElement? GetHighlight(DependencyObject element) => (UIElement?)element.GetValue(HighlightProperty);

    public static void SetHighlight(DependencyObject element, UIElement? value) => element.SetValue(HighlightProperty, value);

    public static void AddQueryHandler(DependencyObject element, FileDropEventHandler handler) =>
        (element as UIElement)?.AddHandler(QueryEvent, handler);

    public static void RemoveQueryHandler(DependencyObject element, FileDropEventHandler handler) =>
        (element as UIElement)?.RemoveHandler(QueryEvent, handler);

    public static void AddDroppedHandler(DependencyObject element, FileDropEventHandler handler) =>
        (element as UIElement)?.AddHandler(DroppedEvent, handler);

    public static void RemoveDroppedHandler(DependencyObject element, FileDropEventHandler handler) =>
        (element as UIElement)?.RemoveHandler(DroppedEvent, handler);

    /// <summary>The paths carried by a drag, or an empty list when it carries no files.</summary>
    public static IReadOnlyList<string> GetPaths(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
            return [];
        return data.GetData(DataFormats.FileDrop) as string[] ?? [];
    }

    /// <summary>
    /// Works out whether <paramref name="target"/> takes <paramref name="paths"/>, exactly as a drag hovering
    /// over it would: the target's kind and extensions decide first, then its Query handlers.
    /// </summary>
    public static FileDropEventArgs Query(UIElement target, IReadOnlyList<string> paths)
    {
        bool accepted = paths.Count > 0 && Matches(target, paths[0]);
        var args = new FileDropEventArgs(QueryEvent, target, paths, accepted);
        if (accepted)
            args.Message = GetCaption(target);
        target.RaiseEvent(args);
        return args;
    }

    /// <summary>
    /// Delivers <paramref name="paths"/> to <paramref name="target"/> as if they had been dropped on it.
    /// Returns false when the target refuses them.
    /// </summary>
    public static bool Deliver(UIElement target, IReadOnlyList<string> paths)
    {
        if (!Query(target, paths).Accepted)
            return false;

        var args = new FileDropEventArgs(DroppedEvent, target, paths, true);
        target.RaiseEvent(args);
        if (!args.Handled && target is TextBox box)
            SetPath(box, paths[0]);
        return true;
    }

    /// <summary>Puts a dropped path into a text box and pushes it to whatever the box is bound to.</summary>
    public static void SetPath(TextBox box, string path)
    {
        box.Text = path;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        box.CaretIndex = path.Length;
    }

    private static void OnAcceptChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
            return;

        bool was = (FileDropKind)e.OldValue != FileDropKind.None;
        bool now = (FileDropKind)e.NewValue != FileDropKind.None;
        if (was == now)
            return;

        if (now)
        {
            element.AllowDrop = true;
            element.PreviewDragEnter += OnPreviewDragOver;
            element.PreviewDragOver += OnPreviewDragOver;
            element.PreviewDragLeave += OnPreviewDragLeave;
            element.PreviewDrop += OnPreviewDrop;
            element.DragEnter += OnUnclaimedDrag;
            element.DragOver += OnUnclaimedDrag;
        }
        else
        {
            element.PreviewDragEnter -= OnPreviewDragOver;
            element.PreviewDragOver -= OnPreviewDragOver;
            element.PreviewDragLeave -= OnPreviewDragLeave;
            element.PreviewDrop -= OnPreviewDrop;
            element.DragEnter -= OnUnclaimedDrag;
            element.DragOver -= OnUnclaimedDrag;
        }
    }

    private static void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        var target = (UIElement)sender;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || !ReferenceEquals(NearestTarget(e.OriginalSource), target))
            return;

        hoverCount++;
        FileDropEventArgs result = Judge(target, GetPaths(e.Data));
        e.Effects = result.Accepted ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        ShowHighlight(target, result);
    }

    /// <summary>
    /// A drag leaves an element every time the pointer crosses into another one, so the outline is only
    /// removed if no target has claimed the drag again by the time this callback returns to the dispatcher.
    /// That is the case when the pointer left the window or the drag was cancelled.
    /// </summary>
    private static void OnPreviewDragLeave(object sender, DragEventArgs e)
    {
        if (!ReferenceEquals(activeTarget, sender))
            return;

        int seen = hoverCount;
        ((UIElement)sender).Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (hoverCount == seen)
                ClearHighlight();
        }));
    }

    /// <summary>
    /// The drop is reported after this callback returns, because Explorer stays frozen until it does and
    /// a handler may well open a dialog.
    /// </summary>
    private static void OnPreviewDrop(object sender, DragEventArgs e)
    {
        var target = (UIElement)sender;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || !ReferenceEquals(NearestTarget(e.OriginalSource), target))
            return;

        IReadOnlyList<string> paths = GetPaths(e.Data);
        bool accepted = Judge(target, paths).Accepted;
        ClearHighlight();
        e.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (!accepted)
            return;

        target.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            Window.GetWindow(target)?.Activate();
            Deliver(target, paths);
        }));
    }

    /// <summary>Shows the "not allowed" cursor for drags that nothing inside a drop target wants.</summary>
    private static void OnUnclaimedDrag(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Asks the target, at most a few times a second for the same files. A drag reports its position far
    /// more often than that, and a target may read the disk to decide. The answer is not kept for long
    /// because what a target takes can change while the files hover, for example when a compile finishes.
    /// </summary>
    private static FileDropEventArgs Judge(UIElement target, IReadOnlyList<string> paths)
    {
        string key = string.Join("|", paths);
        long now = Environment.TickCount64;
        if (verdict != null && ReferenceEquals(verdict.Source, target) && verdictKey == key && now - verdictTime < VerdictLifetime)
            return verdict;

        verdict = Query(target, paths);
        verdictKey = key;
        verdictTime = now;
        return verdict;
    }

    private static bool Matches(UIElement target, string path)
    {
        FileDropKind kind = GetAccept(target);
        if (kind is FileDropKind.Folders or FileDropKind.Any && Directory.Exists(path))
            return true;
        if (kind is not (FileDropKind.Files or FileDropKind.Any) || !File.Exists(path))
            return false;

        string[] extensions = GetExtensions(target).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return extensions.Length == 0 || extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    private static UIElement? NearestTarget(object source)
    {
        var node = source as DependencyObject;
        while (node != null)
        {
            if (node is UIElement element && GetAccept(element) != FileDropKind.None)
                return element;
            node = node is Visual ? VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    private static void ShowHighlight(UIElement target, FileDropEventArgs result)
    {
        if (ReferenceEquals(activeTarget, target) && activeAdorner != null &&
            activeAdorner.Accepted == result.Accepted && activeAdorner.Message == result.Message)
            return;

        RemoveAdorner();
        activeTarget = target;
        UIElement outlined = GetHighlight(target) ?? target;
        AdornerLayer? layer = AdornerLayer.GetAdornerLayer(outlined);
        if (layer == null)
            return;

        activeAdorner = new DropHighlightAdorner(outlined, result.Accepted, result.Message);
        layer.Add(activeAdorner);
    }

    private static void ClearHighlight()
    {
        RemoveAdorner();
        activeTarget = null;
        verdict = null;
        verdictKey = null;
    }

    private static void RemoveAdorner()
    {
        if (activeAdorner == null)
            return;

        AdornerLayer.GetAdornerLayer(activeAdorner.AdornedElement)?.Remove(activeAdorner);
        activeAdorner = null;
    }
}

/// <summary>The outline and hover text drawn over a drop target while files are dragged across it.</summary>
internal sealed class DropHighlightAdorner : Adorner
{
    private const double MessageMinWidth = 140;
    private const double MessageMinHeight = 48;

    public DropHighlightAdorner(UIElement adornedElement, bool accepted, string? message) : base(adornedElement)
    {
        Accepted = accepted;
        Message = message;
        IsHitTestVisible = false;
    }

    public bool Accepted { get; }

    public string? Message { get; }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var bounds = new Rect(AdornedElement.RenderSize);
        if (bounds.Width < 4 || bounds.Height < 4)
            return;

        bounds.Inflate(-1, -1);
        Brush accent = FindBrush(Accepted ? "MahApps.Brushes.Accent" : "CompilePal.Brushes.Severity4") ?? Brushes.DeepPink;
        var outline = new Pen(accent, 2);
        if (!Accepted)
            outline.DashStyle = DashStyles.Dash;

        drawingContext.PushOpacity(0.14);
        drawingContext.DrawRoundedRectangle(accent, null, bounds, 3, 3);
        drawingContext.Pop();
        drawingContext.DrawRoundedRectangle(null, outline, bounds, 3, 3);

        if (string.IsNullOrEmpty(Message) || bounds.Width < MessageMinWidth || bounds.Height < MessageMinHeight)
            return;

        var text = new FormattedText(Message, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            13, Accepted ? FindBrush("MahApps.Brushes.IdealForeground") ?? Brushes.Black : Brushes.White,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(1, bounds.Width - 44),
            MaxLineCount = 3,
            TextAlignment = TextAlignment.Center,
            Trimming = TextTrimming.CharacterEllipsis,
        };

        var plate = new Rect(
            bounds.Left + (bounds.Width - text.Width) / 2 - 12,
            bounds.Top + (bounds.Height - text.Height) / 2 - 7,
            text.Width + 24,
            text.Height + 14);
        drawingContext.DrawRoundedRectangle(accent, null, plate, 4, 4);
        drawingContext.DrawText(text, new Point(bounds.Left + (bounds.Width - text.MaxTextWidth) / 2, plate.Top + 7));
    }

    private static Brush? FindBrush(string key) => Application.Current?.TryFindResource(key) as Brush;
}
