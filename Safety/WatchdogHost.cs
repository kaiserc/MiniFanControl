using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace MiniFanControl
{
    /// <summary>
    /// Manages the out-of-process watchdog supervisor child process and its ACL-protected named IPC
    /// channels (Heartbeat, Shutdown, Ready, and External Failsafe latch).
    /// </summary>
    public sealed class WatchdogHost : IDisposable
    {
        private readonly object _lock = new object();
        private Process _process;
        private EventWaitHandle _heartbeatEvent;
        private EventWaitHandle _shutdownEvent;
        private EventWaitHandle _readyEvent;
        private EventWaitHandle _failsafeEvent;
        private volatile bool _started = false;
        private long _lastHeartbeatUtcTicks = DateTime.MinValue.Ticks;

        public bool IsStarted
        {
            get { return _started; }
        }

        public bool Start(bool demoMode)
        {
            lock (_lock)
            {
                if (_started && _process != null && !_process.HasExited)
                    return true;
            }

            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                bool createdHb, createdSd, createdReady, createdFs;
                EventWaitHandle hb = WatchdogSupervisor.CreateOrOpenEvent(WatchdogSupervisor.GetHeartbeatEventName(myPid), EventResetMode.AutoReset, out createdHb, WatchdogIpcRole.Signaler);
                EventWaitHandle sd = WatchdogSupervisor.CreateOrOpenEvent(WatchdogSupervisor.GetShutdownEventName(myPid), EventResetMode.ManualReset, out createdSd, WatchdogIpcRole.Signaler);
                EventWaitHandle rd = WatchdogSupervisor.CreateOrOpenEvent(WatchdogSupervisor.GetReadyEventName(myPid), EventResetMode.ManualReset, out createdReady, WatchdogIpcRole.Waiter);
                EventWaitHandle fs = WatchdogSupervisor.CreateOrOpenEvent(WatchdogSupervisor.GetFailsafeEventName(myPid), EventResetMode.ManualReset, out createdFs, WatchdogIpcRole.Signaler);

                if (hb == null || sd == null || rd == null)
                {
                    if (hb != null) try { hb.Close(); } catch { }
                    if (sd != null) try { sd.Close(); } catch { }
                    if (rd != null) try { rd.Close(); } catch { }
                    if (fs != null) try { fs.Close(); } catch { }
                    WatchdogSupervisor.LogWatchdogEvent("Failed to create secure IPC events for watchdog. Supervisor not started.");
                    StopGracefully();
                    return false;
                }

                if (fs != null)
                {
                    try { fs.Reset(); } catch { }
                }

                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string helperPath = Path.Combine(exeDir, "minifan-helper.exe");
                if (!File.Exists(helperPath))
                {
                    helperPath = Path.Combine(exeDir, "MiniFanControl.exe");
                }

                if (!File.Exists(helperPath))
                {
                    if (hb != null) try { hb.Close(); } catch { }
                    if (sd != null) try { sd.Close(); } catch { }
                    if (rd != null) try { rd.Close(); } catch { }
                    if (fs != null) try { fs.Close(); } catch { }
                    _started = false;
                    WatchdogSupervisor.LogWatchdogEvent("Watchdog helper executable not found: " + helperPath);
                    return false;
                }

                lock (_lock)
                {
                    CloseHandleQuietly(ref _readyEvent);
                    CloseHandleQuietly(ref _heartbeatEvent);
                    CloseHandleQuietly(ref _shutdownEvent);
                    CloseHandleQuietly(ref _failsafeEvent);
                    _heartbeatEvent = hb;
                    _shutdownEvent = sd;
                    _readyEvent = rd;
                    _failsafeEvent = fs;
                }

                string args = string.Format("watchdog --pid {0} --timeout {1}{2}",
                    myPid, WatchdogSupervisor.DEFAULT_TIMEOUT_MS, demoMode ? " --demo" : "");
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = helperPath,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Process proc = Process.Start(psi);
                lock (_lock)
                {
                    _process = proc;
                }

                if (proc != null && !proc.HasExited)
                {
                    bool readySignaled = rd.WaitOne(3000);
                    if (readySignaled && !proc.HasExited)
                    {
                        _started = true;
                        Interlocked.Exchange(ref _lastHeartbeatUtcTicks, DateTime.UtcNow.Ticks);
                        WatchdogSupervisor.LogWatchdogEvent(string.Format(
                            "Supervisor process PID {0} launched and completed handshake for parent PID {1}.",
                            proc.Id, myPid));
                        return true;
                    }

                    _started = false;
                    WatchdogSupervisor.LogWatchdogEvent(string.Format(
                        "Supervisor process PID {0} failed handshake (ready={1}, hasExited={2}).",
                        proc.Id, readySignaled, proc.HasExited));
                    StopGracefully();
                    return false;
                }

                _started = false;
                WatchdogSupervisor.LogWatchdogEvent("Watchdog process failed to stay running after launch.");
                StopGracefully();
                return false;
            }
            catch (Exception ex)
            {
                _started = false;
                WatchdogSupervisor.LogWatchdogEvent("Exception while starting watchdog supervisor: " + ex.Message);
                return false;
            }
        }

        public void PulseHeartbeat()
        {
            EventWaitHandle hb = _heartbeatEvent;
            if (hb != null)
            {
                try
                {
                    hb.Set();
                    Interlocked.Exchange(ref _lastHeartbeatUtcTicks, DateTime.UtcNow.Ticks);
                }
                catch { }
            }
        }

        public bool IsExternalFailsafeTriggered()
        {
            EventWaitHandle fs = _failsafeEvent;
            if (fs == null) return false;
            try
            {
                return fs.WaitOne(0);
            }
            catch
            {
                return false;
            }
        }

        public void ClearExternalFailsafe()
        {
            EventWaitHandle fs = _failsafeEvent;
            if (fs != null)
            {
                try { fs.Reset(); } catch { }
            }
        }

        public bool CheckUnexpectedExit(out int exitedPid, out int exitCode)
        {
            exitedPid = -1;
            exitCode = -1;
            lock (_lock)
            {
                if (!_started || _process == null)
                    return false;

                bool hasExited = false;
                try { hasExited = _process.HasExited; } catch { }
                if (!hasExited)
                    return false;

                _started = false;
                try { exitedPid = _process.Id; } catch { }
                try { exitCode = _process.ExitCode; } catch { }
                return true;
            }
        }

        public void StopGracefully()
        {
            lock (_lock)
            {
                try
                {
                    if (_shutdownEvent != null)
                    {
                        _shutdownEvent.Set();
                    }
                    if (_process != null && !_process.HasExited)
                    {
                        _process.WaitForExit(1000);
                    }
                }
                catch { }
                finally
                {
                    _started = false;
                    CloseHandleQuietly(ref _readyEvent);
                    CloseHandleQuietly(ref _heartbeatEvent);
                    CloseHandleQuietly(ref _shutdownEvent);
                    CloseHandleQuietly(ref _failsafeEvent);
                    if (_process != null)
                    {
                        try { _process.Dispose(); } catch { }
                        _process = null;
                    }
                }
            }
        }

        public void Dispose()
        {
            StopGracefully();
        }

        private static void CloseHandleQuietly(ref EventWaitHandle handle)
        {
            if (handle != null)
            {
                try { handle.Close(); } catch { }
                handle = null;
            }
        }
    }
}
