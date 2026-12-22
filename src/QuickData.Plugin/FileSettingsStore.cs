using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using QuickData.Core;

namespace QuickData.Plugin
{
    /// <summary>
    /// QuickData's own settings file, so the plugin never reads or writes Mission Planner's
    /// settings. Format: one <c>key=value</c> per line; lines starting with # are comments.
    /// Default location: %LOCALAPPDATA%\QuickData\settings.ini.
    /// Loaded once when the window opens; written atomically on a background thread when the
    /// window changes its state, and on this thread only at Mission Planner's shutdown.
    /// Any I/O problem is logged and ignored: defaults are used and nothing is thrown. If the file
    /// exists but cannot be read, it is never written in this session (it would lose the pilot's settings).
    /// </summary>
    internal sealed class FileSettingsStore : ISettingsStore
    {
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<string> _commentsAndUnknown = new List<string>();
        private bool _readFailed; // the file exists but could not be read: keep it as it is
        private volatile bool _saveFailed; // set on the writer thread, read on the UI thread

        public FileSettingsStore(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Load();
        }

        public static string DefaultPath => InFolder(Edition.SettingsFile);

        private static string InFolder(string file) =>
            System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "QuickData",
                file);

        /// <summary>
        /// The settings store of this build. The side-by-side preview starts from a copy of the
        /// normal build's settings (thresholds, pack state) the first time; the normal file is only
        /// read, never changed.
        /// </summary>
        public static FileSettingsStore OpenDefault()
        {
            string path = DefaultPath;
#if QUICKDATA_PREVIEW
            SeedOnce(InFolder(Edition.MainSettingsFile), path);
#endif

            return Open(path);
        }

        /// <summary>Copies <paramref name="source"/> to <paramref name="target"/> when the target does not exist yet. Never throws.</summary>
        internal static bool SeedOnce(string source, string target)
        {
#pragma warning disable CA1031 // a failed copy only means starting with defaults
            try
            {
                if (File.Exists(target) || !File.Exists(source))
                {
                    return false;
                }

                File.Copy(source, target, false);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("could not copy the settings of the normal build", ex);
                return false;
            }
#pragma warning restore CA1031
        }

        /// <summary>How long opening waits for the previous window's save to the same file, milliseconds.</summary>
        internal const int OpenWaitMs = 3000;

        private static readonly object OpenLock = new object();
        private static readonly Dictionary<string, FileSettingsStore> LastOpened = new Dictionary<string, FileSettingsStore>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Opens the store at <paramref name="path"/>. Each window opens its own store, and the
        /// previous window's last save may still be on its way to the disk (closing writes in the
        /// background): wait for it, so the new window never reads an older battery state. If the
        /// disk is stuck longer than <see cref="OpenWaitMs"/>, start from the previous store's
        /// values (the newest) instead of the file.
        /// </summary>
        internal static FileSettingsStore Open(string path)
        {
            string key;
            try
            {
                key = System.IO.Path.GetFullPath(path);
            }
#pragma warning disable CA1031 // an odd path only means no previous store is matched
            catch (Exception)
#pragma warning restore CA1031
            {
                key = path;
            }

            FileSettingsStore? previous;
            lock (OpenLock)
            {
                LastOpened.TryGetValue(key, out previous);
            }

            FileSettingsStore store;
            if (previous is null || previous.WaitForBackgroundWrites(OpenWaitMs))
            {
                store = new FileSettingsStore(path);
            }
            else
            {
                Log.Warn("settings file still being written after " + OpenWaitMs + " ms; starting from the last window's values");
                store = new FileSettingsStore(path, previous);
            }

            lock (OpenLock)
            {
                LastOpened[key] = store;
            }

            return store;
        }

        // A store holding another store's values instead of reading the file (see Open).
        private FileSettingsStore(string path, FileSettingsStore from)
        {
            Path = path;
            foreach (KeyValuePair<string, string> kv in from._values)
            {
                _values[kv.Key] = kv.Value;
            }

            _commentsAndUnknown.AddRange(from._commentsAndUnknown);
        }

        public string Path { get; }

        /// <summary>The newest values are not on the disk: the last write failed, or the file could not be read and is left alone.</summary>
        internal bool SaveFailed => _saveFailed;

        public string? Read(string key) => _values.TryGetValue(key, out string? v) ? v : null;

        public void Write(string key, string value) => _values[key] = value ?? string.Empty;

        // Two locks so the UI thread never waits for the disk: _pendingLock only hands a prepared
        // text to the writer (held for nanoseconds); _fileLock is held during the disk write and is
        // taken on the UI thread only by Flush() at Mission Planner shutdown.
        private readonly object _pendingLock = new object();
        private readonly object _fileLock = new object();
        private long _version;           // text versions, newest wins (UI thread only)
        private long _writtenVersion;    // guarded by _fileLock
        private (long Version, string Text)? _pending;
        private int _writerRunning;

        /// <summary>
        /// Writes the file now, on the calling thread (used when the window closes, possibly at
        /// Mission Planner shutdown, so the last state is not lost).
        /// </summary>
        public void Flush() => WriteText(++_version, BuildText());

