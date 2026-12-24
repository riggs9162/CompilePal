using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using CompilePalX.Compiling;

namespace CompilePalX;

/// <summary>
/// Shows compile output. Output is taken from <see cref="CompilePalLogger"/> in batches a few times a second
/// instead of once per write, and the document is split into blocks of lines so that adding to a long log
/// costs the same as adding to a short one.
/// </summary>
public partial class MainWindow
{
    private const int LogBlockLines = 100;
    private const string LogLineBreak = "\r\n";
    private static readonly TimeSpan LogFlushInterval = TimeSpan.FromMilliseconds(40);

    private readonly List<LogEntry> shownLog = new();
    private DispatcherTimer? logFlushTimer;
    private int logFlushQueued;
    private Paragraph? logBlock;
    private int logBlockLines;
    private Run? logJoinRun;
    private Brush? logJoinBrush;
    private int? logJoinWeight;

    private void InitializeLog()
    {
        OutputParagraph.Margin = new Thickness(0);
        logBlock = OutputParagraph;
        logFlushTimer = new DispatcherTimer(LogFlushInterval, DispatcherPriority.Background, (_, _) => ContinueLogFlush(), Dispatcher)
        {
            IsEnabled = false
        };
        CompilePalLogger.Pending += Logger_Pending;
    }

    private void ShutdownLog()
    {
        CompilePalLogger.Pending -= Logger_Pending;
        logFlushTimer?.Stop();
    }

