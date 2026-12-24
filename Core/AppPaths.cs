using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MiniFanControl
{
    /// <summary>
    /// Shared path resolution helper ensuring Program Files installations redirect all writable
    /// state (config, logs, diagnostics) to %LocalAppData%\MiniFanControl while portable runs
    /// stay self-contained next to the executable.
    /// </summary>
    public static class AppPaths
    {
        /// <summary>Optional test-only seam to simulate shared-directory ACL hardening behavior deterministically.</summary>
        internal static Func<string, bool> TestSharedDirAclHardenerOverride = null;

        /// <summary>Optional test-only seam to simulate shared ProgramData file ownership/ACL trust checks.</summary>
        internal static Func<string, bool> TestTrustedSharedFileOverride = null;

        public static bool IsInstalledInProgramFiles()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrEmpty(baseDir)) return false;

            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            return (!string.IsNullOrEmpty(progFiles) && baseDir.StartsWith(progFiles, StringComparison.OrdinalIgnoreCase)) ||
                   (!string.IsNullOrEmpty(progFilesX86) && baseDir.StartsWith(progFilesX86, StringComparison.OrdinalIgnoreCase));
        }

        public static string GetAppDataDir(bool ensureCreated = false)
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData)) return AppDomain.CurrentDomain.BaseDirectory;
            string dir = Path.Combine(localAppData, "MiniFanControl");
            if (ensureCreated)
            {
                try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            }
            return dir;
        }

        /// <summary>
        /// Restricts NTFS permissions on a shared %ProgramData%\MiniFanControl directory to
        /// LocalSystem and Built-in Administrators only (with inheritance disabled), preventing
        /// standard local users from pre-creating or tampering with service configs or unlock stores.
        /// </summary>
        internal static bool TryHardenSharedDirectoryAcl(string dirPath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath))
            {
                error = "Directory not found.";
                return false;
            }
            if (TestSharedDirAclHardenerOverride != null)
            {
                bool simulatedOk = TestSharedDirAclHardenerOverride(dirPath);
                if (!simulatedOk) error = "Simulated shared directory ACL hardening failure.";
                return simulatedOk;
            }
            try
            {
                // D:P disables inheritance from %ProgramData% (which grants BUILTIN\Users CreateFiles).
                // (A;OICI;FA;;;SY)(A;OICI;FA;;;BA) grants Full Control strictly to SYSTEM and Administrators.
                const string sddl = "D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";
                DirectorySecurity sec = new DirectorySecurity();
                sec.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);

#if NET8_0_OR_GREATER
                FileSystemAclExtensions.SetAccessControl(new DirectoryInfo(dirPath), sec);
#else
                Directory.SetAccessControl(dirPath, sec);
#endif
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Verifies that a privileged file stored under %ProgramData%\MiniFanControl is owned by
        /// LocalSystem or Built-in Administrators and does not grant write permissions to unprivileged
        /// local principals (BUILTIN\Users, Everyone, Authenticated Users).
        /// </summary>
        internal static bool IsFileTrustedForSharedProgramData(string filePath, out string reason)
        {
            reason = null;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                reason = "File not found.";
                return false;
            }
            if (TestTrustedSharedFileOverride != null)
            {
                bool sim = TestTrustedSharedFileOverride(filePath);
                if (!sim) reason = "Simulated untrusted shared ProgramData file.";
                return sim;
            }
            try
            {
#if NET8_0_OR_GREATER
                FileSecurity sec = FileSystemAclExtensions.GetAccessControl(new FileInfo(filePath), AccessControlSections.Owner | AccessControlSections.Access);
#else
                FileSecurity sec = File.GetAccessControl(filePath, AccessControlSections.Owner | AccessControlSections.Access);
#endif
                SecurityIdentifier sysSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                SecurityIdentifier adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                SecurityIdentifier ownerSid = sec.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
                if (ownerSid == null || (!ownerSid.Equals(sysSid) && !ownerSid.Equals(adminSid)))
                {
                    reason = "File owner is not LocalSystem or Built-in Administrators (" + (ownerSid != null ? ownerSid.Value : "null") + ").";
                    return false;
                }

                SecurityIdentifier usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
                SecurityIdentifier worldSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
                SecurityIdentifier authUsersSid = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
                FileSystemRights writeMask = FileSystemRights.Write
                    | FileSystemRights.Modify
                    | FileSystemRights.FullControl
                    | FileSystemRights.AppendData
                    | FileSystemRights.WriteData
                    | FileSystemRights.WriteAttributes
                    | FileSystemRights.WriteExtendedAttributes
                    | FileSystemRights.ChangePermissions
                    | FileSystemRights.TakeOwnership;

                AuthorizationRuleCollection rules = sec.GetAccessRules(true, true, typeof(SecurityIdentifier));
                foreach (FileSystemAccessRule rule in rules)
                {
                    if (rule.AccessControlType != AccessControlType.Allow) continue;
                    SecurityIdentifier id = rule.IdentityReference as SecurityIdentifier;
                    if (id == null) continue;
                    if (id.Equals(usersSid) || id.Equals(worldSid) || id.Equals(authUsersSid))
                    {
                        if ((rule.FileSystemRights & writeMask) != 0)
                        {
                            reason = "File grants write access to unprivileged principal (" + id.Value + ").";
                            return false;
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        public static string GetSharedMachineDataDir(bool ensureCreated = false)
        {
            string commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (string.IsNullOrEmpty(commonAppData)) return AppDomain.CurrentDomain.BaseDirectory;
            string dir = Path.Combine(commonAppData, "MiniFanControl");
            if (ensureCreated)
            {
                try
                {
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    string aclErr;
                    if (!TryHardenSharedDirectoryAcl(dir, out aclErr))
                    {
                        WatchdogSupervisor.LogWatchdogEvent("[SECURITY] Failed to restrict NTFS ACL on shared directory '" + dir + "': " + (aclErr ?? "unknown error"));
                    }
                }
                catch { }
            }
            return dir;
        }

        public static string GetSharedServiceConfigPath(bool ensureCreated = false)
        {
            return Path.Combine(GetSharedMachineDataDir(ensureCreated), "minifancontrol.cfg");
        }

        public static string GetWritablePath(string fileName)
        {
            if (IsInstalledInProgramFiles())
            {
                return Path.Combine(GetAppDataDir(true), fileName);
            }
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
        }
    }
}