        /// <summary>
        /// Writes the file on a background thread so Mission Planner's UI thread never waits for
        /// the disk (antivirus, slow drives). The text is taken now; writes are coalesced and an
        /// older text never overwrites a newer one.
        /// </summary>
        public void FlushInBackground()
        {
            string text;
            try
            {
                text = BuildText();
            }
#pragma warning disable CA1031 // settings must never break the window or Mission Planner
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not prepare " + Path, ex);
                return;
            }

            lock (_pendingLock)
            {
                _pending = (++_version, text);
            }

            if (Interlocked.CompareExchange(ref _writerRunning, 1, 0) != 0)
            {
                return; // the running writer picks the newest text up
            }

            try
            {
                ThreadPool.QueueUserWorkItem(_ => DrainPending());
            }
#pragma warning disable CA1031
            catch (Exception)
#pragma warning restore CA1031
            {
                Volatile.Write(ref _writerRunning, 0);
                DrainPending(); // could not start a thread: write here rather than lose it
            }
        }

        /// <summary>Waits until background writes are done (for tests).</summary>
        internal bool WaitForBackgroundWrites(int timeoutMs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (Volatile.Read(ref _writerRunning) != 0 || HasPending())
            {
                if (sw.ElapsedMilliseconds > timeoutMs)
                {
                    return false;
                }

                Thread.Sleep(5);
            }

            return true;
        }

        private bool HasPending()
        {
            lock (_pendingLock)
            {
                return _pending != null;
            }
        }

        private void DrainPending()
        {
            // Runs on a thread-pool thread: nothing may escape (it would end Mission Planner's process).
            try
            {
                while (true)
                {
                    while (true)
                    {
                        (long Version, string Text)? next;
                        lock (_pendingLock)
                        {
                            next = _pending;
                            _pending = null;
                        }

                        if (next is null)
                        {
                            TestWriterIdle?.Invoke(); // test hook: a save arriving right as the writer stops
                            break;
                        }

                        WriteText(next.Value.Version, next.Value.Text);
                    }

                    // A save queued after the last check saw this writer still running and left the
                    // text for it: look once more after stopping, and carry on if one is waiting.
                    Volatile.Write(ref _writerRunning, 0);
                    if (!HasPending() || Interlocked.CompareExchange(ref _writerRunning, 1, 0) != 0)
                    {
                        return; // nothing waiting, or a new writer took it
                    }
                }
            }
#pragma warning disable CA1031
            catch (Exception)
#pragma warning restore CA1031
            {
                Volatile.Write(ref _writerRunning, 0); // WriteText already logs
            }
        }

        /// <summary>Writes the file atomically (temp file, then replace), unless a newer text is already on disk. Never throws.</summary>
        private void WriteText(long version, string text)
        {
            lock (_fileLock)
            {
                if (version <= _writtenVersion)
                {
                    return; // a newer text is already on disk
                }

                if (_readFailed)
                {
                    return; // logged once when the read failed
                }

                try
                {
                    TestWriteDelay?.Invoke();
                    string? dir = System.IO.Path.GetDirectoryName(Path);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    string tmp = Path + ".tmp";
                    File.WriteAllText(tmp, text, new UTF8Encoding(false));
                    if (File.Exists(Path))
                    {
                        File.Replace(tmp, Path, null);
                    }
                    else
                    {
                        File.Move(tmp, Path);
                    }

                    _writtenVersion = version;
                    _saveFailed = false;
                }
#pragma warning disable CA1031 // settings must never break the window or Mission Planner
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    _saveFailed = true;
                    Log.Warn("could not write " + Path, ex);
                }
            }
        }

        /// <summary>Test hook: runs on the writer thread when it found nothing left to write, just before it stops.</summary>
        internal Action? TestWriterIdle { get; set; }

        /// <summary>Test hook: simulates a slow disk.</summary>
        internal Action? TestWriteDelay { get; set; }

        private string BuildText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# QuickData plugin settings. Edit with the Quick Data window closed.");
            foreach (string line in _commentsAndUnknown.Where(l => !l.StartsWith("# QuickData plugin settings", StringComparison.Ordinal)))
            {
                sb.AppendLine(line);
            }

            foreach (KeyValuePair<string, string> kv in _values.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                sb.Append(kv.Key).Append('=').AppendLine(kv.Value);
            }

            return sb.ToString();
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(Path))
                {
                    return;
                }

                foreach (string raw in File.ReadAllLines(Path))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    if (line.StartsWith("#", StringComparison.Ordinal) || eq <= 0)
                    {
                        _commentsAndUnknown.Add(raw);
                        continue;
                    }

                    _values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
#pragma warning disable CA1031
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not read " + Path + "; using defaults and leaving the file as it is", ex);
                _values.Clear();
                _commentsAndUnknown.Clear();
                _readFailed = true;
                _saveFailed = true;
            }
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} ({1} keys)", Path, _values.Count);
    }
}
