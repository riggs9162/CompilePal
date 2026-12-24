using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace CompilePalX.Compiling
{
    internal delegate void CompileErrorFound(Error e);

    /// <summary>
    /// One piece of compile output that is waiting to be shown, or is already shown, in the output panel.
    /// </summary>
    internal sealed class LogEntry
    {
        private volatile string text;

        public LogEntry(string text)
        {
            this.text = text;
        }

        /// <summary>The text to show. Empty once the entry has been withdrawn.</summary>
        public string Text
        {
            get => text;
            internal set => text = value;
        }

        public Brush? Foreground { get; init; }

        public int? FontWeight { get; init; }

        /// <summary>The file this entry links to, or null for ordinary output.</summary>
        public string? Url { get; init; }

        /// <summary>The compile error this entry links to, or null for ordinary output.</summary>
        public Error? Error { get; init; }

        /// <summary>
        /// True for the unfinished last line of tool output, which is rewritten as more of the line arrives
        /// and withdrawn once the line is complete.
        /// </summary>
        public bool IsPartial { get; init; }

        /// <summary>The element that renders a partial entry, owned by whoever drains the log.</summary>
        public object? View { get; set; }

        internal bool ChangeQueued;
    }

    /// <summary>The compile output collected since the log was last drained.</summary>
    internal readonly record struct LogBatch(IReadOnlyList<LogEntry> Added, IReadOnlyList<LogEntry> Changed)
    {
        public bool IsEmpty => Added.Count == 0 && Changed.Count == 0;
    }

    /// <summary>
    /// Collects compile output from any thread. Output is queued instead of being pushed to the window one
    /// write at a time, so a chatty compiler can never make the window wait: whoever shows the log listens
    /// to <see cref="Pending"/> and takes everything queued so far with <see cref="Drain"/>.
    /// </summary>
    static class CompilePalLogger
    {
        /// <summary>How often one error is shown as a link before further repeats are shown as plain text.</summary>
        private const int MaxLinkedErrors = 128;
        private const string VariablePrefix = "COMPILE_PAL_SET";
        private static readonly TimeSpan debugFlushDelay = TimeSpan.FromMilliseconds(250);
        private static readonly string logFile = "./debug.log";

        private static readonly object gate = new();
        private static List<LogEntry> added = [];
        private static List<LogEntry> changed = [];
        private static readonly Dictionary<Error, int> errorsFound = [];
        private static readonly StringBuilder lineBuffer = new();
        private static LogEntry? partial;

        private static readonly object debugGate = new();
        private static readonly StringBuilder debugText = new();
        private static bool debugFlushQueued;

        static CompilePalLogger()
        {
            File.Delete(logFile);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => FlushDebugLog();

            WriteDebug($"--- CompilePal++ {UpdateManager.CurrentVersion} ---{Environment.NewLine}");
            WriteDebug($"Runtime: {RuntimeInformation.RuntimeIdentifier}{Environment.NewLine}");
            WriteDebug($"Locale: {CultureInfo.CurrentCulture.Name}{Environment.NewLine}");
        }

        /// <summary>
        /// Raised on the logging thread every time output is queued. Output logged while nothing listens is
        /// only written to the debug log.
        /// </summary>
        public static event Action? Pending;

        public static event CompileErrorFound? OnErrorFound;

        /// <summary>True when output is queued that has not been drained yet.</summary>
        public static bool HasPending
        {
            get
            {
                lock (gate)
                    return added.Count > 0 || changed.Count > 0;
            }
        }

        /// <summary>
        /// Takes everything queued since the last call: new entries in the order they were logged, and
        /// entries shown earlier whose text has since been rewritten or withdrawn.
        /// </summary>
        public static LogBatch Drain()
        {
            lock (gate)
            {
                if (added.Count == 0 && changed.Count == 0)
                    return new LogBatch([], []);

                var batch = new LogBatch(added, changed);
                foreach (LogEntry entry in changed)
                    entry.ChangeQueued = false;
                added = [];
                changed = [];
                return batch;
            }
        }

        /// <summary>Drops queued output and the unfinished tool output line, for when the output panel is cleared.</summary>
        public static void Discard()
        {
            lock (gate)
            {
                added = [];
                foreach (LogEntry entry in changed)
                    entry.ChangeQueued = false;
                changed = [];
                partial = null;
                lineBuffer.Clear();
            }
        }

        public static void LogColor(string s, Brush? b, int? fontWeight, params object[] formatStrings)
        {
            string text = formatStrings.Length != 0 ? string.Format(s, formatStrings) : s;

            WriteDebug(text);
            Enqueue(new LogEntry(text) { Foreground = b, FontWeight = fontWeight });
        }

        public static void LogLineColor(string s, Brush b, params object[] formatStrings)
        {
            LogColor(s + Environment.NewLine, b, null, formatStrings);
        }

        public static void Log(string s = "", params object[] formatStrings)
        {
            Log(s, null, formatStrings);
        }

        /// <summary>
        /// Logs text, unless it is a plugin variable update, which is applied to the current compile instead
        /// of being shown.
        /// </summary>
        public static void Log(string s = "", int? fontWeight = null, params object[] formatStrings)
        {
            if (s.StartsWith(VariablePrefix))
            {
                GameConfigurationManager.ModifyCurrentContext(s);
                return;
            }

            LogColor(s, null, fontWeight, formatStrings);
        }

        public static void LogLine(string s, int fontWeight, params object[] formatStrings)
        {
            Log(s + Environment.NewLine, fontWeight, formatStrings);
        }

        public static void LogLine(string s = "", params object[] formatStrings)
        {
            Log(s + Environment.NewLine, formatStrings);
        }

        public static void LogLineFileLocation(string s, string url)
        {
            Enqueue(new LogEntry(s + Environment.NewLine) { Url = url, FontWeight = 600 });
        }

        /// <summary>Writes to the debug log in debug builds only.</summary>
        public static void LogDebug(string s)
        {
#if DEBUG
            WriteDebug(s);
#endif
        }

        public static void LogLineDebug(string s)
        {
            Trace.WriteLine(s);
            LogDebug(s + Environment.NewLine);
        }

        public static void LogCompileError(string errorText, Error e)
        {
            WriteDebug(errorText);
            ReportCompileError(errorText, e);
        }

        public static void LogLineCompileError(string errorText, Error e)
        {
            LogCompileError(errorText + Environment.NewLine, e);
        }

        /// <summary>
        /// Logs raw tool output that arrives in arbitrary chunks. Finished lines are checked against the known
        /// compile errors; the unfinished remainder is shown as a single entry that is rewritten in place
        /// until its line completes.
        /// </summary>
        public static void LogProgressive(string s)
        {
            WriteDebug(s);

            string[] lines;
            lock (gate)
            {
                lineBuffer.Append(s);
                lines = lineBuffer.ToString().Split("\r\n");
                lineBuffer.Clear().Append(lines[^1]);
                if (lines.Length > 1)
                    WithdrawPartial();
            }

            for (int i = 0; i < lines.Length - 1; i++)
            {
                string line = lines[i] + Environment.NewLine;
                Error? error = ErrorFinder.GetError(lines[i]);

                if (error != null)
                    ReportCompileError(line, error);
                else if (line.StartsWith(VariablePrefix))
                    GameConfigurationManager.ModifyCurrentContext(line);
                else
                    Enqueue(new LogEntry(line));
            }

            ShowPartial(lines[^1]);
        }

        /// <summary>Writes buffered debug log text to disk now. Called before the process ends or reports a crash.</summary>
        public static void FlushDebugLog()
        {
            lock (debugGate)
            {
                debugFlushQueued = false;
                if (debugText.Length == 0)
                    return;

                string text = debugText.ToString();
                debugText.Clear();
                try
                {
                    File.AppendAllText(logFile, text);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        private static void ReportCompileError(string errorText, Error e)
        {
            bool linked;
            lock (gate)
            {
                errorsFound.TryGetValue(e, out int count);
                errorsFound[e] = ++count;
                linked = count < MaxLinkedErrors;
            }

            Enqueue(new LogEntry(errorText) { Error = linked ? e : null });
            FlushDebugLog();
            OnErrorFound?.Invoke(e);
        }

        /// <summary>
        /// Queues an entry. An unfinished line of tool output always stays the last thing shown, so when
        /// something else is logged while a line is unfinished, the unfinished line moves below it.
        /// </summary>
        private static void Enqueue(LogEntry entry)
        {
            Action? pending = Pending;
            if (pending == null || string.IsNullOrEmpty(entry.Text))
                return;

            lock (gate)
            {
                string? unfinished = partial?.Text;
                WithdrawPartial();
                added.Add(entry);
                if (!string.IsNullOrEmpty(unfinished))
                {
                    partial = new LogEntry(unfinished) { IsPartial = true };
                    added.Add(partial);
                }
            }
            pending();
        }

        private static void ShowPartial(string text)
        {
            Action? pending = Pending;
            lock (gate)
            {
                if (pending == null || text.Length == 0 || text.StartsWith(VariablePrefix))
                {
                    WithdrawPartial();
                }
                else if (partial != null)
                {
                    if (partial.Text == text)
                        return;
                    partial.Text = text;
                    QueueChange(partial);
                }
                else
                {
                    partial = new LogEntry(text) { IsPartial = true };
                    added.Add(partial);
                }
            }
            pending?.Invoke();
        }

        private static void WithdrawPartial()
        {
            if (partial == null)
                return;

            partial.Text = "";
            QueueChange(partial);
            partial = null;
        }

        private static void QueueChange(LogEntry entry)
        {
            if (entry.ChangeQueued)
                return;

            entry.ChangeQueued = true;
            changed.Add(entry);
        }

        private static void WriteDebug(string text)
        {
            if (string.IsNullOrEmpty(text))
                return;

            lock (debugGate)
            {
                debugText.Append(text);
                if (debugFlushQueued)
                    return;
                debugFlushQueued = true;
            }
            Task.Delay(debugFlushDelay).ContinueWith(_ => FlushDebugLog(), TaskScheduler.Default);
        }
    }
}