    /// <summary>
    /// Runs on whichever thread logged. Output logged from the window's own thread is shown straight away;
    /// output from a compile thread is picked up by the next timed flush so that thread never waits.
    /// </summary>
    private void Logger_Pending()
    {
        if (Dispatcher.CheckAccess())
        {
            FlushLog();
            return;
        }

        if (Interlocked.Exchange(ref logFlushQueued, 1) == 0)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(StartLogFlush));
    }

    private void StartLogFlush()
    {
        try
        {
            FlushLog();
        }
        finally
        {
            logFlushTimer?.Start();
        }
    }

    private void ContinueLogFlush()
    {
        if (FlushLog())
            return;

        logFlushTimer?.Stop();
        Volatile.Write(ref logFlushQueued, 0);
        if (CompilePalLogger.HasPending)
            Logger_Pending();
    }

    /// <summary>Moves all queued compile output into the output panel. Returns false when nothing was waiting.</summary>
    internal bool FlushLog()
    {
        LogBatch batch = CompilePalLogger.Drain();
        if (batch.IsEmpty)
            return false;

        bool follow = AppearanceManager.Preferences.FollowOutput &&
            CompileOutputTextbox.VerticalOffset + CompileOutputTextbox.ViewportHeight >= CompileOutputTextbox.ExtentHeight - 1.0;

        CompileOutputTextbox.BeginChange();
        try
        {
            foreach (LogEntry entry in batch.Changed)
                UpdateLogEntry(entry);
            AppendLogEntries(batch.Added);
        }
        finally
        {
            CompileOutputTextbox.EndChange();
        }

        logDirty = true;
        if (follow)
            CompileOutputTextbox.ScrollToEnd();
        return true;
    }

    /// <summary>The whole log as plain text, exactly as selecting everything in the output panel would copy it.</summary>
    internal string GetLogText()
    {
        FlushLog();
        var text = new StringBuilder();
        foreach (LogEntry entry in shownLog)
            text.Append(entry.Text);
        text.Append(LogLineBreak);
        return text.ToString();
    }

    private void ClearLog()
    {
        CompilePalLogger.Discard();
        var document = CompileOutputTextbox.Document;
        document.Blocks.Clear();
        OutputParagraph.Inlines.Clear();
        document.Blocks.Add(OutputParagraph);
        logBlock = OutputParagraph;
        logBlockLines = 0;
        logJoinRun = null;
        shownLog.Clear();
        issueFragments.Clear();
        logDirty = true;
    }

    /// <summary>
    /// Appends entries, joining neighbouring plain entries that share a style into one run so the document
    /// holds a few runs per block rather than one per write.
    /// </summary>
    private void AppendLogEntries(IReadOnlyList<LogEntry> entries)
    {
        var joined = new StringBuilder();
        int index = 0;
        while (index < entries.Count)
        {
            LogEntry first = entries[index];
            if (first.Text.Length == 0)
            {
                index++;
                continue;
            }

            if (ShouldStartLogBlock())
                StartLogBlock();

            if (!IsPlain(first))
            {
                AppendLogInline(first);
                index++;
                continue;
            }

            joined.Clear();
            int lines = 0;
            while (index < entries.Count && IsPlain(entries[index]) && SameStyle(entries[index], first))
            {
                LogEntry entry = entries[index++];
                string text = entry.Text;
                if (text.Length == 0)
                    continue;

                joined.Append(text);
                lines += CountLines(text);
                shownLog.Add(entry);
                if (logBlockLines + lines >= LogBlockLines && text.EndsWith(LogLineBreak, StringComparison.Ordinal))
                    break;
            }

            AppendLogText(joined.ToString(), first.Foreground, first.FontWeight);
            logBlockLines += lines;
        }
    }

    private static bool IsPlain(LogEntry entry) => !entry.IsPartial && entry.Error == null && entry.Url == null;

    private static bool SameStyle(LogEntry left, LogEntry right) =>
        ReferenceEquals(left.Foreground, right.Foreground) && left.FontWeight == right.FontWeight;

    private static int CountLines(string text)
    {
        int lines = 0;
        foreach (char character in text)
            if (character == '\n')
                lines++;
        return lines;
    }

    private void AppendLogText(string text, Brush? foreground, int? fontWeight)
    {
        if (logJoinRun != null && ReferenceEquals(logJoinBrush, foreground) && logJoinWeight == fontWeight)
        {
            logJoinRun.Text += text;
            return;
        }

        Run run = CreateLogRun(text, foreground, fontWeight);
        logBlock!.Inlines.Add(run);
        logJoinRun = run;
        logJoinBrush = foreground;
        logJoinWeight = fontWeight;
    }

    private static Run CreateLogRun(string text, Brush? foreground, int? fontWeight)
    {
        var run = new Run(text);
        if (foreground != null)
            run.Foreground = foreground;
        if (fontWeight != null)
            run.FontWeight = FontWeight.FromOpenTypeWeight(fontWeight.Value);
        return run;
    }

    private void AppendLogInline(LogEntry entry)
    {
        Inline inline;
        if (entry.Error != null)
            inline = CreateErrorLink(entry.Text, entry.Error);
        else if (entry.Url != null)
            inline = CreateFileLink(entry.Text, entry.Url, entry.FontWeight);
        else
            inline = (Run)(entry.View = CreateLogRun(entry.Text, entry.Foreground, entry.FontWeight));

        logBlock!.Inlines.Add(inline);
        logJoinRun = null;
        logBlockLines += CountLines(entry.Text);
        shownLog.Add(entry);
    }

    private Hyperlink CreateErrorLink(string text, Error error)
    {
        var link = new Hyperlink();
        link.Inlines.Add(new Run(text) { Foreground = error.ErrorColor });
        if (error.ID >= 0)
        {
            link.DataContext = error;
            link.Click += errorLink_Click;
        }

        link.TextDecorations = new TextDecorationCollection([
            new TextDecoration
            {
                Location = TextDecorationLocation.Underline,
                Pen = new Pen(error.ErrorColor, 1),
                PenThicknessUnit = TextDecorationUnit.FontRecommended
            }
        ]);

        foreach (string part in text.Split('\n'))
        {
            string fragment = part.Trim();
            if (fragment.Length > 0)
                issueFragments.Add(fragment);
        }
        return link;
    }

    /// <summary>
    /// A link that shows the file in Explorer. A location that is not a full path, which a plugin or an
    /// empty map folder setting can produce, is shown as ordinary text instead of a link that cannot work.
    /// </summary>
    private Inline CreateFileLink(string text, string url, int? fontWeight)
    {
        Run run = CreateLogRun(text, FindResource("CompilePal.Brushes.Link") as Brush, fontWeight);
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? location))
            return run;

        var link = new Hyperlink { NavigateUri = location };
        link.RequestNavigate += Link_RequestNavigate;
        link.Inlines.Add(run);
        return link;
    }

    /// <summary>Rewrites or removes the run of an unfinished line that changed after it was shown.</summary>
    private void UpdateLogEntry(LogEntry entry)
    {
        if (entry.View is not Run run)
            return;

        if (entry.Text.Length > 0)
        {
            run.Text = entry.Text;
            return;
        }

        (run.Parent as Paragraph)?.Inlines.Remove(run);
        entry.View = null;
        if (shownLog.Count > 0 && ReferenceEquals(shownLog[^1], entry))
            shownLog.RemoveAt(shownLog.Count - 1);
    }

    private bool ShouldStartLogBlock() =>
        logBlock == null || (logBlockLines >= LogBlockLines && LastLogRun()?.Text.EndsWith(LogLineBreak, StringComparison.Ordinal) == true);

    /// <summary>
    /// Starts a new block. The finished block gives up its final line break, because the break between two
    /// blocks already ends that line; this keeps the text and its spacing the same as one long block.
    /// </summary>
    private void StartLogBlock()
    {
        if (LastLogRun() is { } last && last.Text.EndsWith(LogLineBreak, StringComparison.Ordinal))
            last.Text = last.Text[..^LogLineBreak.Length];

        logBlock = new Paragraph { Margin = new Thickness(0) };
        CompileOutputTextbox.Document.Blocks.Add(logBlock);
        logBlockLines = 0;
        logJoinRun = null;
    }

    private Run? LastLogRun()
    {
        Inline? last = logBlock?.Inlines.LastInline;
        if (last is Hyperlink link)
            last = link.Inlines.LastInline;
        return last as Run;
    }
}
