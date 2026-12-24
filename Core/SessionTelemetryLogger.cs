using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MiniFanControl
{
    public enum SessionLogFormat
    {
        Csv = 0,
        Jsonl = 1
    }

    /// <summary>
    /// Captures a completed or active gaming / 3D workload run inside the current session
    /// (inspired by CapFrameX Run History) for Gaming &amp; Thermal Session Summary exports.
    /// </summary>
    public sealed class SessionRunEntry
    {
        public string ProcessName;
        public DateTime StartedUtc;
        public DateTime EndedUtc;
        public int SampleCount;
        public double AvgFps;
        public int P1LowFps;
        public int P01LowFps;
        public double AvgFrametimeMs;
        public double AvgDisplayLatencyMs;
        public int MaxCpuTemp;
        public int MaxGpuTemp;
        public int MaxNvmeTemp;
        public int MaxDdrTemp;
        public int MaxPowerWatts;
        public int MaxFan1Rpm;
        public int MaxFan2Rpm;
        public string ActiveFeatures;

        public TimeSpan Duration
        {
            get
            {
                DateTime end = (EndedUtc >= StartedUtc) ? EndedUtc : DateTime.UtcNow;
                return end - StartedUtc;
            }
        }
    }

    /// <summary>
    /// Lightweight, opt-in continuous disk logger writing live FanStatus telemetry rows
    /// to CSV or JSONL with periodic flushing, automatic size/daily rotation, retention pruning,
    /// and fail-safe I/O handling.
    /// </summary>
    public sealed class SessionTelemetryLogger : IDisposable
    {
        public const long DefaultMaxFileBytes = 10L * 1024L * 1024L; // 10 MB per segment (~14h at 1 Hz)
        public const int DefaultMaxRetainedFiles = 10;               // ~100 MB rolling cap across segments

        private readonly object _lock = new object();
        private StreamWriter _writer;
        private SessionLogFormat _format;
        private string _baseFilePath;
        private string _activeFilePath;
        private int _segmentIndex;
        private DateTime _activeSegmentDateUtc;
        private long _activeSegmentBytes;
        private int _writtenCount;
        private int _rotationCount;
        private int _unflushedCount;
        private DateTime _lastFlushUtc;
        private bool _isLogging;

        public long MaxFileBytes = DefaultMaxFileBytes;
        public int MaxRetainedFiles = DefaultMaxRetainedFiles;

        public bool IsLogging { get { lock (_lock) { return _isLogging; } } }
        public string ActiveFilePath { get { lock (_lock) { return _activeFilePath; } } }
        public SessionLogFormat ActiveFormat { get { lock (_lock) { return _format; } } }
        public int WrittenSampleCount { get { lock (_lock) { return _writtenCount; } } }
        public int RotationCount { get { lock (_lock) { return _rotationCount; } } }

        public static string GetDefaultLogDirectory()
        {
            return Path.Combine(AppPaths.GetAppDataDir(true), "logs");
        }

        public static string GetDefaultLogPath(SessionLogFormat format)
        {
            string baseDir = GetDefaultLogDirectory();
            string ext = (format == SessionLogFormat.Jsonl) ? ".jsonl" : ".csv";
            return Path.Combine(baseDir, string.Format(CultureInfo.InvariantCulture, "session-{0:yyyyMMdd-HHmmss}{1}", DateTime.Now, ext));
        }

        public static int ClearLogDirectory(string directory = null, string excludeActivePath = null)
        {
            string dir = string.IsNullOrWhiteSpace(directory) ? GetDefaultLogDirectory() : directory;
            if (!Directory.Exists(dir)) return 0;
            string excludeFull = null;
            if (!string.IsNullOrWhiteSpace(excludeActivePath))
            {
                try { excludeFull = Path.GetFullPath(excludeActivePath); } catch { excludeFull = excludeActivePath; }
            }
            int removed = 0;
            try
            {
                string[] files = Directory.GetFiles(dir, "session-*.*");
                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    if (!f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (excludeFull != null)
                    {
                        try
                        {
                            if (Path.GetFullPath(f).Equals(excludeFull, StringComparison.OrdinalIgnoreCase))
                                continue;
                        }
                        catch { }
                    }
                    try
                    {
                        File.Delete(f);
                        removed++;
                    }
                    catch { }
                }
            }
            catch { }
            return removed;
        }

        public bool Start(string filePath, SessionLogFormat format, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                error = "Log file path is empty.";
                return false;
            }

            lock (_lock)
            {
                StopInternal();
                try
                {
                    _format = format;
                    _baseFilePath = filePath;
                    _segmentIndex = 0;
                    _writtenCount = 0;
                    _rotationCount = 0;
                    _unflushedCount = 0;
                    _lastFlushUtc = DateTime.UtcNow;
                    OpenSegmentInternal(filePath, DateTime.UtcNow.Date);
                    _isLogging = true;
                    PruneOldSegmentsInternal();
                    return true;
                }
                catch (Exception ex)
                {
                    StopInternal();
                    error = ex.Message;
                    return false;
                }
            }
        }

        private void OpenSegmentInternal(string targetPath, DateTime segmentDateUtc)
        {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            long existingLen = File.Exists(targetPath) ? new FileInfo(targetPath).Length : 0;
            FileStream fs = new FileStream(targetPath, FileMode.Append, FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(fs, new UTF8Encoding(false));
            _activeFilePath = targetPath;
            _activeSegmentDateUtc = segmentDateUtc;
            _activeSegmentBytes = existingLen;

            if (_format == SessionLogFormat.Csv && existingLen == 0)
            {
                _writer.WriteLine(CsvHeader);
                _writer.Flush();
                _activeSegmentBytes += Encoding.UTF8.GetByteCount(CsvHeader) + Environment.NewLine.Length;
            }
        }

        private string BuildRotatedSegmentPath(int nextIndex, DateTime tsUtc)
        {
            string dir = Path.GetDirectoryName(_baseFilePath) ?? "";
            string stem = Path.GetFileNameWithoutExtension(_baseFilePath);
            string ext = Path.GetExtension(_baseFilePath);
            if (string.IsNullOrEmpty(ext)) ext = (_format == SessionLogFormat.Jsonl) ? ".jsonl" : ".csv";
            string fileName = string.Format(CultureInfo.InvariantCulture, "{0}-{1:yyyyMMdd}-p{2:D3}{3}", stem, tsUtc, nextIndex, ext);
            return Path.Combine(dir, fileName);
        }

        private void RotateSegmentInternal(DateTime tsUtc)
        {
            if (_writer != null)
            {
                try { _writer.Flush(); } catch { }
                try { _writer.Dispose(); } catch { }
                _writer = null;
            }
            _segmentIndex++;
            _rotationCount++;
            string nextPath = BuildRotatedSegmentPath(_segmentIndex, tsUtc);
            OpenSegmentInternal(nextPath, tsUtc.Date);
            _unflushedCount = 0;
            _lastFlushUtc = DateTime.UtcNow;
            PruneOldSegmentsInternal();
        }

        private void PruneOldSegmentsInternal()
        {
            int maxKeep = MaxRetainedFiles;
            if (maxKeep <= 0 || string.IsNullOrEmpty(_baseFilePath)) return;
            try
            {
                string dir = Path.GetDirectoryName(_baseFilePath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                string stem = Path.GetFileNameWithoutExtension(_baseFilePath);
                string ext = Path.GetExtension(_baseFilePath);
                if (string.IsNullOrEmpty(ext)) ext = (_format == SessionLogFormat.Jsonl) ? ".jsonl" : ".csv";

                // Scope retention to sibling session files of the same format (or same base prefix for custom paths)
                string pattern = stem.StartsWith("session-", StringComparison.OrdinalIgnoreCase)
                    ? ("session-*" + ext)
                    : (stem + "*" + ext);
                string[] matches = Directory.GetFiles(dir, pattern);
                if (matches.Length <= maxKeep) return;

                Array.Sort(matches, (a, b) =>
                {
                    DateTime ta = File.GetLastWriteTimeUtc(a);
                    DateTime tb = File.GetLastWriteTimeUtc(b);
                    int cmp = ta.CompareTo(tb);
                    return cmp != 0 ? cmp : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                });

                string activeFull = Path.GetFullPath(_activeFilePath);
                int toRemove = matches.Length - maxKeep;
                for (int i = 0; i < matches.Length && toRemove > 0; i++)
                {
                    if (Path.GetFullPath(matches[i]).Equals(activeFull, StringComparison.OrdinalIgnoreCase))
                        continue;
                    try
                    {
                        File.Delete(matches[i]);
                        toRemove--;
                    }
                    catch { }
                }
            }
            catch { }
        }

        public const string CsvHeader =
            "TimestampUtc,CPU_Temp_C,iGPU_Temp_C,DDR_Temp_C,NVMe_Temp_C,Ambient_Temp_C,APU_Power_W,Fan1_RPM,Fan2_RPM,Fan1_PWM_Pct,Fan2_PWM_Pct,Mode,CPU_Load_Pct,GPU_Load_Pct,FPS,Frametime_Ms,P1Low_FPS,P01Low_FPS,DisplayLatency_Ms,Process,Features";

        internal static string SanitizeCsvField(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\r' || c == '\n' || c == '\t')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ')
                        sb.Append(' ');
                }
                else if (c < 0x20 || c == 0x7F)
                {
                    continue;
                }
                else if (c == '"')
                {
                    sb.Append('\'');
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString().Trim();
        }

        public static string FormatCsvRow(DateTime timestampUtc, FanStatus st)
        {
            string mode = SanitizeCsvField(st.Mode ?? "Auto");
            string proc = SanitizeCsvField(st.RtssProcessName ?? "");
            string feats = SanitizeCsvField(st.RadeonFeaturesSummary ?? "");
            return string.Format(CultureInfo.InvariantCulture,
                "{0:yyyy-MM-ddTHH:mm:ss.fffZ},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},\"{11}\",{12},{13},{14},{15:0.00},{16},{17},{18:0.00},\"{19}\",\"{20}\"",
                timestampUtc,
                st.CpuTemp,
                st.GpuTemp,
                st.DdrTemp,
                st.NvmeTemp,
                st.AmbientTemp,
                st.ApuPowerWatts,
                st.Fan1Rpm,
                st.Fan2Rpm,
                st.Fan1Pct,
                st.Fan2Pct,
                mode,
                st.CpuLoadPct,
                st.GfxActivityPct,
                st.RtssFps > 0 ? st.RtssFps : 0,
                st.RtssFrametimeMs,
                st.RtssP1LowFps,
                st.RtssP01LowFps,
                st.DisplayLatencyMs,
                proc,
                feats);
        }

        public static string FormatJsonlRow(DateTime timestampUtc, FanStatus st)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"ts\":\"{0:yyyy-MM-ddTHH:mm:ss.fffZ}\",\"cpuC\":{1},\"gpuC\":{2},\"ddrC\":{3},\"nvmeC\":{4},\"ambC\":{5},\"apuW\":{6},\"fan1Rpm\":{7},\"fan2Rpm\":{8},\"fan1Pct\":{9},\"fan2Pct\":{10},\"mode\":\"{11}\",\"cpuLoad\":{12},\"gpuLoad\":{13},\"fps\":{14},\"ftMs\":{15:0.00},\"p1Low\":{16},\"p01Low\":{17},\"latMs\":{18:0.00},\"proc\":\"{19}\",\"features\":\"{20}\",\"fg\":\"{21}\",\"throttling\":{22}}}",
                timestampUtc,
                st.CpuTemp,
                st.GpuTemp,
                st.DdrTemp,
                st.NvmeTemp,
                st.AmbientTemp,
                st.ApuPowerWatts,
                st.Fan1Rpm,
                st.Fan2Rpm,
                st.Fan1Pct,
                st.Fan2Pct,
                SimpleJson.Escape(st.Mode ?? "Auto"),
                st.CpuLoadPct,
                st.GfxActivityPct,
                st.RtssFps > 0 ? st.RtssFps : 0,
                st.RtssFrametimeMs,
                st.RtssP1LowFps,
                st.RtssP01LowFps,
                st.DisplayLatencyMs,
                SimpleJson.Escape(st.RtssProcessName ?? ""),
                SimpleJson.Escape(st.RadeonFeaturesSummary ?? ""),
                SimpleJson.Escape(st.FrameGenSummary ?? ""),
                st.IsThermalThrottling ? "true" : "false");
        }

        public bool WriteSample(FanStatus st)
        {
            lock (_lock)
            {
                if (!_isLogging || _writer == null)
                    return false;
                try
                {
                    DateTime ts = (st.SampledUtc != DateTime.MinValue) ? st.SampledUtc : DateTime.UtcNow;
                    string line = (_format == SessionLogFormat.Jsonl)
                        ? FormatJsonlRow(ts, st)
                        : FormatCsvRow(ts, st);
                    long lineBytes = Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
                    bool dateRolled = ts.Date > _activeSegmentDateUtc;
                    bool sizeExceeded = MaxFileBytes > 0 && _activeSegmentBytes > 0 && (_activeSegmentBytes + lineBytes) > MaxFileBytes;
                    if (dateRolled || sizeExceeded)
                    {
                        RotateSegmentInternal(ts);
                    }
                    _writer.WriteLine(line);
                    _activeSegmentBytes += lineBytes;
                    _writtenCount++;
                    _unflushedCount++;
                    DateTime now = DateTime.UtcNow;
                    if (_unflushedCount >= 5 || (now - _lastFlushUtc).TotalSeconds >= 2.0)
                    {
                        _writer.Flush();
                        _unflushedCount = 0;
                        _lastFlushUtc = now;
                    }
                    return true;
                }
                catch
                {
                    StopInternal();
                    return false;
                }
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                StopInternal();
            }
        }

        private void StopInternal()
        {
            _isLogging = false;
            if (_writer != null)
            {
                try { _writer.Flush(); } catch { }
                try { _writer.Dispose(); } catch { }
                _writer = null;
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
