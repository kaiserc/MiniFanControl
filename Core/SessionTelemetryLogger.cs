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
    /// to CSV or JSONL with periodic flushing and fail-safe I/O handling.
    /// </summary>
    public sealed class SessionTelemetryLogger : IDisposable
    {
        private readonly object _lock = new object();
        private StreamWriter _writer;
        private SessionLogFormat _format;
        private string _activeFilePath;
        private int _writtenCount;
        private int _unflushedCount;
        private DateTime _lastFlushUtc;
        private bool _isLogging;

        public bool IsLogging { get { lock (_lock) { return _isLogging; } } }
        public string ActiveFilePath { get { lock (_lock) { return _activeFilePath; } } }
        public SessionLogFormat ActiveFormat { get { lock (_lock) { return _format; } } }
        public int WrittenSampleCount { get { lock (_lock) { return _writtenCount; } } }

        public static string GetDefaultLogPath(SessionLogFormat format)
        {
            string baseDir = Path.Combine(AppPaths.GetAppDataDir(true), "logs");
            string ext = (format == SessionLogFormat.Jsonl) ? ".jsonl" : ".csv";
            return Path.Combine(baseDir, string.Format(CultureInfo.InvariantCulture, "session-{0:yyyyMMdd-HHmmss}{1}", DateTime.Now, ext));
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
                    string dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    bool fileExisted = File.Exists(filePath) && new FileInfo(filePath).Length > 0;
                    FileStream fs = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.Read);
                    _writer = new StreamWriter(fs, new UTF8Encoding(false));
                    _format = format;
                    _activeFilePath = filePath;
                    _writtenCount = 0;
                    _unflushedCount = 0;
                    _lastFlushUtc = DateTime.UtcNow;
                    _isLogging = true;

                    if (format == SessionLogFormat.Csv && !fileExisted)
                    {
                        _writer.WriteLine(CsvHeader);
                        _writer.Flush();
                    }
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

        public const string CsvHeader =
            "TimestampUtc,CPU_Temp_C,iGPU_Temp_C,DDR_Temp_C,NVMe_Temp_C,Ambient_Temp_C,APU_Power_W,Fan1_RPM,Fan2_RPM,Fan1_PWM_Pct,Fan2_PWM_Pct,Mode,CPU_Load_Pct,GPU_Load_Pct,FPS,Frametime_Ms,P1Low_FPS,P01Low_FPS,DisplayLatency_Ms,Process,Features";

        public static string FormatCsvRow(DateTime timestampUtc, FanStatus st)
        {
            string mode = (st.Mode ?? "Auto").Replace("\"", "'");
            string proc = (st.RtssProcessName ?? "").Replace("\"", "'");
            string feats = (st.RadeonFeaturesSummary ?? "").Replace("\"", "'");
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
                    _writer.WriteLine(line);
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
