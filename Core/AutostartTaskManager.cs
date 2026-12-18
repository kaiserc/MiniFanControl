using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace MiniFanControl
{
    /// <summary>
    /// Manages MiniFanControl logon autostart using Windows' native in-process Task Scheduler 2.0
    /// COM API (Schedule.Service). Executes COM RPC calls on an MTA worker thread with a 1500 ms
    /// timeout so WinForms STA/watchdog loops never stall, handles split-token UAC &amp; over-the-shoulder
    /// elevation via active-session user resolution, and sets ExecutionTimeLimit = "PT0S"
    /// (no 72-hour termination) with normal desktop process priority.
    /// </summary>
    public static class AutostartTaskManager
    {
        public const string DEFAULT_TASK_NAME = "MiniFanControl_Autostart";

        private const int TASK_CREATE_OR_UPDATE = 6;
        private const int TASK_LOGON_INTERACTIVE_TOKEN = 3;
        private const int TASK_LOGON_GROUP = 4;
        private const int TASK_RUNLEVEL_LUA = 0;
        private const int TASK_RUNLEVEL_HIGHEST = 1;
        private const int TASK_TRIGGER_LOGON = 9;
        private const int TASK_ACTION_EXEC = 0;
        private const int TASK_INSTANCES_IGNORE_NEW = 2;
        private const int TASK_PRIORITY_NORMAL = 5;
        private const int COM_TIMEOUT_MS = 1500;

        private const int HR_FILE_NOT_FOUND = unchecked((int)0x80070002);
        private const int HR_PATH_NOT_FOUND = unchecked((int)0x80070003);
        private const int HR_ACCESS_DENIED = unchecked((int)0x80070005);

        private const uint TOKEN_QUERY = 0x0008;
        private const int TOKEN_ELEVATION_TYPE_CLASS = 18;
        private const int TOKEN_ELEVATION_TYPE_LIMITED = 3;

        private const int WTS_CURRENT_SESSION = -1;
        private const int WTS_USER_NAME = 5;
        private const int WTS_DOMAIN_NAME = 7;

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetTokenInformation(IntPtr TokenHandle, int TokenInformationClass, out int TokenInformation, int TokenInformationLength, out int ReturnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool WTSQuerySessionInformationW(IntPtr hServer, int sessionId, int wtsInfoClass, out IntPtr ppBuffer, out uint pBytesReturned);

        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr pMemory);

        public static bool IsCurrentProcessElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id == null) return false;
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Returns true when running non-elevated under a split-token Administrator account
        /// (TokenElevationTypeLimited). A LeastPrivilege Scheduled Task for an app whose manifest
        /// requests highestAvailable would fail at logon with ERROR_ELEVATION_REQUIRED (740).
        /// </summary>
        public static bool IsSplitTokenAdministrator()
        {
            if (IsCurrentProcessElevated()) return false;
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, out hToken) || hToken == IntPtr.Zero)
                    return false;

                int elevationType;
                int retLen;
                if (GetTokenInformation(hToken, TOKEN_ELEVATION_TYPE_CLASS, out elevationType, sizeof(int), out retLen))
                    return elevationType == TOKEN_ELEVATION_TYPE_LIMITED;

                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hToken != IntPtr.Zero)
                    CloseHandle(hToken);
            }
        }

        /// <summary>
        /// Resolves the logged-in interactive Windows desktop session user (DOMAIN\Username) so an
        /// elevated over-the-shoulder UAC installer registers autostart for the desktop user instead
        /// of the separate Admin credentials used at the UAC prompt.
        /// </summary>
        public static string ResolveActiveDesktopUser()
        {
            try
            {
                string user = QueryWtsSessionString(WTS_USER_NAME);
                if (string.IsNullOrEmpty(user))
                    return null;

                string domain = QueryWtsSessionString(WTS_DOMAIN_NAME);
                return !string.IsNullOrEmpty(domain) ? (domain + "\\" + user) : user;
            }
            catch
            {
                return null;
            }
        }

        private static string QueryWtsSessionString(int infoClass)
        {
            IntPtr buffer = IntPtr.Zero;
            uint bytes = 0;
            try
            {
                if (!WTSQuerySessionInformationW(IntPtr.Zero, WTS_CURRENT_SESSION, infoClass, out buffer, out bytes))
                    return null;
                if (buffer == IntPtr.Zero || bytes <= sizeof(char))
                    return null;

                string s = Marshal.PtrToStringUni(buffer);
                return string.IsNullOrEmpty(s) ? null : s.Trim();
            }
            catch
            {
                return null;
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                    WTSFreeMemory(buffer);
            }
        }

        public static bool TryInspectComAvailability(out bool comClassRegistered, out bool rpcConnected, out bool rpcAccessDenied)
        {
            bool localRegistered = false;
            bool localConnected = false;
            bool localDenied = false;

            RunInMta(delegate
            {
                List<object> tracked = new List<object>(2);
                try
                {
                    Type svcType = Type.GetTypeFromProgID("Schedule.Service", false);
                    if (svcType == null) return;

                    object service = Activator.CreateInstance(svcType);
                    if (service == null) return;
                    tracked.Add(service);
                    localRegistered = true;

                    InvokeMethod(service, "Connect", new object[0]);
                    localConnected = true;
                }
                catch (Exception ex)
                {
                    Exception root = UnwrapException(ex);
                    if (root is UnauthorizedAccessException)
                    {
                        localDenied = true;
                    }
                    else
                    {
                        COMException comEx = root as COMException;
                        if (comEx != null && comEx.ErrorCode == HR_ACCESS_DENIED)
                            localDenied = true;
                    }
                }
                finally
                {
                    ReleaseTrackedComObjects(tracked);
                }
            });

            comClassRegistered = localRegistered;
            rpcConnected = localConnected;
            rpcAccessDenied = localDenied;
            return localRegistered;
        }

        public static bool IsTaskRegistered(string taskName)
        {
            if (string.IsNullOrEmpty(taskName)) return false;

            bool isRegistered = false;
            RunInMta(delegate
            {
                List<object> tracked = new List<object>(4);
                try
                {
                    Type svcType = Type.GetTypeFromProgID("Schedule.Service", false);
                    if (svcType == null) return;

                    object service = Track(tracked, Activator.CreateInstance(svcType));
                    if (service == null) return;

                    InvokeMethod(service, "Connect", new object[0]);
                    object rootFolder = Track(tracked, InvokeMethod(service, "GetFolder", new object[] { "\\" }));
                    if (rootFolder == null) return;

                    object task = Track(tracked, InvokeMethod(rootFolder, "GetTask", new object[] { taskName }));
                    if (task == null) return;

                    object enabledObj = GetProperty(task, "Enabled");
                    isRegistered = (enabledObj is bool) ? (bool)enabledObj : true;
                }
                catch (Exception ex)
                {
                    Exception root = UnwrapException(ex);
                    COMException comEx = root as COMException;
                    bool expectedMissing = (root is FileNotFoundException || root is DirectoryNotFoundException ||
                        (comEx != null && (comEx.ErrorCode == HR_FILE_NOT_FOUND || comEx.ErrorCode == HR_PATH_NOT_FOUND)));
                    if (!expectedMissing)
                        WatchdogSupervisor.LogWatchdogEvent("Autostart query failed for '" + taskName + "': " + root.Message);
                    isRegistered = false;
                }
                finally
                {
                    ReleaseTrackedComObjects(tracked);
                }
            });

            return isRegistered;
        }

        public static bool IsAnyAutostartEnabled(string taskName, string startupBatPath, string legacyBatPath)
        {
            if (!string.IsNullOrEmpty(startupBatPath) && File.Exists(startupBatPath))
                return true;
            if (!string.IsNullOrEmpty(legacyBatPath) && File.Exists(legacyBatPath))
                return true;
            return IsTaskRegistered(taskName);
        }

        /// <summary>
        /// Builds a Task Scheduler 2.0 definition via Schedule.Service in memory and returns its
        /// canonical XML without registering it. Used by self-tests to validate COM interop safely.
        /// </summary>
        public static bool TryBuildLogonTaskXml(string exePath, string arguments, bool highestRunLevel, out string xml, out string error)
        {
            return TryBuildLogonTaskXml(exePath, arguments, highestRunLevel, null, out xml, out error);
        }

        public static bool TryBuildLogonTaskXml(string exePath, string arguments, bool highestRunLevel, string targetUserId, out string xml, out string error)
        {
            xml = null;
            error = null;
            if (string.IsNullOrEmpty(exePath))
            {
                error = "Executable path is required.";
                return false;
            }

            string localXml = null;
            string localErr = null;
            bool ok = false;

            bool completed = RunInMta(delegate
            {
                List<object> tracked = new List<object>(12);
                try
                {
                    Type svcType = Type.GetTypeFromProgID("Schedule.Service", false);
                    if (svcType == null)
                    {
                        localErr = "Schedule.Service COM class is unavailable.";
                        return;
                    }

                    object service = Track(tracked, Activator.CreateInstance(svcType));
                    InvokeMethod(service, "Connect", new object[0]);

                    bool isSystemAccount;
                    string resolvedUser = !string.IsNullOrEmpty(targetUserId)
                        ? targetUserId.Trim()
                        : GetCurrentUserAccountName(out isSystemAccount);
                    isSystemAccount = string.IsNullOrEmpty(targetUserId) && IsCurrentProcessSystem();
                    object taskDef = CreatePopulatedTaskDefinition(tracked, service, exePath, arguments, resolvedUser, isSystemAccount, highestRunLevel);

                    object xmlObj = GetProperty(taskDef, "XmlText");
                    localXml = xmlObj as string;
                    if (string.IsNullOrEmpty(localXml))
                    {
                        localErr = "Task definition returned empty XmlText.";
                        return;
                    }
                    ok = true;
                }
                catch (Exception ex)
                {
                    localErr = UnwrapException(ex).Message;
                }
                finally
                {
                    ReleaseTrackedComObjects(tracked);
                }
            });

            if (!completed)
            {
                error = "Timed out connecting to Windows Task Scheduler service.";
                return false;
            }

            xml = localXml;
            error = localErr;
            return ok;
        }

        /// <summary>
        /// Registers or updates a logon task using Schedule.Service COM API.
        /// Attempts HighestAvailable when elevated, guards against split-token admin LUA mismatches,
        /// and resolves the active desktop user for over-the-shoulder UAC elevation.
        /// </summary>
        public static bool TryRegisterLogonTask(string taskName, string exePath, string arguments, out bool registeredElevated, out string error)
        {
            return TryRegisterLogonTask(taskName, exePath, arguments, null, out registeredElevated, out error);
        }

        public static bool TryRegisterLogonTask(string taskName, string exePath, string arguments, string targetUserId, out bool registeredElevated, out string error)
        {
            registeredElevated = false;
            error = null;
            if (string.IsNullOrEmpty(taskName))
            {
                error = "Task name is required.";
                return false;
            }
            if (string.IsNullOrEmpty(exePath))
            {
                error = "Executable path is required.";
                return false;
            }

            bool isElevated = IsCurrentProcessElevated();
            bool dummySys;
            string currentProcessUser = GetCurrentUserAccountName(out dummySys);
            string effectiveUser = !string.IsNullOrEmpty(targetUserId) ? targetUserId.Trim() : null;

            if (string.IsNullOrEmpty(effectiveUser) && isElevated)
            {
                string desktopUser = ResolveActiveDesktopUser();
                if (!string.IsNullOrEmpty(desktopUser) &&
                    !string.Equals(desktopUser, currentProcessUser, StringComparison.OrdinalIgnoreCase))
                {
                    effectiveUser = desktopUser;
                }
            }

            if (string.IsNullOrEmpty(effectiveUser))
            {
                effectiveUser = currentProcessUser;
            }

            bool targetMatchesElevatedCaller = isElevated &&
                (string.IsNullOrEmpty(effectiveUser) ||
                 string.Equals(effectiveUser, currentProcessUser, StringComparison.OrdinalIgnoreCase));

            if (targetMatchesElevatedCaller)
            {
                if (TryRegisterLogonTaskInternal(taskName, exePath, arguments, effectiveUser, true, out error))
                {
                    registeredElevated = true;
                    return true;
                }
            }
            else if (isElevated)
            {
                // Elevated over-the-shoulder UAC installing for another desktop user: register with
                // LeastPrivilege for the desktop session user so standard users don't get skipped or UAC-blocked.
                string overShoulderErr;
                if (TryRegisterLogonTaskInternal(taskName, exePath, arguments, effectiveUser, false, out overShoulderErr))
                {
                    registeredElevated = false;
                    error = null;
                    return true;
                }
                error = overShoulderErr;
                return false;
            }

            if (!isElevated && IsSplitTokenAdministrator())
            {
                error = "MiniFanControl is running non-elevated under an Administrator account. Restart MiniFanControl as Administrator to register UAC-free Elevated Autostart.";
                return false;
            }

            string luaError;
            if (TryRegisterLogonTaskInternal(taskName, exePath, arguments, effectiveUser, false, out luaError))
            {
                registeredElevated = false;
                error = null;
                return true;
            }

            if (string.IsNullOrEmpty(error))
                error = luaError;
            return false;
        }

        private static bool TryRegisterLogonTaskInternal(string taskName, string exePath, string arguments, string targetUserId, bool highestRunLevel, out string error)
        {
            string localErr = null;
            bool ok = false;

            bool completed = RunInMta(delegate
            {
                List<object> tracked = new List<object>(16);
                try
                {
                    Type svcType = Type.GetTypeFromProgID("Schedule.Service", false);
                    if (svcType == null)
                    {
                        localErr = "Schedule.Service COM class is unavailable.";
                        return;
                    }

                    object service = Track(tracked, Activator.CreateInstance(svcType));
                    InvokeMethod(service, "Connect", new object[0]);
                    object rootFolder = Track(tracked, InvokeMethod(service, "GetFolder", new object[] { "\\" }));

                    bool isSystemAccount = false;
                    string currentUserId = !string.IsNullOrEmpty(targetUserId)
                        ? targetUserId
                        : GetCurrentUserAccountName(out isSystemAccount);
                    if (string.IsNullOrEmpty(targetUserId))
                        isSystemAccount = IsCurrentProcessSystem();

                    object taskDef = CreatePopulatedTaskDefinition(tracked, service, exePath, arguments, currentUserId, isSystemAccount, highestRunLevel);

                    object principalArg = isSystemAccount ? (object)"BUILTIN\\Administrators" : null;
                    int logonType = isSystemAccount ? TASK_LOGON_GROUP : TASK_LOGON_INTERACTIVE_TOKEN;

                    object registeredTask = Track(tracked, InvokeMethod(rootFolder, "RegisterTaskDefinition", new object[]
                    {
                        taskName,
                        taskDef,
                        TASK_CREATE_OR_UPDATE,
                        principalArg,
                        null,
                        logonType
                    }));

                    ok = registeredTask != null;
                }
                catch (Exception ex)
                {
                    localErr = UnwrapException(ex).Message;
                }
                finally
                {
                    ReleaseTrackedComObjects(tracked);
                }
            });

            if (!completed)
            {
                // If the COM worker completed just after the join timeout, verify actual scheduler state
                // before reporting a false-negative registration failure to the user.
                if (IsTaskRegistered(taskName))
                {
                    error = null;
                    return true;
                }
                error = "Timed out registering Windows Scheduled Task.";
                return false;
            }

            error = localErr;
            return ok;
        }

        public static bool TryDeleteScheduledTask(string taskName, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(taskName)) return true;

            string localErr = null;
            bool ok = false;

            bool completed = RunInMta(delegate
            {
                List<object> tracked = new List<object>(4);
                try
                {
                    Type svcType = Type.GetTypeFromProgID("Schedule.Service", false);
                    if (svcType == null)
                    {
                        ok = true;
                        return;
                    }

                    object service = Track(tracked, Activator.CreateInstance(svcType));
                    InvokeMethod(service, "Connect", new object[0]);
                    object rootFolder = Track(tracked, InvokeMethod(service, "GetFolder", new object[] { "\\" }));

                    InvokeMethod(rootFolder, "DeleteTask", new object[] { taskName, 0 });
                    ok = true;
                }
                catch (Exception ex)
                {
                    Exception root = UnwrapException(ex);
                    if (root is FileNotFoundException || root is DirectoryNotFoundException)
                    {
                        ok = true;
                        return;
                    }

                    COMException comEx = root as COMException;
                    if (comEx != null && (comEx.ErrorCode == HR_FILE_NOT_FOUND || comEx.ErrorCode == HR_PATH_NOT_FOUND))
                    {
                        ok = true;
                        return;
                    }

                    localErr = root.Message;
                }
                finally
                {
                    ReleaseTrackedComObjects(tracked);
                }
            });

            if (!completed)
            {
                if (!IsTaskRegistered(taskName))
                {
                    error = null;
                    return true;
                }
                error = "Timed out deleting Windows Scheduled Task.";
                return false;
            }

            error = localErr;
            return ok;
        }

        public static void CleanupLegacyStartupFiles(string startupBatPath, string legacyBatPath)
        {
            TryDeleteFileQuietly(startupBatPath);
            TryDeleteFileQuietly(legacyBatPath);

            try
            {
                string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (!string.IsNullOrEmpty(startupDir))
                {
                    TryDeleteFileQuietly(Path.Combine(startupDir, "MiniFanControl.bat"));
                    TryDeleteFileQuietly(Path.Combine(startupDir, "K12FanControl.bat"));
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("Legacy startup folder cleanup notice: " + ex.Message);
            }
        }

        public static bool DisableAllAutostart(string taskName, string startupBatPath, string legacyBatPath, out string error)
        {
            string taskErr;
            bool taskDeleted = TryDeleteScheduledTask(taskName, out taskErr);
            CleanupLegacyStartupFiles(startupBatPath, legacyBatPath);

            if (!taskDeleted)
            {
                error = taskErr;
                return false;
            }

            error = null;
            return true;
        }

        private static object CreatePopulatedTaskDefinition(List<object> tracked, object service, string exePath, string arguments, string currentUserId, bool isSystemAccount, bool highestRunLevel)
        {
            object taskDef = Track(tracked, InvokeMethod(service, "NewTask", new object[] { 0 }));

            object regInfo = Track(tracked, GetProperty(taskDef, "RegistrationInfo"));
            if (regInfo != null)
            {
                SetProperty(regInfo, "Author", "MiniFanControl");
                SetProperty(regInfo, "Description", "Starts MiniFanControl minimized in the system tray at user logon.");
            }

            object principal = Track(tracked, GetProperty(taskDef, "Principal"));
            if (principal != null)
            {
                if (isSystemAccount)
                {
                    SetProperty(principal, "GroupId", "BUILTIN\\Administrators");
                    SetProperty(principal, "LogonType", TASK_LOGON_GROUP);
                }
                else
                {
                    if (!string.IsNullOrEmpty(currentUserId))
                        SetProperty(principal, "UserId", currentUserId);
                    SetProperty(principal, "LogonType", TASK_LOGON_INTERACTIVE_TOKEN);
                }
                SetProperty(principal, "RunLevel", highestRunLevel ? TASK_RUNLEVEL_HIGHEST : TASK_RUNLEVEL_LUA);
            }

            object settings = Track(tracked, GetProperty(taskDef, "Settings"));
            if (settings != null)
            {
                SetProperty(settings, "Enabled", true);
                SetProperty(settings, "Hidden", false);
                SetProperty(settings, "DisallowStartIfOnBatteries", false);
                SetProperty(settings, "StopIfGoingOnBatteries", false);
                SetProperty(settings, "AllowDemandStart", true);
                SetProperty(settings, "StartWhenAvailable", true);
                SetProperty(settings, "ExecutionTimeLimit", "PT0S");
                SetProperty(settings, "MultipleInstances", TASK_INSTANCES_IGNORE_NEW);
                SetProperty(settings, "Priority", TASK_PRIORITY_NORMAL);
            }

            object triggers = Track(tracked, GetProperty(taskDef, "Triggers"));
            object logonTrigger = Track(tracked, InvokeMethod(triggers, "Create", new object[] { TASK_TRIGGER_LOGON }));
            SetProperty(logonTrigger, "Enabled", true);
            if (!isSystemAccount && !string.IsNullOrEmpty(currentUserId))
            {
                SetProperty(logonTrigger, "UserId", currentUserId);
            }

            object actions = Track(tracked, GetProperty(taskDef, "Actions"));
            object execAction = Track(tracked, InvokeMethod(actions, "Create", new object[] { TASK_ACTION_EXEC }));
            string cleanExe = exePath.Trim().Trim('"');
            SetProperty(execAction, "Path", cleanExe);
            if (!string.IsNullOrEmpty(arguments))
                SetProperty(execAction, "Arguments", arguments.Trim());

            string workDir = null;
            try { workDir = Path.GetDirectoryName(cleanExe); } catch { }
            if (!string.IsNullOrEmpty(workDir))
                SetProperty(execAction, "WorkingDirectory", workDir);

            return taskDef;
        }

        private static bool RunInMta(ThreadStart action)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA)
            {
                action();
                return true;
            }

            Thread worker = new Thread(action);
            worker.IsBackground = true;
            worker.Name = "MFC-TaskSchedulerCom";
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
            return worker.Join(COM_TIMEOUT_MS);
        }

        private static bool IsCurrentProcessSystem()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    return id != null && id.IsSystem;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string GetCurrentUserAccountName(out bool isSystemAccount)
        {
            isSystemAccount = false;
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id == null) return null;
                    if (id.IsSystem)
                    {
                        isSystemAccount = true;
                    }
                    return id.Name;
                }
            }
            catch
            {
                return null;
            }
        }

        private static object InvokeMethod(object comObj, string methodName, object[] args)
        {
            if (comObj == null) return null;
            return comObj.GetType().InvokeMember(
                methodName,
                BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance,
                null,
                comObj,
                args,
                CultureInfo.InvariantCulture);
        }

        private static object GetProperty(object comObj, string propertyName)
        {
            if (comObj == null) return null;
            return comObj.GetType().InvokeMember(
                propertyName,
                BindingFlags.GetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                comObj,
                null,
                CultureInfo.InvariantCulture);
        }

        private static void SetProperty(object comObj, string propertyName, object value)
        {
            if (comObj == null) return;
            comObj.GetType().InvokeMember(
                propertyName,
                BindingFlags.SetProperty | BindingFlags.Public | BindingFlags.Instance,
                null,
                comObj,
                new object[] { value },
                CultureInfo.InvariantCulture);
        }

        private static Exception UnwrapException(Exception ex)
        {
            Exception cur = ex;
            while (cur is TargetInvocationException && cur.InnerException != null)
            {
                cur = cur.InnerException;
            }
            return cur;
        }

        private static void TryDeleteFileQuietly(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("Unable to delete legacy startup file '" + path + "': " + ex.Message);
            }
        }

        private static object Track(List<object> tracked, object comObj)
        {
            if (comObj != null && tracked != null)
                tracked.Add(comObj);
            return comObj;
        }

        private static void ReleaseTrackedComObjects(List<object> tracked)
        {
            if (tracked == null) return;
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                object obj = tracked[i];
                if (obj == null) continue;
                try
                {
                    if (Marshal.IsComObject(obj))
                        Marshal.ReleaseComObject(obj);
                }
                catch { }
            }
            tracked.Clear();
        }
    }
}
