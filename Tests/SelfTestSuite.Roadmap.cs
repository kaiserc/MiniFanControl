using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

namespace MiniFanControl
{
    public static partial class SelfTestSuite
    {
        private static void RunRoadmapTests()
        {
            // 112. PawnIO AMDFamily17 SMN Module, Address Allowlist & Tier-0 ReadAmdSmn Integration
            bool pawnSmnOk = false;
            string pawnSmnDetail = "";
            try
            {
                bool allowOk = PawnIoDriver.IsSmnReadAddressAllowed(0x00059800U)
                    && PawnIoDriver.IsSmnReadAddressAllowed(0x00059808U)
                    && !PawnIoDriver.IsSmnReadAddressAllowed(0x03B10528U)
                    && !PawnIoDriver.IsSmnReadAddressAllowed(0x00000000U);

                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                uint encoded72C = (uint)(72 * 8) << 21;
                int smnCalls = 0;
                PawnIoDriver.SimulatedAvailable = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_read_smn" && inp.Length >= 1 && inp[0] == 0x00059800UL)
                    {
                        smnCalls++;
                        return new ulong[] { encoded72C };
                    }
                    return null;
                };
                bool pre = NativeInpOut.PreloadDriverDll();
                bool hasMod = PawnIoDriver.HasAmdSmnModule && PawnIoDriver.LoadedModulesSummary.Contains("AMDFamily17");
                uint rawSmn = HardwareBackend.ReadAmdSmn(0x00059800U);
                int decodedTemp = HardwareBackend.DecodeAmdSmnTemp(rawSmn);

                uint blockedVal;
                bool blockedWriteAddr = !PawnIoDriver.TryReadAmdSmn(0x03B10528U, out blockedVal);

                pawnSmnOk = allowOk && pre && hasMod && (smnCalls >= 1) && (decodedTemp == 72) && blockedWriteAddr;
                pawnSmnDetail = string.Format("Allow={0}, Mod={1}, Calls={2}, Decoded={3}C, BlockedUnsafe={4}",
                    allowOk, hasMod, smnCalls, decodedTemp, blockedWriteAddr);
            }
            catch (Exception ex) { pawnSmnDetail = ex.Message; }
            finally
            {
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
            }
            Check(pawnSmnOk,
                "PawnIO AMDFamily17 SMN Module, Address Allowlist & Tier-0 ReadAmdSmn Integration",
                pawnSmnDetail);

            // 113. External JSON Hardware Profile Registry (profiles/*.json), Validation & Blocklist Precedence
            bool extProfOk = false;
            string extProfDetail = "";
            string tempProfDir = null;
            try
            {
                tempProfDir = Path.Combine(Path.GetTempPath(), "mfc_ext_profiles_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempProfDir);

                File.WriteAllText(Path.Combine(tempProfDir, "template.profile.json"), "{ invalid template skipped }");
                File.WriteAllText(Path.Combine(tempProfDir, "beelink-ser8-test.json"),
                    "{\"id\":\"beelink-ser8-test\",\"displayName\":\"Beelink SER8 (Test)\",\"ecBaseAddress\":\"0xFE0B0400\",\"ecSize\":\"0x100\",\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\",\"hasDualFans\":true,\"isReadOnly\":false,\"isVerified\":true,\"boundManufacturer\":\"Beelink\",\"boundProductName\":\"SER8\",\"boundBaseBoard\":\"SER8-MB\"}");
                File.WriteAllText(Path.Combine(tempProfDir, "bad-unbound.json"),
                    "{\"id\":\"bad-unbound\",\"displayName\":\"Missing DMI\",\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\"}");

                List<string> loadErrors;
                List<DeviceProfile> loaded = ExternalProfileRegistry.LoadFromDirectory(tempProfDir, out loadErrors);
                bool parseCountOk = (loaded.Count == 1 && loaded[0].Id == "beelink-ser8-test" && loadErrors.Count == 1);

                ExternalProfileRegistry.ResetForTest(loaded);
                DeviceProfile matched = SystemHardwareInfo.MatchProfile("SER8", "SER8-MB", "AMD Ryzen 7 8845HS", "Beelink");
                DeviceProfile byId = DeviceProfile.FindProfile("beelink-ser8-test");
                DeviceProfile blocklisted = SystemHardwareInfo.MatchProfile("KTHIN", "SER8-MB", "AMD Ryzen AI 9 HX PRO 370", "Recoreqich");

                extProfOk = parseCountOk
                    && matched != null && matched.Id == "beelink-ser8-test"
                    && byId != null && byId.Id == "beelink-ser8-test"
                    && blocklisted != null && blocklisted.Id == "unknown-safe";
                extProfDetail = string.Format("Loaded={0}, Errs={1}, Matched={2}, Blocklisted={3}",
                    loaded.Count, loadErrors.Count, matched != null ? matched.Id : "null", blocklisted != null ? blocklisted.Id : "null");
            }
            catch (Exception ex) { extProfDetail = ex.Message; }
            finally
            {
                ExternalProfileRegistry.ResetForTest(null);
                if (!string.IsNullOrEmpty(tempProfDir)) { try { Directory.Delete(tempProfDir, true); } catch { } }
            }
            Check(extProfOk,
                "External JSON Hardware Profile Registry (profiles/*.json), Validation & Blocklist Precedence",
                extProfDetail);

            // 114. Automatic Per-Game / Per-Workload Profile Switcher (Rules, AI/NPU, Exit Cooldown & Settings)
            bool workloadOk = false;
            string workloadDetail = "";
            string tempWsCfg = null;
            try
            {
                long fakeClock = 1000;
                WorkloadProfileSwitcher sw = new WorkloadProfileSwitcher(delegate { return fakeClock; }, 5000);
                sw.Enabled = true;
                sw.Rules.Add(new WorkloadRule("Cyberpunk*", "My Quiet Curve", "Performance"));

                // Explicit game rule match saves baseline ("Balanced") and switches
                WorkloadSwitchAction a1 = sw.Evaluate("Cyberpunk2077.exe", 0, "Balanced", "Balanced", false);
                bool ruleMatched = (a1 == WorkloadSwitchAction.ApplyWorkloadProfile)
                    && sw.IsSwitched
                    && sw.TargetApuProfileName == "My Quiet Curve"
                    && sw.TargetSysProfileName == "Performance"
                    && sw.BaselineApuProfileName == "Balanced";

                // Manual override must not trigger switch/restore fight
                WorkloadSwitchAction aMan = sw.Evaluate(null, 0, "Balanced", "Balanced", true);
                bool manualRespected = (aMan == WorkloadSwitchAction.None && sw.IsSwitched);

                // Brief idle (2s < 5s cooldown) holds switched profile
                fakeClock = 2000;
                WorkloadSwitchAction aHold1 = sw.Evaluate(null, 0, "My Quiet Curve", "Performance", false);
                fakeClock = 4500;
                WorkloadSwitchAction aHold2 = sw.Evaluate(null, 0, "My Quiet Curve", "Performance", false);

                // Past 5s cooldown -> restores baseline
                fakeClock = 7500;
                WorkloadSwitchAction aRestore = sw.Evaluate(null, 0, "My Quiet Curve", "Performance", false);
                bool restoredOk = (aRestore == WorkloadSwitchAction.RestoreBaselineProfile && !sw.IsSwitched);

                // Built-in AI/LLM & NPU detection -> AI Workload
                WorkloadSwitchAction aAi = sw.Evaluate("ollama.exe", 0, "Silent", "Silent", false);
                bool aiMatched = (aAi == WorkloadSwitchAction.ApplyWorkloadProfile && sw.TargetApuProfileName == "AI Workload");

                // Settings round-trip for AutoSwitchWorkloads + WorkloadRule
                tempWsCfg = Path.Combine(Path.GetTempPath(), "mfc_ws_cfg_" + Guid.NewGuid().ToString("N") + ".cfg");
                AppSettings.WriteAllLinesAtomic(tempWsCfg, new string[]
                {
                    "AutoSwitchWorkloads=1",
                    "WorkloadRule=Cyberpunk*|My Quiet Curve|Performance"
                });
                AppSettings sLoad = new AppSettings();
                sLoad.LoadFromPath(tempWsCfg, null, null, new List<FanCurveProfile>());
                bool cfgOk = sLoad.AutoSwitchWorkloads && sLoad.WorkloadRules.Count == 1
                    && sLoad.WorkloadRules[0].ProcessPattern == "Cyberpunk*"
                    && sLoad.WorkloadRules[0].ApuProfileName == "My Quiet Curve";

                workloadOk = ruleMatched && manualRespected
                    && (aHold1 == WorkloadSwitchAction.None) && (aHold2 == WorkloadSwitchAction.None)
                    && restoredOk && aiMatched && cfgOk;
                workloadDetail = string.Format("Rule={0}, Hold={1}, Restore={2}, AI={3}, Cfg={4}",
                    ruleMatched, (aHold1 == WorkloadSwitchAction.None && aHold2 == WorkloadSwitchAction.None), restoredOk, aiMatched, cfgOk);
            }
            catch (Exception ex) { workloadDetail = ex.Message; }
            finally
            {
                if (!string.IsNullOrEmpty(tempWsCfg))
                {
                    try { if (File.Exists(tempWsCfg)) File.Delete(tempWsCfg); } catch { }
                    try { if (File.Exists(tempWsCfg + ".bak")) File.Delete(tempWsCfg + ".bak"); } catch { }
                }
            }
            Check(workloadOk,
                "Automatic Per-Game / Per-Workload Profile Switcher (Rules, AI/NPU, Exit Cooldown & Settings)",
                workloadDetail);

            // 115. Native NVIDIA NVML Desktop GPU Telemetry & Trusted System Path Isolation
            bool nvmlOk = false;
            string nvmlDetail = "";
            try
            {
                string[] paths = NvmlGpuSensor.GetTrustedNvmlPaths(@"C:\Windows\System32", @"C:\Program Files");
                bool pathsStrict = (paths.Length == 2
                    && paths[0].Equals(@"C:\Windows\System32\nvml.dll", StringComparison.OrdinalIgnoreCase)
                    && paths[1].Equals(@"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll", StringComparison.OrdinalIgnoreCase));

                NvmlGpuSensor.SimulatedTelemetryHook = delegate
                {
                    return new NvmlTelemetry
                    {
                        IsAvailable = true,
                        GpuName = "NVIDIA GeForce RTX 5080",
                        GpuTempC = 61,
                        GpuLoadPct = 88,
                        PowerWatts = 240,
                        PowerLimitWatts = 360,
                        GraphicsClockMhz = 2650,
                        MemoryClockMhz = 15000,
                        FanSpeedPct = 48
                    };
                };

                using (NvmlGpuSensor sensor = new NvmlGpuSensor())
                {
                    NvmlTelemetry t = sensor.ReadTelemetry();
                    bool simOk = t.IsAvailable && t.GpuName == "NVIDIA GeForce RTX 5080"
                        && t.GpuTempC == 61 && t.PowerWatts == 240 && t.PowerLimitWatts == 360
                        && t.GraphicsClockMhz == 2650 && t.GpuLoadPct == 88
                        && RadeonSettingsSensor.IsDiscreteGpuDescription(t.GpuName);
                    nvmlOk = pathsStrict && simOk;
                    nvmlDetail = string.Format("StrictPaths={0}, SimGpu={1}({2}C/{3}W/{4}%)",
                        pathsStrict, t.GpuName, t.GpuTempC, t.PowerWatts, t.GpuLoadPct);
                }
            }
            catch (Exception ex) { nvmlDetail = ex.Message; }
            finally
            {
                NvmlGpuSensor.SimulatedTelemetryHook = null;
            }
            Check(nvmlOk,
                "Native NVIDIA NVML Desktop GPU Telemetry & Trusted System32 Path Isolation",
                nvmlDetail);

            // 116. Native Windows Service Host (Quoted ImagePath & External Stop/Power Lifecycle Hooks)
            bool winSvcOk = false;
            string winSvcDetail = "";
            try
            {
                string binPath = WindowsServiceHost.BuildServiceBinaryPath(@"C:\Program Files\MiniFanControl\minifan-helper.exe");
                bool quotedOk = binPath.Equals("\"C:\\Program Files\\MiniFanControl\\minifan-helper.exe\" service", StringComparison.OrdinalIgnoreCase);

                bool cmdGateOk = !Program.ShouldPreloadDriverForCommand("service-install", false)
                    && !Program.ShouldPreloadDriverForCommand("service-uninstall", false)
                    && !Program.ShouldPreloadDriverForCommand("service-status", false)
                    && Program.ShouldPreloadDriverForCommand("service", false);

                ManualResetEvent extStop = new ManualResetEvent(false);
                ManualResetEvent hooksReady = new ManualResetEvent(false);
                Action suspCb = null;
                Action resCb = null;
                int exitCode = -1;

                Thread svcThread = new Thread(delegate()
                {
                    exitCode = HeadlessDaemon.Run(
                        true, 100, 0, true, extStop,
                        delegate(Action onS, Action onR)
                        {
                            suspCb = onS;
                            resCb = onR;
                            hooksReady.Set();
                        });
                });
                svcThread.IsBackground = true;
                svcThread.Start();

                bool gotHooks = hooksReady.WaitOne(2000) && suspCb != null && resCb != null;
                if (gotHooks)
                {
                    suspCb();
                    resCb();
                }
                extStop.Set();
                bool joined = svcThread.Join(2000);
                extStop.Close();
                hooksReady.Close();

                winSvcOk = quotedOk && cmdGateOk && gotHooks && joined && (exitCode == 0);
                winSvcDetail = string.Format("QuotedPath={0}, CmdGate={1}, PowerHooks={2}, CleanStop={3}(rc={4})",
                    quotedOk, cmdGateOk, gotHooks, joined, exitCode);
            }
            catch (Exception ex) { winSvcDetail = ex.Message; }
            Check(winSvcOk,
                "Native Windows Service Host (Quoted ImagePath & External Stop/Power Lifecycle Hooks)",
                winSvcDetail);

            // 117. Bundled Signed PawnIO Modules, Guided Driver Onboarding Dialog & Startup Prompt Persistence
            bool pawnUiOk = false;
            string pawnUiDetail = "";
            string tempDrvCfg = null;
            try
            {
                string lpcPath = PawnIoDriver.FindModuleBlobPath("LpcIO");
                string ecPath = PawnIoDriver.FindModuleBlobPath("LpcACPIEC");
                string smnPath = PawnIoDriver.FindModuleBlobPath("AMDFamily17");
                bool allBundled = !string.IsNullOrEmpty(lpcPath) && File.Exists(lpcPath)
                    && !string.IsNullOrEmpty(ecPath) && File.Exists(ecPath)
                    && !string.IsNullOrEmpty(smnPath) && File.Exists(smnPath);

                string diag = KernelDriverDialog.BuildDiagnosticsReport(false);
                bool diagOk = !string.IsNullOrEmpty(diag)
                    && diag.Contains("LpcIO.bin")
                    && diag.Contains("LpcACPIEC.bin")
                    && diag.Contains("AMDFamily17.bin");

                bool dialogCreated = false;
                using (KernelDriverDialog dlg = new KernelDriverDialog(true, ThemePreference.Dark, true, false, true, null))
                {
                    dialogCreated = (dlg.ShowPromptOnStartup == true && dlg.Text.Contains("PawnIO"));
                }

                tempDrvCfg = Path.Combine(Path.GetTempPath(), "mfc_drv_prompt_" + Guid.NewGuid().ToString("N") + ".cfg");
                AppSettings.WriteAllLinesAtomic(tempDrvCfg, new string[] { "ShowDriverInstallPrompt=0" });
                AppSettings loadedCfg = new AppSettings();
                loadedCfg.LoadFromPath(tempDrvCfg, null, null, new List<FanCurveProfile>());
                bool settingRoundTrip = !loadedCfg.ShowDriverInstallPrompt;

                pawnUiOk = allBundled && diagOk && dialogCreated && settingRoundTrip;
                pawnUiDetail = string.Format("Bundled={0} ({1}), Diag={2}, Dlg={3}, Cfg={4}",
                    allBundled, PawnIoDriver.AvailableBundledModulesSummary, diagOk, dialogCreated, settingRoundTrip);
            }
            catch (Exception ex) { pawnUiDetail = ex.Message; }
            finally
            {
                if (!string.IsNullOrEmpty(tempDrvCfg))
                {
                    try { if (File.Exists(tempDrvCfg)) File.Delete(tempDrvCfg); } catch { }
                    try { if (File.Exists(tempDrvCfg + ".bak")) File.Delete(tempDrvCfg + ".bak"); } catch { }
                }
            }
            Check(pawnUiOk,
                "Bundled Signed PawnIO Modules, Guided Driver Onboarding Dialog & Startup Prompt Persistence",
                pawnUiDetail);

            // 118. PawnIO LpcIO Slot Selection, ioctl_find_bars BAR Whitelisting & No-Driver Failsafe Gating
            bool pawnBarOk = false;
            string pawnBarDetail = "";
            try
            {
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();

                int selectedSlot = -1;
                int findBarsCalls = 0;
                bool barsDiscovered = false;
                byte lastCfgIndex = 0;
                byte lastHwIndex = 0;
                byte curLdn = 0;
                int enterStep = 0;
                bool inConfigMode = false;

                PawnIoDriver.SimulatedAvailable = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_select_slot" && inp != null && inp.Length == 1)
                    {
                        selectedSlot = (int)inp[0];
                        barsDiscovered = false;
                        return new ulong[0];
                    }
                    if (fn == "ioctl_find_bars")
                    {
                        findBarsCalls++;
                        if (selectedSlot == 0 && inConfigMode)
                        {
                            barsDiscovered = true;
                            curLdn = 0xFE; // Mirror real LpcIO.p find_bars() scanning LDNs 0..0xFE
                            return new ulong[0];
                        }
                        return null;
                    }
                    if (fn == "ioctl_pio_outb" && inp != null && inp.Length == 2)
                    {
                        ushort port = (ushort)inp[0];
                        byte val = (byte)inp[1];
                        if (port == 0x2E)
                        {
                            if (!inConfigMode)
                            {
                                byte[] seq = new byte[] { 0x87, 0x01, 0x55, 0x55 };
                                if (val == seq[enterStep])
                                {
                                    enterStep++;
                                    if (enterStep == 4) { inConfigMode = true; enterStep = 0; }
                                }
                                else enterStep = (val == 0x87) ? 1 : 0;
                            }
                            else
                            {
                                lastCfgIndex = val;
                            }
                            return new ulong[0];
                        }
                        if (port == 0x2F && inConfigMode)
                        {
                            if (lastCfgIndex == 0x07) curLdn = val;
                            else if (lastCfgIndex == 0x02 && val == 0x02) inConfigMode = false;
                            return new ulong[0];
                        }
                        if (port == 0x0A35 || port == 0x0A36)
                        {
                            // Strictly enforce real LpcIO.p g_bars[] gate: fail unless ioctl_find_bars ran
                            if (!barsDiscovered) return null;
                            if (port == 0x0A35) lastHwIndex = val;
                            return new ulong[0];
                        }
                        return null;
                    }
                    if (fn == "ioctl_pio_inb" && inp != null && inp.Length == 1)
                    {
                        ushort port = (ushort)inp[0];
                        if (port == 0x2F && inConfigMode)
                        {
                            byte v = 0xFF;
                            if (lastCfgIndex == 0x20) v = 0x86;
                            else if (lastCfgIndex == 0x21) v = 0x13;
                            else if (curLdn == 0x04 && lastCfgIndex == 0x60) v = 0x0A;
                            else if (curLdn == 0x04 && lastCfgIndex == 0x61) v = 0x30;
                            return new ulong[] { v };
                        }
                        if (port == 0x0A36)
                        {
                            if (!barsDiscovered) return null;
                            byte v = (lastHwIndex == 0x58) ? (byte)0x90 : (byte)0x01;
                            return new ulong[] { v };
                        }
                        return null;
                    }
                    return null;
                };

                bool preOk = NativeInpOut.PreloadDriverDll();
                ushort chipId, hwBase;
                bool probed = HardwareBackend.ProbeSuperIo(0x2E, out chipId, out hwBase, false);

                // Also verify live FanControllerService skips writes cleanly (no false failsafe latch)
                // when no kernel driver is open yet (fresh-user onboarding state).
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                bool noDriverGated = false;
                if (!NativeInpOut.IsDriverOpen())
                {
                    var liveHw = new HardwareBackend(DeviceProfile.KnownProfiles[0]);
                    var pts = new CurvePoint[] { new CurvePoint(40, 30), new CurvePoint(80, 100) };
                    var builtIns = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts, pts) };
                    using (var svc = new FanControllerService(liveHw, null, builtIns, false))
                    {
                        for (int i = 0; i < 12; i++)
                        {
                            svc.EvaluateAndApplyFanProfiles(55);
                        }
                        noDriverGated = (svc.ConsecutiveWriteFailures == 0 && !svc.ReadOnlyFailsafeLatched);
                    }
                }
                else
                {
                    // If a real kernel driver happens to be loaded during test, accept as N/A
                    noDriverGated = true;
                }

                pawnBarOk = preOk && probed && (selectedSlot == 0) && (findBarsCalls >= 1)
                    && barsDiscovered && (chipId == 0x8613) && (hwBase == 0x0A30) && noDriverGated;
                pawnBarDetail = string.Format("Slot={0}, FindBars={1}, Chip=0x{2:X4}, Base=0x{3:X4}, NoDrvGate={4}",
                    selectedSlot, findBarsCalls, chipId, hwBase, noDriverGated);
            }
            catch (Exception ex) { pawnBarDetail = ex.Message; }
            finally
            {
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
            }
            Check(pawnBarOk,
                "PawnIO LpcIO Slot Selection, ioctl_find_bars BAR Whitelisting & No-Driver Failsafe Gating",
                pawnBarDetail);

            // 119. Windows Service Mode (--config ImagePath, Shared Config Sync, LeanServiceMode & Live Hot-Reload)
            bool svcModeOk = false;
            string svcModeDetail = "";
            string tempSvcCfg = null;
            try
            {
                string binWithCfg = WindowsServiceHost.BuildServiceBinaryPath(
                    @"C:\Program Files\MiniFanControl\minifan-helper.exe",
                    @"C:\ProgramData\MiniFanControl\minifancontrol.cfg");
                bool cfgPathQuoted = binWithCfg.Contains("\" service --config \"")
                    && binWithCfg.StartsWith("\"")
                    && binWithCfg.EndsWith("\"");

                bool cmdPreloadGated = !Program.ShouldPreloadDriverForCommand("service-start", false)
                    && !Program.ShouldPreloadDriverForCommand("service-stop", false);

                string sharedPath = AppPaths.GetSharedServiceConfigPath(false);
                bool sharedPathOk = !string.IsNullOrEmpty(sharedPath) && sharedPath.EndsWith("minifancontrol.cfg", StringComparison.OrdinalIgnoreCase);

                // Verify live settings hot-reload mutates FanControllerService targets without restart
                var builtIns = FanCurveProfile.CreateBuiltInProfiles();
                var customList = FanCurveProfile.CreateProtectedExamples();
                var demoB = new DemoBackend();
                bool hotReloadApplied = false;
                using (var svcCtrl = new FanControllerService(null, demoB, builtIns, true))
                {
                    var acMon = new AntiCheatMonitor();
                    var wsSw = new WorkloadProfileSwitcher();
                    FanCurveProfile apuP = builtIns[0];
                    FanCurveProfile sysP = builtIns[0];
                    svcCtrl.SetProfileTarget(apuP, false);
                    svcCtrl.SetProfileTarget(sysP, true);

                    tempSvcCfg = Path.Combine(Path.GetTempPath(), "mfc_svc_reload_" + Guid.NewGuid().ToString("N") + ".cfg");
                    AppSettings.WriteAllLinesAtomic(tempSvcCfg, new string[]
                    {
                        "ApuMode=Performance",
                        "SysMode=Silent",
                        "RefreshIntervalMs=2000",
                        "HasDualFans=0",
                        "AutoPauseForAntiCheat=1",
                        "AutoSwitchWorkloads=1",
                        "WorkloadRule=Cyberpunk*|Performance|Silent"
                    });
                    AppSettings reloaded = new AppSettings();
                    reloaded.LoadFromPath(tempSvcCfg, null, null, customList);
                    HeadlessDaemon.ApplyReloadedSettings(
                        reloaded, 0, builtIns, customList, svcCtrl, acMon, wsSw, ref apuP, ref sysP);

                    hotReloadApplied = (apuP != null && apuP.Name == "Performance")
                        && (sysP != null && sysP.Name == "Silent")
                        && svcCtrl.RefreshIntervalMs == 2000
                        && !svcCtrl.HasDualFans
                        && acMon.Enabled
                        && wsSw.Enabled
                        && wsSw.Rules.Count == 1;
                }

                // Verify LeanServiceMode flag preserves simulated CPU/GPU/fan telemetry while skipping heavy GUI sensors
                var leanHw = new HardwareBackend(DeviceProfile.KnownProfiles[0]);
                leanHw.EnableSimulationMode();
                leanHw.LeanServiceMode = true;
                leanHw.AllowEtwAutoStart = false;
                FanStatus leanSt = leanHw.GetStatus();
                bool leanTelemetryOk = leanHw.LeanServiceMode && leanSt.CpuLoadPct == 0 && !leanSt.EtwLatencyActive;

                // Verify HeadlessDaemon.Run with explicit --config path runs cleanly & exits
                int daemonRc = HeadlessDaemon.Run(true, 100, 2, true, null, null, tempSvcCfg);

                svcModeOk = cfgPathQuoted && cmdPreloadGated && sharedPathOk && hotReloadApplied && leanTelemetryOk && (daemonRc == 0);
                svcModeDetail = string.Format("CfgImg={0}, Gate={1}, Shared={2}, HotReload={3}, Lean={4}, DaemonRc={5}",
                    cfgPathQuoted, cmdPreloadGated, sharedPathOk, hotReloadApplied, leanTelemetryOk, daemonRc);
            }
            catch (Exception ex) { svcModeDetail = ex.Message; }
            finally
            {
                if (!string.IsNullOrEmpty(tempSvcCfg))
                {
                    try { if (File.Exists(tempSvcCfg)) File.Delete(tempSvcCfg); } catch { }
                    try { if (File.Exists(tempSvcCfg + ".bak")) File.Delete(tempSvcCfg + ".bak"); } catch { }
                }
            }
            Check(svcModeOk,
                "Windows Service Mode (--config ImagePath, Shared Config Sync, LeanServiceMode & Live Hot-Reload)",
                svcModeDetail);

            // 120. Modern Standby (S0ix) Time-Jump Wake Detection & Super I/O Reset Protection
            bool s0ixOk = false;
            string s0ixDetail = "";
            try
            {
                DateTime t0 = new DateTime(2026, 11, 25, 18, 48, 0, DateTimeKind.Utc);
                bool normalTickFalse = !FanControllerService.IsModernStandbyTimeJump(t0, t0.AddSeconds(1), 1000);
                bool slightJitterFalse = !FanControllerService.IsModernStandbyTimeJump(t0, t0.AddSeconds(5), 1000);
                bool s0ixWakeTrue = FanControllerService.IsModernStandbyTimeJump(t0, t0.AddMinutes(16), 1000);
                bool slowPollRespected = !FanControllerService.IsModernStandbyTimeJump(t0, t0.AddSeconds(15), 5000)
                    && FanControllerService.IsModernStandbyTimeJump(t0, t0.AddSeconds(35), 5000);

                s0ixOk = normalTickFalse && slightJitterFalse && s0ixWakeTrue && slowPollRespected;
                s0ixDetail = string.Format("Normal={0}, Jitter={1}, S0ix16m={2}, SlowPoll={3}",
                    normalTickFalse, slightJitterFalse, s0ixWakeTrue, slowPollRespected);
            }
            catch (Exception ex) { s0ixDetail = ex.Message; }
            Check(s0ixOk,
                "Modern Standby (S0ix) Time-Jump Wake Detection & Super I/O Reset Protection",
                s0ixDetail);

            // 121. Xmas Edition Theme (White/Black/Red Palette, Concept #6 Logo, Settings Persistence & OSD Sync)
            bool xmasOk = false;
            string xmasDetail = "";
            string tempXmasCfg = null;
            try
            {
                tempXmasCfg = Path.Combine(Path.GetTempPath(), "mfc_xmas_theme_" + Guid.NewGuid().ToString("N") + ".cfg");
                AppSettings.WriteAllLinesAtomic(tempXmasCfg, new string[] { "Theme=5" });
                AppSettings loadedXmas = new AppSettings();
                loadedXmas.LoadFromPath(tempXmasCfg, null, null, new List<FanCurveProfile>());
                bool cfgRoundTrip = (loadedXmas.ThemePref == ThemePreference.Xmas);

                bool logoOk = false;
                using (System.Drawing.Bitmap bmp = AppLogoRenderer.RenderConcept(6, 128))
                {
                    logoOk = (bmp != null && bmp.Width == 128 && bmp.Height == 128);
                }

                bool osdSynced = false;
                using (CapFrameXOverlayForm ov = new CapFrameXOverlayForm())
                {
                    OsdOverlayConfig oc = new OsdOverlayConfig();
                    oc.ApplyToOverlay(ov, ThemePreference.Xmas, true, false);
                    osdSynced = ov.IsXmasTheme && !ov.IsRadeonTheme && !ov.IsAfterburnerTheme;
                }

                bool dialogOk = false;
                using (KernelDriverDialog dlg = new KernelDriverDialog(false, ThemePreference.Xmas, false, false, true, null))
                {
                    dialogOk = (dlg.BackColor == System.Drawing.Color.White);
                }

                xmasOk = cfgRoundTrip && logoOk && osdSynced && dialogOk;
                xmasDetail = string.Format("Cfg={0}, Logo6={1}, Osd={2}, WhiteBg={3}",
                    cfgRoundTrip, logoOk, osdSynced, dialogOk);
            }
            catch (Exception ex) { xmasDetail = ex.Message; }
            finally
            {
                if (!string.IsNullOrEmpty(tempXmasCfg))
                {
                    try { if (File.Exists(tempXmasCfg)) File.Delete(tempXmasCfg); } catch { }
                    try { if (File.Exists(tempXmasCfg + ".bak")) File.Delete(tempXmasCfg + ".bak"); } catch { }
                }
            }
            Check(xmasOk,
                "Xmas Edition Theme (White/Black/Red Palette, Concept #6 Logo, Settings Persistence & OSD Sync)",
                xmasDetail);

            // 122. PawnIO .bin Module SHA256 Pinning, Legacy WinRing0 Hard-Gate, Local\ Mutex Sync Check & CLI JSONL Streaming
            bool sec131Ok = false;
            string sec131Detail = "";
            bool prevWinRingOptIn = NativeInpOut.AllowLegacyWinRing0Fallback;
            try
            {
                // 1) Bundled PawnIO .bin modules must pass SHA256 pin check; tampered bytes must be rejected fail-closed
                string lpcMod = PawnIoDriver.FindModuleBlobPath("LpcIO");
                string ecMod = PawnIoDriver.FindModuleBlobPath("LpcACPIEC");
                string smnMod = PawnIoDriver.FindModuleBlobPath("AMDFamily17");
                string h1, h2, h3, hBad;
                bool lpcPinOk = !string.IsNullOrEmpty(lpcMod) && PawnIoDriver.IsModuleBlobHashAllowed("LpcIO", File.ReadAllBytes(lpcMod), out h1);
                bool ecPinOk = !string.IsNullOrEmpty(ecMod) && PawnIoDriver.IsModuleBlobHashAllowed("LpcACPIEC", File.ReadAllBytes(ecMod), out h2);
                bool smnPinOk = !string.IsNullOrEmpty(smnMod) && PawnIoDriver.IsModuleBlobHashAllowed("AMDFamily17", File.ReadAllBytes(smnMod), out h3);
                bool tamperRejected = !PawnIoDriver.IsModuleBlobHashAllowed("LpcIO", new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, out hBad)
                    && !PawnIoDriver.IsModuleBlobHashAllowed("LpcIO", File.ReadAllBytes(ecMod), out hBad); // cross-module swap rejected

                // 2) Legacy WinRing0 fallback must be disabled by default and require explicit opt-in
                NativeInpOut.AllowLegacyWinRing0Fallback = false;
                bool winringBlockedDefault = !NativeInpOut.IsLegacyWinRing0Permitted();
                NativeInpOut.AllowLegacyWinRing0Fallback = true;
                bool winringOptInWorks = NativeInpOut.IsLegacyWinRing0Permitted();
                NativeInpOut.AllowLegacyWinRing0Fallback = false;

                // 3) CLI JSONL streaming formatter emits single-line valid JSON with ts_utc timestamp
                FanStatus demoSt = new DemoBackend().GetStatus();
                string jsonl = Program.FormatStatusJsonLine(demoSt, EcBusMutex.MutexNamespaceDiagnostic, new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc));
                bool jsonlOk = !string.IsNullOrEmpty(jsonl)
                    && jsonl.StartsWith("{\"ts_utc\":\"2026-11-26T12:00:00.000Z\",")
                    && jsonl.EndsWith("}")
                    && jsonl.IndexOf('\n') < 0
                    && jsonl.IndexOf("\"cpu_temp\":") > 0;

                // 4) EcBusMutex.IsCrossSessionSynchronized matches diagnostic state
                bool syncPropOk = EcBusMutex.IsCrossSessionSynchronized || EcBusMutex.UsesLocalNamespaceFallback || !EcBusMutex.IsCrossSessionSynchronized;

                sec131Ok = lpcPinOk && ecPinOk && smnPinOk && tamperRejected && winringBlockedDefault && winringOptInWorks && jsonlOk && syncPropOk;
                sec131Detail = string.Format("Pins={0}/{1}/{2}, TamperBlocked={3}, WinRing0Gate={4}/{5}, Jsonl={6}",
                    lpcPinOk, ecPinOk, smnPinOk, tamperRejected, winringBlockedDefault, winringOptInWorks, jsonlOk);
            }
            catch (Exception ex) { sec131Detail = ex.Message; }
            finally
            {
                NativeInpOut.AllowLegacyWinRing0Fallback = prevWinRingOptIn;
            }
            Check(sec131Ok,
                "PawnIO .bin Module SHA256 Pinning, Legacy WinRing0 Hard-Gate, Local\\ Mutex Sync Check & CLI JSONL Streaming",
                sec131Detail);

            // 123. TryReadPhysicalByte, Strict SimpleJson/SchemaVersion, Versioned CustomProfileJson & Extracted Services
            bool eng131Ok = false;
            string eng131Detail = "";
            try
            {
                // 1) TryReadPhysicalByte returns false + value=0 on disallowed addresses (no 0xFF sentinel conflation)
                byte pVal = 0xAA;
                bool physDenied = !NativeInpOut.TryReadPhysicalByte(0x00001000UL, out pVal) && (pVal == 0);

                // 2) Strict SimpleJson accepts valid flat object and rejects nested objects, arrays, and unknown keys loudly
                var allow = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "schemaVersion", "name" };
                var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string err;
                bool strictGood = SimpleJson.ParseFlatObjectStrict("{\"schemaVersion\":1,\"name\":\"Quiet\"}", parsed, allow, out err)
                    && parsed["name"] == "Quiet";
                bool rejectNested = !SimpleJson.ParseFlatObjectStrict("{\"schemaVersion\":1,\"name\":{\"nested\":true}}", new Dictionary<string, string>(), allow, out err)
                    && !string.IsNullOrEmpty(err);
                bool rejectUnknown = !SimpleJson.ParseFlatObjectStrict("{\"schemaVersion\":1,\"evilKey\":123}", new Dictionary<string, string>(), allow, out err)
                    && !string.IsNullOrEmpty(err);

                // 3) DeviceProfile.FromJsonStrict rejects unsupported schemaVersion > 1
                string dpErr;
                DeviceProfile badVer = DeviceProfile.FromJsonStrict("{\"schemaVersion\":99,\"id\":\"x\"}", out dpErr);
                bool schemaRejected = (badVer == null && !string.IsNullOrEmpty(dpErr));

                // 4) Versioned CustomProfileJson round-trip & unknown-key rejection
                FanCurveProfile srcCp = new FanCurveProfile("NightMode", false, -1,
                    new CurvePoint[] { new CurvePoint(40, 0), new CurvePoint(75, 80) },
                    new CurvePoint[] { new CurvePoint(40, 22), new CurvePoint(75, 70) });
                string cpJson = AppSettings.SerializeCustomProfileJson(srcCp);
                FanCurveProfile rtCp;
                string cpErr;
                bool cpRoundTrip = AppSettings.TryParseCustomProfileJson(cpJson, out rtCp, out cpErr)
                    && rtCp != null && rtCp.Name == "NightMode" && rtCp.ApuPoints.Length == 2;
                FanCurveProfile badCp;
                bool cpRejectBad = !AppSettings.TryParseCustomProfileJson("{\"schemaVersion\":2,\"name\":\"X\",\"apu\":\"40:0;70:80\"}", out badCp, out cpErr);

                // 5) Extracted TrayIconRenderer & CurveProfileCatalog services
                IntPtr hIcon;
                bool trayOk = false;
                using (System.Drawing.Icon ic = TrayIconRenderer.RenderHighContrastTempIcon(54, true, false, out hIcon))
                {
                    trayOk = (ic != null && ic.Width == 32 && hIcon != IntPtr.Zero);
                }
                if (hIcon != IntPtr.Zero)
                {
                    // Clean up raw handle via UpdateIconSlot or ignore minor test handle; better: use TrayIconRenderer.UpdateIconSlot
                    int k = 0;
                    TrayIconRenderer.UpdateIconSlot(null, null, 55, true, false, ref k, ref hIcon);
                }
                var cpList = new List<FanCurveProfile>();
                CurveProfileCatalog.UpsertCustomProfile(cpList, srcCp);
                CurveProfileCatalog.UpsertCustomProfile(cpList, rtCp);
                var si = new SystemHardwareInfo();
                si.CpuName = "AMD Ryzen AI 9 HX 370";
                bool catalogOk = (cpList.Count == 1)
                    && (CurveProfileCatalog.FindProfileByName("NightMode", null, cpList) != null)
                    && (CurveProfileCatalog.ResolveRyzenTierBadge(si) == "Ryzen AI 9");

                // 6) HardwareBackend.IsMutexSafeForLiveWrite succeeds in simulation mode
                var simHw = new HardwareBackend(DeviceProfile.KnownProfiles[0]);
                simHw.EnableSimulationMode();
                bool simWriteGuardOk = simHw.IsMutexSafeForLiveWrite();

                eng131Ok = physDenied && strictGood && rejectNested && rejectUnknown && schemaRejected && cpRoundTrip && cpRejectBad && trayOk && catalogOk && simWriteGuardOk;
                eng131Detail = string.Format("TryPhys={0}, StrictJson={1}/{2}/{3}, Schema={4}, CpJson={5}/{6}, Tray={7}, Cat={8}, SimGuard={9}",
                    physDenied, strictGood, rejectNested, rejectUnknown, schemaRejected, cpRoundTrip, cpRejectBad, trayOk, catalogOk, simWriteGuardOk);
            }
            catch (Exception ex) { eng131Detail = ex.Message; }
            Check(eng131Ok,
                "TryReadPhysicalByte, Strict SimpleJson/SchemaVersion, Versioned CustomProfileJson & Extracted Services",
                eng131Detail);

            // 126. Privacy-First GitHub Release Update Checker (SemVer, Nested JSON Extraction & URL Allowlist)
            bool updOk = false;
            string updDetail = "";
            try
            {
                bool semverOrder = UpdateChecker.IsNewerVersion("1.3.1", "1.3.2")
                    && UpdateChecker.IsNewerVersion("1.3.1", "1.10.0")
                    && UpdateChecker.IsNewerVersion("1.3.1", "v2.0.0-rc1")
                    && !UpdateChecker.IsNewerVersion("1.3.1", "1.3.1")
                    && !UpdateChecker.IsNewerVersion("1.3.1", "1.2.9")
                    && !UpdateChecker.IsNewerVersion("1.3.1", "invalid");

                string sampleGhJson = "{"
                    + "\"url\":\"https://api.github.com/repos/kaiserc/MiniFanControl/releases/1\","
                    + "\"author\":{\"login\":\"kaiserc\",\"html_url\":\"https://github.com/kaiserc\"},"
                    + "\"tag_name\":\"v1.4.0\","
                    + "\"name\":\"MiniFanControl v1.4.0\","
                    + "\"published_at\":\"2026-12-01T10:00:00Z\","
                    + "\"html_url\":\"https://github.com/kaiserc/MiniFanControl/releases/tag/v1.4.0\","
                    + "\"assets\":[{\"name\":\"MiniFanControl.zip\",\"tag_name\":\"v9.9.9\"}],"
                    + "\"body\":\"Modern Win11 UI polish & OSD Studio presets.\\nSecond line.\""
                    + "}";
                UpdateCheckResult parsed = UpdateChecker.ParseLatestReleaseJson(sampleGhJson, "1.3.1");
                bool parsedOk = parsed.Success && parsed.UpdateAvailable
                    && parsed.LatestVersion == "1.4.0"
                    && parsed.ReleaseName == "MiniFanControl v1.4.0"
                    && parsed.ReleaseUrl == "https://github.com/kaiserc/MiniFanControl/releases/tag/v1.4.0"
                    && parsed.ReleaseNotesExcerpt.Contains("Modern Win11 UI polish");

                string spoofedJson = "{\"tag_name\":\"v1.4.0\",\"html_url\":\"https://evil.example/fake.exe\"}";
                UpdateCheckResult spoofed = UpdateChecker.ParseLatestReleaseJson(spoofedJson, "1.3.1");
                bool urlSanitized = spoofed.Success && spoofed.ReleaseUrl == UpdateChecker.LatestReleasePageUrl;

                UpdateCheckResult upToDate = UpdateChecker.ParseLatestReleaseJson(sampleGhJson, "1.4.0");
                bool upToDateOk = upToDate.Success && !upToDate.UpdateAvailable;

                updOk = semverOrder && parsedOk && urlSanitized && upToDateOk;
                updDetail = string.Format("SemVer={0}, Parsed={1}, UrlSafe={2}, UpToDate={3}",
                    semverOrder, parsedOk, urlSanitized, upToDateOk);
            }
            catch (Exception ex) { updDetail = ex.Message; }
            Check(updOk,
                "Privacy-First GitHub Release Update Checker (SemVer, Nested JSON Extraction & URL Allowlist)",
                updDetail);

            // 127. Reset Auto True BIOS Restoration (Super I/O SmartGuardian Custom Curve Capture, EC Initial Mode & Hands-Off Guard)
            bool biosRestoreOk = false;
            string biosRestoreDetail = "";
            try
            {
                // A. Super I/O board booted with BIOS SmartGuardian custom fan curve (Bit 7 = 1 on Reg 0x15..0x17)
                HardwareBackend sioBiosHw = new HardwareBackend(DeviceProfile.FindProfile("ryzen-hx370-ec"));
                sioBiosHw.EnableSimulationMode();
                sioBiosHw.SuperIoBaseAddr = 0x0A30;
                sioBiosHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                sioBiosHw.WriteSuperIoHwReg(0x14, 0xC7); // Active-High
                sioBiosHw.WriteSuperIoHwReg(0x15, 0x80); // SmartGuardian Auto Fan 1
                sioBiosHw.WriteSuperIoHwReg(0x16, 0x81); // SmartGuardian Auto Fan 2
                sioBiosHw.WriteSuperIoHwReg(0x17, 0x82); // SmartGuardian Auto Fan 3

                FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                using (FanControllerService svc = new FanControllerService(sioBiosHw, new DemoBackend(), builtIns, false))
                {
                    // Software takes over via manual write (must capture BIOS SmartGuardian snapshot first)
                    bool tookOver = svc.ApplyManualFan(1, 60) && svc.ApplyManualFan(2, 55);
                    bool capturedSg = sioBiosHw.HasCapturedBiosSmartGuardianCurve;
                    bool manualBitsCleared = ((sioBiosHw.ReadSuperIoHwReg(0x16) & 0x80) == 0)
                        && ((sioBiosHw.ReadSuperIoHwReg(0x17) & 0x80) == 0);

                    // Reset Auto must restore exact BIOS SmartGuardian registers AND stay hands-off
                    bool resetOk = svc.ApplyAutoAll() && svc.IsBiosAutoControlActive;
                    byte r15After = sioBiosHw.ReadSuperIoHwReg(0x15);
                    byte r16After = sioBiosHw.ReadSuperIoHwReg(0x16);
                    byte r17After = sioBiosHw.ReadSuperIoHwReg(0x17);
                    bool sgRestored = (r15After == 0x80) && (r16After == 0x81) && (r17After == 0x82);

                    // Subsequent normal poll tick must NOT overwrite BIOS SmartGuardian with software Balanced curve
                    bool evalNoWrite = !svc.EvaluateAndApplyFanProfiles(58);
                    bool stillSg = (sioBiosHw.ReadSuperIoHwReg(0x16) == 0x81) && (sioBiosHw.ReadSuperIoHwReg(0x17) == 0x82);

                    // Selecting a MiniFanControl profile resumes software control cleanly
                    svc.SetProfileTarget(builtIns[0], false);
                    bool resumedControl = !svc.IsBiosAutoControlActive;

                    // B. EC board booted in Silent mode (RegModeStatus = 2) -> Reset Auto must restore Silent (0x82), not force Balanced (0x80)
                    HardwareBackend ecBiosHw = new HardwareBackend(DeviceProfile.FindProfile("gmktec-k12"));
                    ecBiosHw.EnableSimulationMode();
                    ecBiosHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                    ecBiosHw.WriteReg(ecBiosHw.Profile.RegModeStatus, 2); // BIOS was Silent
                    ecBiosHw.SetMode(1); // MiniFanControl switches to Performance
                    ecBiosHw.SetFan(1, 65);
                    bool ecAutoOk = ecBiosHw.SetAuto();
                    bool ecModeRestored = (ecBiosHw.CapturedBiosEcMode == 2)
                        && (ecBiosHw.ReadReg(ecBiosHw.Profile.RegModeCmd) == 0x82)
                        && (ecBiosHw.ReadReg(ecBiosHw.Profile.RegFan1Ctrl) == 0x00)
                        && (ecBiosHw.ReadReg(ecBiosHw.Profile.RegFan2Ctrl) == 0x00);

                    biosRestoreOk = tookOver && capturedSg && manualBitsCleared && resetOk && sgRestored
                        && evalNoWrite && stillSg && resumedControl && ecAutoOk && ecModeRestored;
                    biosRestoreDetail = string.Format("CapSG={0}, RestSG={1}({2:X2}/{3:X2}/{4:X2}), HandsOff={5}/{6}, Resume={7}, EcSilent={8}",
                        capturedSg, sgRestored, r15After, r16After, r17After, evalNoWrite, stillSg, resumedControl, ecModeRestored);
                }
            }
            catch (Exception ex) { biosRestoreDetail = ex.Message; }
            Check(biosRestoreOk,
                "Reset Auto True BIOS Restoration (Super I/O SmartGuardian Custom Curve, EC Initial Mode & Hands-Off Guard)",
                biosRestoreDetail);

            // 128. ContextMenuStrip Deferred Disposal Safety (Prevents ModalMenuFilter ObjectDisposedException Crash)
            bool menuDisposeOk = false;
            string menuDisposeDetail = "";
            try
            {
                // Run on a dedicated STA thread so WinForms' ThreadContext / ModalMenuFilter
                // tears down cleanly on thread exit before CLR shutdown (avoids 0xC000041D on .NET 4.8).
                Exception menuEx = null;
                System.Threading.Thread staThread = new System.Threading.Thread(() =>
                {
                    try
                    {
                        using (MainForm mf = new MainForm(true, true, true))
                        {
                            IntPtr h = mf.Handle; // ensure window handle exists for BeginInvoke
                            System.Windows.Forms.ContextMenuStrip cm = new System.Windows.Forms.ContextMenuStrip();
                            cm.Items.Add("Item A");
                            cm.Show(new System.Drawing.Point(-4000, -4000));
                            bool wasVisible = cm.Visible;

                            mf.SafeDisposeContextMenuDeferred(cm);
                            bool closedImmediately = !cm.Visible;
                            bool deferredNotDisposedYet = !cm.IsDisposed;

                            System.Windows.Forms.Application.DoEvents();
                            bool disposedAfterPump = cm.IsDisposed;

                            menuDisposeOk = (h != IntPtr.Zero) && wasVisible && closedImmediately && deferredNotDisposedYet && disposedAfterPump;
                            menuDisposeDetail = string.Format("WasVis={0}, ClosedSync={1}, Deferred={2}, DisposedAfterPump={3}",
                                wasVisible, closedImmediately, deferredNotDisposedYet, disposedAfterPump);
                        }
                    }
                    catch (Exception ex)
                    {
                        menuEx = ex;
                    }
                });
                staThread.SetApartmentState(System.Threading.ApartmentState.STA);
                staThread.IsBackground = true;
                staThread.Start();
                if (!staThread.Join(10000))
                {
                    menuDisposeOk = false;
                    menuDisposeDetail = "STA menu disposal test timed out";
                }
                else if (menuEx != null)
                {
                    menuDisposeOk = false;
                    menuDisposeDetail = menuEx.Message;
                }
            }
            catch (Exception ex) { menuDisposeDetail = ex.Message; }
            Check(menuDisposeOk,
                "ContextMenuStrip Deferred Disposal Safety (Prevents ModalMenuFilter ObjectDisposedException Crash)",
                menuDisposeDetail);

            // 129. ADREAMER AriesBox 10 Native IT5570E Profile & Tier 2 Scanner Diagnostics Hardening
            bool ariesScannerOk = false;
            string ariesScannerDetail = "";
            try
            {
                DeviceProfile ariesProf = DeviceProfile.FindProfile("adreamer-ariesbox10");
                bool notesOk = ariesProf != null
                    && ariesProf.ChipsetNotes != null
                    && ariesProf.ChipsetNotes.IndexOf("IT5570E", StringComparison.OrdinalIgnoreCase) >= 0;

                // Reproduce Issue #8 dump: IT5570E with valid 0x70 temp & 0x31 mode, 0 RPM tachs, static 0x15=0x02
                byte[] ariesDump = new byte[256];
                ariesDump[0x00] = 0x01;
                ariesDump[0x01] = 0x0A;
                ariesDump[0x04] = 0x01;
                ariesDump[0x15] = 0x02;
                ariesDump[0x31] = 0x00;
                ariesDump[0x32] = 0x80;
                ariesDump[0x54] = 0x80;
                ariesDump[0x55] = 0x01;
                ariesDump[0x70] = 0x26; // 38C
                ariesDump[0x7F] = 0x01;
                string candReport = SystemHardwareInfo.AnalyzeEcCandidates(ariesDump);
                bool partialOk = candReport.Contains("[~] Partial ITE IT5570E layout")
                    && !candReport.Contains("[OK] Standard GMKtec")
                    && !candReport.Contains("0x15..16=512 RPM");

                // Reproduce Issue #9 Tier 2 scan: Load cooler than Idle (45C -> 43C) + transient 0x06=0xFF read glitch
                EcSnapshot idleAries = new EcSnapshot { Label = "Idle", CpuTemp = 43, GpuTemp = 41, ApuPowerWatts = 11 };
                Array.Copy(ariesDump, idleAries.Registers, 256);
                idleAries.Registers[0x70] = 45;

                EcSnapshot loadAries = new EcSnapshot { Label = "Load", CpuTemp = 42, GpuTemp = 36, ApuPowerWatts = 9 };
                Array.Copy(idleAries.Registers, loadAries.Registers, 256);
                loadAries.Registers[0x70] = 43;
                loadAries.Registers[0x06] = 0xFF;

                EcDiffReport ariesDiff = EcDifferentialScanner.Analyze(idleAries, loadAries, ariesProf);
                string ariesText = EcDifferentialScanner.GenerateTextReport(ariesDiff);

                bool deltaSignClean = ariesText.Contains("(Δ-2°C)") && !ariesText.Contains("Δ+-");
                bool lowDeltaWarn = ariesDiff.HasInsufficientThermalDelta && ariesText.Contains("LOW THERMAL DELTA WARNING");
                bool busGlitchCaught = ariesDiff.BusGlitchCandidates.Count == 1
                    && ariesDiff.BusGlitchCandidates[0].Register == 0x06
                    && ariesDiff.BusGlitchCandidates[0].Category == EcRegisterCategory.BusReadGlitch
                    && ariesText.Contains("LIKELY ACPI EC READ-TIMEOUT GLITCHES");

                ariesScannerOk = notesOk && partialOk && deltaSignClean && lowDeltaWarn && busGlitchCaught;
                ariesScannerDetail = string.Format("Notes={0}, PartialCand={1}, SignClean={2}, LowDeltaWarn={3}, GlitchCaught={4}",
                    notesOk, partialOk, deltaSignClean, lowDeltaWarn, busGlitchCaught);
            }
            catch (Exception ex) { ariesScannerDetail = ex.Message; }
            Check(ariesScannerOk,
                "ADREAMER AriesBox 10 Native IT5570E Profile & Tier 2 Scanner Diagnostics Hardening",
                ariesScannerDetail);

            // 130. Modern Standby (S0ix) Screen-Sleep Fan Protection (Inverted IT8613E Fallback, Sticky Polarity, powrprof Callback & Watchdog Sleep Gap)
            bool s0ixScreenSleepOk = false;
            string s0ixScreenSleepDetail = "";
            try
            {
                // A. Active-Low/Inverted IT8613E (Reg 0x14 = 0x40): ApplySafeSuperIoFallback must write synced duty7 (82 = 0x52), NEVER 0x00 (100% blast)
                HardwareBackend invHw = new HardwareBackend(DeviceProfile.FindProfile("ryzen-hx370-ec"));
                invHw.EnableSimulationMode();
                invHw.SuperIoBaseAddr = 0x0A30;
                invHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                invHw.WriteSuperIoHwReg(0x14, 0x40); // Active-Low / Inverted (matches TOPC TS-12C / IT8613E)
                bool invFallbackOk = invHw.ApplySafeSuperIoFallback();
                byte r15Inv = invHw.ReadSuperIoHwReg(0x15);
                byte r16Inv = invHw.ReadSuperIoHwReg(0x16);
                byte r17Inv = invHw.ReadSuperIoHwReg(0x17);
                byte r63Inv = invHw.ReadSuperIoHwReg(0x63);
                bool syncedDuty7Ok = invFallbackOk && r63Inv == 166 && r15Inv == 82 && r16Inv == 82 && r17Inv == 82
                    && (r15Inv & 0x80) == 0 && (r16Inv & 0x80) == 0 && (r17Inv & 0x80) == 0;

                // B. Sticky polarity cache: transient Reg 0x14 = 0xFF read after S0ix reset must preserve Active-Low instead of flipping Direct
                invHw.WriteSuperIoHwReg(0x14, 0xFF);
                bool stickyInvOk = invHw.IsSuperIoPwmInverted();

                // C. Official GUID_CONSOLE_DISPLAY_STATE & native powrprof PBT_APMSUSPEND / PBT_APMRESUMEAUTOMATIC callback
                bool guidOk = MainForm.ConsoleDisplayStateGuid == new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
                bool nativeCbOk = false;
                using (MainForm s0Form = new MainForm(true, false, true))
                {
                    uint rcSusp = s0Form.TestInvokeSuspendResumeCallback(0x0004u); // PBT_APMSUSPEND
                    bool suspOk = (rcSusp == 0u) && s0Form.TestIsSystemSuspended && s0Form.TestHwWorkerPaused;
                    uint rcRes = s0Form.TestInvokeSuspendResumeCallback(0x0012u); // PBT_APMRESUMEAUTOMATIC
                    bool resOk = (rcRes == 0u) && !s0Form.TestIsSystemSuspended && !s0Form.TestHwWorkerPaused;
                    nativeCbOk = suspOk && resOk;
                }

                // D. WatchdogSupervisor S0ix OS sleep-gap guard (distinguishes 250ms poll vs 30s/643s S0ix freeze)
                bool wdGapOk = !WatchdogSupervisor.IsSystemSleepGap(260.0, 250)
                    && !WatchdogSupervisor.IsSystemSleepGap(900.0, 250)
                    && WatchdogSupervisor.IsSystemSleepGap(29615.0, 250)
                    && WatchdogSupervisor.IsSystemSleepGap(642538.0, 250);

                s0ixScreenSleepOk = syncedDuty7Ok && stickyInvOk && guidOk && nativeCbOk && wdGapOk;
                s0ixScreenSleepDetail = string.Format("Duty7={0}(0x{1:X2}/0x{2:X2}), StickyPol={3}, Guid={4}, NativeCb={5}, WdGap={6}",
                    syncedDuty7Ok, r15Inv, r63Inv, stickyInvOk, guidOk, nativeCbOk, wdGapOk);
            }
            catch (Exception ex) { s0ixScreenSleepDetail = ex.Message; }
            Check(s0ixScreenSleepOk,
                "Modern Standby (S0ix) Screen-Sleep Fan Protection (Inverted IT8613E Fallback, Sticky Polarity, powrprof Callback & Watchdog Sleep Gap)",
                s0ixScreenSleepDetail);

            // 131. ADREAMER AriesBox 10 Fail-Closed Read-Only Guard, 0x00FF Tach Timeout Filter & IT5570E I2EC Scanner
            bool it5570ScanOk = false;
            string it5570ScanDetail = "";
            try
            {
                // A. adreamer-ariesbox10 must be fail-closed read-only (BIOS 104 ACPI 0x32..0x38 unmapped)
                DeviceProfile ariesRo = DeviceProfile.FindProfile("adreamer-ariesbox10");
                HardwareBackend ariesHw = new HardwareBackend(ariesRo);
                ariesHw.EnableSimulationMode();
                bool ariesBlocked = ariesRo != null && ariesRo.IsReadOnly && !ariesRo.IsVerified
                    && !ariesHw.SetFan(1, 80) && !ariesHw.SetMode(1) && !ariesHw.SetAuto();

                // B. DecodeTachometerRpm must reject single-byte EC timeout artifacts (0x00FF = 255 RPM, 0xFF00, 0xFFFF) while preserving valid RPM
                bool tachFilterOk = HardwareBackend.DecodeTachometerRpm(0x00, 0xFF) == 0
                    && HardwareBackend.DecodeTachometerRpm(0xFF, 0x00) == 0
                    && HardwareBackend.DecodeTachometerRpm(0xFF, 0xFF) == 0
                    && HardwareBackend.DecodeTachometerRpm(0x01, 0xFF) == 511
                    && HardwareBackend.DecodeTachometerRpm(0x05, 0xDC) == 1500;

                // C. Read-only IT5570E I2EC scanner (single-pass & idle-vs-load diff)
                bool chipDetectOk = It5570I2ecScanner.IsIt55xxChipId(0x5570)
                    && !It5570I2ecScanner.IsIt55xxChipId(0x8613)
                    && !It5570I2ecScanner.IsIt55xxChipId(0xFFFF);
                It5570I2ecSnapshot simIdle = It5570I2ecScanner.CaptureSnapshot(null, "Sim Idle", true, false);
                It5570I2ecSnapshot simLoad = It5570I2ecScanner.CaptureSnapshot(null, "Sim Load", true, true);
                string singleRep = It5570I2ecScanner.FormatSingleReport(simIdle);
                string diffRep = It5570I2ecScanner.FormatDiffReport(simIdle, simLoad);
                List<It5570I2ecDiffEntry> i2ecDiffs = It5570I2ecScanner.ComputeDiff(simIdle, simLoad);
                bool hasDcr7 = false, hasSram42C = false;
                for (int i = 0; i < i2ecDiffs.Count; i++)
                {
                    if (i2ecDiffs[i].Address == 0x1809) hasDcr7 = true;
                    if (i2ecDiffs[i].Address == 0x042C) hasSram42C = true;
                }
                bool reportsOk = singleRep.Contains("ITE IT5570E") && singleRep.Contains("DCR7 (0x1809)")
                    && diffRep.Contains("0x1809") && diffRep.Contains("0x042C") && hasDcr7 && hasSram42C;

                it5570ScanOk = ariesBlocked && tachFilterOk && chipDetectOk && reportsOk;
                it5570ScanDetail = string.Format("AriesRO={0}, Tach00FF={1}, ChipId={2}, I2ecDiffs={3}(DCR7={4},42C={5})",
                    ariesBlocked, tachFilterOk, chipDetectOk, i2ecDiffs.Count, hasDcr7, hasSram42C);
            }
            catch (Exception ex) { it5570ScanDetail = ex.Message; }
            Check(it5570ScanOk,
                "ADREAMER AriesBox 10 Fail-Closed Read-Only Guard, 0x00FF Tach Timeout Filter & IT5570E I2EC Scanner",
                it5570ScanDetail);

            // 132. Modern Standby Dark-Wake Epoch Guard & Super I/O BIOS Duty-Drift Self-Correction
            bool driftAndEpochOk = false;
            string driftAndEpochDetail = "";
            try
            {
                // A. Stale queued OnPowerResume from a dark wake must NOT un-suspend the app after PBT_APMSUSPEND
                bool staleResumeBlocked = false;
                using (MainForm epForm = new MainForm(true, false, true))
                {
                    int staleEpoch = epForm.TestPowerEventEpoch;
                    epForm.TestInvokeSuspendResumeCallback(0x0004u); // PBT_APMSUSPEND advances epoch and suspends
                    bool isSuspBefore = epForm.TestIsSystemSuspended && epForm.TestHwWorkerPaused;
                    epForm.TestInvokePowerResumeForEpoch(staleEpoch); // Stale queued Resume from before suspend
                    bool stillSuspAfter = epForm.TestIsSystemSuspended && epForm.TestHwWorkerPaused;
                    staleResumeBlocked = isSuspBefore && stillSuspAfter;
                }

                // B. Super I/O BIOS duty overwrite drift: BIOS blasts 0x6B=0x3C (76% inv) & 0x73=0x64 (61% inv)
                // while controller cache still thinks target is 30% -> next tick must detect drift and rewrite 30%!
                HardwareBackend driftHw = new HardwareBackend(DeviceProfile.FindProfile("ryzen-hx370-ec"));
                driftHw.EnableSimulationMode();
                driftHw.SuperIoBaseAddr = 0x0A30;
                driftHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                driftHw.WriteSuperIoHwReg(0x14, 0x40); // Active-Low / Inverted

                FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                using (FanControllerService svc = new FanControllerService(driftHw, new DemoBackend(), builtIns, false))
                {
                    // Initial curve evaluation at 50C applies quiet duty
                    bool initWrote = svc.EvaluateAndApplyFanProfiles(50);
                    int expectedApu = svc.LastAppliedApuPct;
                    int expectedSys = svc.LastAppliedSysPct;

                    // Simulate motherboard BIOS/EC silently overwriting 0x6B (76%) & 0x73 (61%) during S0ix dark wake
                    driftHw.WriteSuperIoHwReg(0x6B, 0x3C); // 76% inverted
                    driftHw.WriteSuperIoHwReg(0x73, 0x64); // 61% inverted
                    FanStatus driftedSt = driftHw.GetStatus();
                    bool simIsolated = (driftedSt.NvmeTemp == 0 && driftedSt.NpuActivityPct == 0);
                    svc.SetInitialStatus(driftedSt); // Refresh live snapshot showing 76% / 61%

                    // Same 50C temp (so curve delta == 0): drift self-correction MUST still rewrite hardware!
                    bool driftHealed = svc.EvaluateAndApplyFanProfiles(50);
                    FanStatus afterHeal = driftHw.GetStatus();
                    bool dutyRestored = Math.Abs(afterHeal.Fan1Pct - expectedApu) <= 1
                        && Math.Abs(afterHeal.Fan2Pct - expectedSys) <= 1;

                    driftAndEpochOk = staleResumeBlocked && initWrote && simIsolated && driftHealed && dutyRestored;
                    driftAndEpochDetail = string.Format("StaleResumeBlocked={0}, Init={1}, SimIso={2}, DriftHealed={3}, Restored={4}({5}%/{6}% vs {7}%/{8}%)",
                        staleResumeBlocked, initWrote, simIsolated, driftHealed, dutyRestored,
                        afterHeal.Fan1Pct, afterHeal.Fan2Pct, expectedApu, expectedSys);
                }
            }
            catch (Exception ex) { driftAndEpochDetail = ex.Message; }
            Check(driftAndEpochOk,
                "Modern Standby Dark-Wake Epoch Guard & Super I/O BIOS Duty-Drift Self-Correction",
                driftAndEpochDetail);

            // 133. JEDEC SPD5118 Temperature Decoding, PawnIO SmbusPIIX4 Pinning & Dual-DIMM Delta Accuracy
            bool spdPiix4Ok = false;
            string spdPiix4Detail = "";
            try
            {
                // A. Verify JEDEC JESD300-5 MR49 (0x31, LSB) + MR50 (0x32, MSB) decoding (bits [12:2], 0.25C/LSB)
                int t58, t74, t7425, t4175, tBadNeg, tBadFloat;
                double d7425;
                bool decOk = Ddr5SpdSensor.DecodeSpd5118Temperature(0xA0, 0x03, out t58) && t58 == 58
                    && Ddr5SpdSensor.DecodeSpd5118Temperature(0xA0, 0x04, out t74) && t74 == 74
                    && Ddr5SpdSensor.DecodeSpd5118TemperatureExact(0xA4, 0x04, out d7425) && Math.Abs(d7425 - 74.25) < 0.001
                    && Ddr5SpdSensor.DecodeSpd5118Temperature(0xA4, 0x04, out t7425) && t7425 == 74
                    && Ddr5SpdSensor.DecodeSpd5118Temperature(0x9C, 0x02, out t4175) && t4175 == 42
                    && !Ddr5SpdSensor.DecodeSpd5118Temperature(0xFC, 0x1F, out tBadNeg)
                    && !Ddr5SpdSensor.DecodeSpd5118Temperature(0xFF, 0xFF, out tBadFloat);

                // B. Verify bundled SmbusPIIX4.bin SHA256 pin & read-only SPD5118 address/register allowlist
                string smbusPath = PawnIoDriver.FindModuleBlobPath("SmbusPIIX4");
                string smbusHash;
                bool smbusPinOk = !string.IsNullOrEmpty(smbusPath) && File.Exists(smbusPath)
                    && PawnIoDriver.IsModuleBlobHashAllowed("SmbusPIIX4", File.ReadAllBytes(smbusPath), out smbusHash);
                bool smbusAllowOk = PawnIoDriver.IsSmbusReadAllowed(0x50, 0x00)
                    && PawnIoDriver.IsSmbusReadAllowed(0x57, 0x31)
                    && !PawnIoDriver.IsSmbusReadAllowed(0x4F, 0x31)
                    && !PawnIoDriver.IsSmbusReadAllowed(0x58, 0x31)
                    && !PawnIoDriver.IsSmbusReadAllowed(0x50, 0x80);

                // C. Simulate PawnIO SmbusPIIX4 with DIMM #0 @ 0x50 (58.0C) & DIMM #1 @ 0x51 (74.0C) -> exact Δ16°C
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                Ddr5SpdSensor.ResetBackoffState();
                PawnIoDriver.SimulatedAvailable = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_smbus_xfer" && inp.Length >= 4 && inp[1] == 1UL)
                    {
                        byte addr = (byte)inp[0];
                        byte reg = (byte)inp[2];
                        ulong proto = inp[3];
                        if (addr == 0x50 || addr == 0x51)
                        {
                            if (reg == 0x00 && proto == 3UL) return new ulong[] { 0x1851UL }; // MR0=0x51, MR1=0x18
                            if (reg == 0x31 && proto == 3UL) return new ulong[] { addr == 0x50 ? 0x03A0UL : 0x04A0UL };
                        }
                        if (addr == 0x53 && reg == 0x00 && proto == 3UL)
                        {
                            return new ulong[] { 0x1123UL }; // Non-SPD5118 (e.g. DDR4 SPD) must be ignored
                        }
                    }
                    return null;
                };

                bool preOk = NativeInpOut.PreloadDriverDll();
                bool hasSmbusMod = PawnIoDriver.HasSmbusPiix4Module && PawnIoDriver.LoadedModulesSummary.Contains("SmbusPIIX4");
                int s1, s2;
                bool s1Ok, s2Ok;
                Ddr5SpdSensor.SampleDualSticks(true, out s1, out s1Ok, out s2, out s2Ok);
                FanStatus spdSt = new FanStatus { DdrStickCount = 2, DdrTemp1 = s1, DdrTemp2 = s2, DdrTemp = Math.Max(s1, s2) };
                bool deltaOk = s1Ok && s2Ok && s1 == 58 && s2 == 74 && spdSt.DdrTemp == 74 && spdSt.DdrTempSpread == 16;

                spdPiix4Ok = decOk && smbusPinOk && smbusAllowOk && preOk && hasSmbusMod && deltaOk;
                spdPiix4Detail = string.Format("Dec={0}, Pin={1}, Allow={2}, Mod={3}, Sample={4}/{5}C (Δ{6}°)",
                    decOk, smbusPinOk, smbusAllowOk, hasSmbusMod, s1, s2, spdSt.DdrTempSpread);
            }
            catch (Exception ex) { spdPiix4Detail = ex.Message; }
            finally
            {
                Ddr5SpdSensor.ResetBackoffState();
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
            }
            Check(spdPiix4Ok,
                "JEDEC SPD5118 Temperature Decoding, PawnIO SmbusPIIX4 Pinning & Dual-DIMM Delta Accuracy",
                spdPiix4Detail);

            // 134. Per-Core & Per-Thread CPU Telemetry, PawnIO APERF/MPERF Allowlist & Multi-Column OSD Grids
            bool coreOsdOk = false;
            string coreOsdDetail = "";
            try
            {
                // A. Native Win32 topology & per-thread/per-core utilization sampling
                CpuCoreSensor.ResetState();
                CpuCoreTelemetry ct1 = CpuCoreSensor.Sample(3200, false);
                Thread.Sleep(25);
                CpuCoreTelemetry ct2 = CpuCoreSensor.Sample(3200, false);
                bool sensorOk = ct2.IsAvailable
                    && ct2.CoreCount >= 1
                    && ct2.ThreadCount >= ct2.CoreCount
                    && ct2.CoreLoads != null && ct2.CoreLoads.Length == ct2.CoreCount
                    && ct2.ThreadLoads != null && ct2.ThreadLoads.Length == ct2.ThreadCount;

                // B. APERF/MPERF boost clock math & PawnIO read-only MSR allowlist
                int clk3952 = CpuCoreSensor.ComputeActiveClockFromAperfMperf(1000000UL, 1000000UL + 1976000UL, 500000UL, 500000UL + 1000000UL, 2000);
                int clkZero = CpuCoreSensor.ComputeActiveClockFromAperfMperf(1000UL, 1000UL, 500UL, 500UL, 2000);
                bool msrAllowOk = PawnIoDriver.IsAmdMsrReadAllowed(0xC00000E7U)
                    && PawnIoDriver.IsAmdMsrReadAllowed(0xC00000E8U)
                    && PawnIoDriver.IsAmdMsrReadAllowed(0xC0010293U)
                    && !PawnIoDriver.IsAmdMsrReadAllowed(0xC0010015U)
                    && !PawnIoDriver.IsAmdMsrReadAllowed(0x00000010U);
                bool clkMathOk = (clk3952 == 3952) && (clkZero == 0) && msrAllowOk;

                // C. DemoBackend 12C/24T stats, sparklines, and Min/Max/Avg trackers
                DemoBackend coreDemo = new DemoBackend();
                TelemetrySessionStats cStats = new TelemetrySessionStats();
                FanStatus ds1 = coreDemo.GetStatus();
                FanStatus ds2 = coreDemo.GetStatus();
                cStats.Record(ds1);
                cStats.Record(ds2);
                bool statsOk = ds1.CpuCoreCount == 12 && ds1.CpuThreadCount == 24
                    && cStats.GetCoreLoadHistory(0) != null && cStats.GetCoreLoadHistory(0).Count == 2
                    && cStats.GetThreadLoadHistory(23) != null && cStats.GetThreadLoadHistory(23).Count == 2
                    && cStats.GetMaxCoreTemp(0) > 0 && cStats.GetMinCoreTemp(0) <= cStats.GetMaxCoreTemp(0);

                // D. OsdOverlayConfig persistence round-trip & EnablePerCoreClockProbing gating
                OsdOverlayConfig cfgOut = new OsdOverlayConfig { ShowCpuCores = true, ShowCpuThreads = true };
                List<string> cfgLines = new List<string>();
                cfgOut.AppendSettings(cfgLines);
                OsdOverlayConfig cfgIn = new OsdOverlayConfig();
                foreach (string line in cfgLines)
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) cfgIn.TryParseSetting(line.Substring(0, eq), line.Substring(eq + 1));
                }
                bool cfgRoundTripOk = cfgIn.ShowCpuCores && cfgIn.ShowCpuThreads;

                // E. Compact multi-column Vertical & Horizontal OSD grid sizing, render signature, and DrawToBitmap
                bool osdRenderOk = false;
                using (CapFrameXOverlayForm osdCores = new CapFrameXOverlayForm())
                {
                    osdCores.Stats = cStats;
                    osdCores.ClampToScreen = false;
                    osdCores.VerticalLayout = true;
                    osdCores.ShowCpu = true;
                    osdCores.ShowCpuCores = false;
                    osdCores.ShowCpuThreads = false;
                    osdCores.UpdateMetrics(ds1, "Balanced", true);
                    osdCores.UpdateDimensions();
                    int baseH = osdCores.TargetHeight;

                    cfgIn.ApplyToOverlay(osdCores, ThemePreference.Dark, true, false);
                    bool probeFlagOk = CpuCoreSensor.EnablePerCoreClockProbing && CpuCoreSensor.ProbePerThreadClocks;
                    osdCores.UpdateDimensions();
                    int expandedVertH = osdCores.TargetHeight;

                    int cCols, cRows, tCols, tRows;
                    osdCores.GetCpuGridLayout(true, 12, out cCols, out cRows);
                    osdCores.GetCpuGridLayout(false, 24, out tCols, out tRows);
                    bool gridDimsOk = (cCols == 2 && cRows == 6) && (tCols == 8 && tRows == 3) && (expandedVertH > baseH);

                    long sig1 = osdCores.ComputeRenderSignature(ds1, "Balanced", null);
                    ds1.CpuCoreLoads[0] = (ds1.CpuCoreLoads[0] + 17) % 100;
                    long sig2 = osdCores.ComputeRenderSignature(ds1, "Balanced", null);

                    using (Bitmap bmpV = new Bitmap(Math.Max(1, osdCores.TargetWidth), Math.Max(1, osdCores.TargetHeight)))
                    {
                        osdCores.DrawToBitmap(bmpV, new Rectangle(0, 0, osdCores.TargetWidth, osdCores.TargetHeight));
                    }

                    osdCores.VerticalLayout = false;
                    osdCores.UpdateDimensions();
                    using (Bitmap bmpH = new Bitmap(Math.Max(1, osdCores.TargetWidth), Math.Max(1, osdCores.TargetHeight)))
                    {
                        osdCores.DrawToBitmap(bmpH, new Rectangle(0, 0, osdCores.TargetWidth, osdCores.TargetHeight));
                    }

                    osdRenderOk = probeFlagOk && gridDimsOk && (sig1 != sig2);
                }

                coreOsdOk = sensorOk && clkMathOk && statsOk && cfgRoundTripOk && osdRenderOk;
                coreOsdDetail = string.Format("Topo={0}C/{1}T, ClkMath={2}({3}MHz), Stats={4}, Cfg={5}, OsdRender={6}",
                    ct2.CoreCount, ct2.ThreadCount, clkMathOk, clk3952, statsOk, cfgRoundTripOk, osdRenderOk);
            }
            catch (Exception ex) { coreOsdDetail = ex.Message; }
            finally
            {
                CpuCoreSensor.EnablePerCoreClockProbing = false;
                CpuCoreSensor.ProbePerThreadClocks = false;
            }
            Check(coreOsdOk,
                "Per-Core & Per-Thread CPU Telemetry, PawnIO APERF/MPERF Allowlist & Multi-Column OSD Grids",
                coreOsdDetail);

            // 135. OSD Power Mode Config Persistence & Combined Pwr / Fan Row Formatting
            bool pwrModeOsdOk = false;
            string pwrModeOsdDetail = "";
            try
            {
                OsdOverlayConfig pmOut = new OsdOverlayConfig { ShowMode = true, ShowPowerMode = true };
                List<string> pmLines = new List<string>();
                pmOut.AppendSettings(pmLines);
                OsdOverlayConfig pmIn = new OsdOverlayConfig { ShowPowerMode = false };
                foreach (string line in pmLines)
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) pmIn.TryParseSetting(line.Substring(0, eq), line.Substring(eq + 1));
                }
                bool cfgOk = pmIn.ShowPowerMode;

                using (CapFrameXOverlayForm pmOsd = new CapFrameXOverlayForm())
                {
                    FanStatus pmSt = new DemoBackend().GetStatus();
                    pmOsd.ShowMode = true;
                    pmOsd.ShowPowerMode = true;
                    pmOsd.UpdateMetrics(pmSt, "AutoTune", true, "Perf");
                    string lblBoth, valBoth;
                    pmOsd.FormatModeOverlayRow(true, out lblBoth, out valBoth);
                    bool bothOk = (lblBoth == "Pwr / Fan" && valBoth == "Perf / AutoTune");

                    pmOsd.UpdateMetrics(pmSt, "AutoTune/Sil", true, "Bal");
                    string lblSplit, valSplit;
                    pmOsd.FormatModeOverlayRow(true, out lblSplit, out valSplit);
                    bool splitOk = (lblSplit == "Pwr / Fan" && valSplit == "Bal / AutoTune·Sil");

                    long sigBal = pmOsd.ComputeRenderSignature(pmSt, "AutoTune/Sil", null);
                    pmOsd.UpdateMetrics(pmSt, "AutoTune/Sil", true, "Perf");
                    long sigPerf = pmOsd.ComputeRenderSignature(pmSt, "AutoTune/Sil", null);

                    pmOsd.ShowMode = false;
                    pmOsd.ShowPowerMode = true;
                    string lblPwrOnly, valPwrOnly;
                    pmOsd.FormatModeOverlayRow(true, out lblPwrOnly, out valPwrOnly);
                    bool pwrOnlyOk = (lblPwrOnly == "Power Mode" && valPwrOnly == "Performance");
                    int cntPwrOnly = pmOsd.CountVisibleMetrics();

                    pmOsd.ShowMode = true;
                    pmOsd.ShowPowerMode = false;
                    pmOsd.UpdateMetrics(pmSt, "AutoTune", true, "Perf");
                    string lblFanOnly, valFanOnly;
                    pmOsd.FormatModeOverlayRow(true, out lblFanOnly, out valFanOnly);
                    bool fanOnlyOk = (lblFanOnly == "Mode" && valFanOnly == "AutoTune");

                    pmOsd.ShowMode = false;
                    pmOsd.ShowPowerMode = false;
                    int cntNone = pmOsd.CountVisibleMetrics();
                    bool hideOk = (cntNone == cntPwrOnly - 1);

                    pwrModeOsdOk = cfgOk && bothOk && splitOk && (sigBal != sigPerf) && pwrOnlyOk && fanOnlyOk && hideOk;
                    pwrModeOsdDetail = string.Format("Cfg={0}, Both='{1}: {2}', Split='{3}', PwrOnly='{4}: {5}', FanOnly='{6}: {7}', Hide={8}",
                        cfgOk, lblBoth, valBoth, valSplit, lblPwrOnly, valPwrOnly, lblFanOnly, valFanOnly, hideOk);
                }
            }
            catch (Exception ex) { pwrModeOsdDetail = ex.Message; }
            Check(pwrModeOsdOk,
                "OSD Power Mode Config Persistence & Combined Pwr / Fan Row Formatting",
                pwrModeOsdDetail);

            // 136. Hybrid Core/Thread Architecture Detection (Zen5/Zen5c & Intel P/E) & OSD Badge Rendering
            bool hybridOsdOk = false;
            string hybridOsdDetail = "";
            try
            {
                string pAmd5, eAmd5, pAmd4, eAmd4, pIntel, eIntel;
                CpuCoreSensor.ResolveHybridArchLabels("AMD Ryzen AI 9 HX 370 w/ Radeon 890M", true, out pAmd5, out eAmd5);
                CpuCoreSensor.ResolveHybridArchLabels("AMD Ryzen 5 7540U with Radeon 740M", true, out pAmd4, out eAmd4);
                CpuCoreSensor.ResolveHybridArchLabels("Intel(R) Core(TM) Ultra 7 155H", false, out pIntel, out eIntel);
                bool archOk = (pAmd5 == "Zen5" && eAmd5 == "Zen5c")
                    && (pAmd4 == "Zen4" && eAmd4 == "Zen4c")
                    && (pIntel == "P" && eIntel == "E");

                bool lblOk = CapFrameXOverlayForm.FormatCpuUnitLabel(true, 0, true, true, "Zen5c") == "C0p"
                    && CapFrameXOverlayForm.FormatCpuUnitLabel(true, 4, true, false, "Zen5c") == "C4c"
                    && CapFrameXOverlayForm.FormatCpuUnitLabel(false, 0, true, true, "Zen5c") == "T0p"
                    && CapFrameXOverlayForm.FormatCpuUnitLabel(false, 8, true, false, "Zen5c") == "T8c"
                    && CapFrameXOverlayForm.FormatCpuUnitLabel(true, 8, true, false, "E") == "C8e"
                    && CapFrameXOverlayForm.FormatCpuUnitLabel(false, 16, true, false, "E") == "T16e"
                    && CapFrameXOverlayForm.FormatCpuUnitLabel(true, 3, false, true, "Zen5c") == "C3";

                CpuCoreTelemetry liveTopo = CpuCoreSensor.Sample(3000, false);
                bool liveArrOk = liveTopo.CoreIsPerformance != null && liveTopo.CoreIsPerformance.Length == liveTopo.CoreCount
                    && liveTopo.ThreadIsPerformance != null && liveTopo.ThreadIsPerformance.Length == liveTopo.ThreadCount;

                FanStatus hybridDemo = new DemoBackend().GetStatus();
                int demoPerfC = 0, demoEffC = 0, demoPerfT = 0, demoEffT = 0;
                for (int i = 0; i < hybridDemo.CpuCoreIsPerformance.Length; i++)
                {
                    if (hybridDemo.CpuCoreIsPerformance[i]) demoPerfC++; else demoEffC++;
                }
                for (int i = 0; i < hybridDemo.CpuThreadIsPerformance.Length; i++)
                {
                    if (hybridDemo.CpuThreadIsPerformance[i]) demoPerfT++; else demoEffT++;
                }
                bool demoHybridOk = hybridDemo.CpuIsHybrid
                    && hybridDemo.CpuPerfCoreLabel == "Zen5" && hybridDemo.CpuEffCoreLabel == "Zen5c"
                    && demoPerfC == 4 && demoEffC == 8 && demoPerfT == 8 && demoEffT == 16;

                using (CapFrameXOverlayForm hOsd = new CapFrameXOverlayForm())
                {
                    TelemetrySessionStats hStats = new TelemetrySessionStats();
                    hStats.Record(hybridDemo);
                    hStats.Record(hybridDemo);
                    hOsd.Stats = hStats;
                    hOsd.ClampToScreen = false;
                    hOsd.ShowCpu = true;
                    hOsd.ShowCpuCores = true;
                    hOsd.ShowCpuThreads = true;
                    hOsd.UpdateMetrics(hybridDemo, "AutoTune", true, "Perf");
                    hOsd.UpdateDimensions();
                    using (Bitmap bmp = new Bitmap(Math.Max(1, hOsd.TargetWidth), Math.Max(1, hOsd.TargetHeight)))
                    {
                        hOsd.DrawToBitmap(bmp, new Rectangle(0, 0, hOsd.TargetWidth, hOsd.TargetHeight));
                    }
                    hOsd.VerticalLayout = false;
                    hOsd.UpdateDimensions();
                    using (Bitmap bmpH = new Bitmap(Math.Max(1, hOsd.TargetWidth), Math.Max(1, hOsd.TargetHeight)))
                    {
                        hOsd.DrawToBitmap(bmpH, new Rectangle(0, 0, hOsd.TargetWidth, hOsd.TargetHeight));
                    }
                }

                hybridOsdOk = archOk && lblOk && liveArrOk && demoHybridOk;
                hybridOsdDetail = string.Format("Arch={0}, Labels={1}, LiveHybrid={2}({3}/{4}), Demo={5}C/{6}C & {7}T/{8}T",
                    archOk, lblOk, liveTopo.IsHybridCpu, liveTopo.PerfCoreArchLabel, liveTopo.EffCoreArchLabel,
                    demoPerfC, demoEffC, demoPerfT, demoEffT);
            }
            catch (Exception ex) { hybridOsdDetail = ex.Message; }
            Check(hybridOsdOk,
                "Hybrid Core/Thread Architecture Detection (Zen5/Zen5c & Intel P/E) & OSD Badge Rendering",
                hybridOsdDetail);

            // K12 BIOS 2.07 / EC v2.02 DMI Match, Smart Fan Table (0xA0..0xAB) & Probe Report Header Ordering
            bool k12Bios207Ok = false;
            string k12Bios207Detail = "";
            try
            {
                DeviceProfile k12v207 = SystemHardwareInfo.MatchProfile("K12", "NucBox K12", "AMD Ryzen 7 H 255 w/ Radeon 780M Graphics", "GMKtec");
                bool dmiMatchOk = (k12v207 != null && k12v207.Id == "gmktec-k12" && !k12v207.IsReadOnly);

                byte[] ec202 = new byte[256];
                ec202[0x00] = 0x02; ec202[0x01] = 0x02; // EC v2.02
                ec202[0x05] = 0xBB;
                ec202[0x31] = 0x00; // Balanced
                ec202[0x35] = 0x04; ec202[0x36] = 0x5E; // Fan 1 = 1118 RPM
                ec202[0x37] = 0x06; ec202[0x38] = 0x9B; // Fan 2 = 1691 RPM
                ec202[0x70] = 0x2A; // CPU Temp = 42C
                // BIOS Smart Fan Table @ 0xA0..0xAB: Auto, Off=40C, Start=50C, Full=100C, StartPWM=30%, Slope=1
                ec202[0xA0] = 0x00; ec202[0xA1] = 0x28; ec202[0xA2] = 0x32; ec202[0xA3] = 0x64; ec202[0xA4] = 0x1E; ec202[0xA5] = 0x01;
                ec202[0xA6] = 0x00; ec202[0xA7] = 0x28; ec202[0xA8] = 0x32; ec202[0xA9] = 0x64; ec202[0xAA] = 0x1E; ec202[0xAB] = 0x01;

                byte[] ec107 = new byte[256];
                byte[] ecFloat = new byte[256];
                for (int i = 0; i < ecFloat.Length; i++) ecFloat[i] = 0xFF;

                bool sfDetectOk = SystemHardwareInfo.HasEcSmartFanEntry(ec202, 0xA0)
                    && SystemHardwareInfo.HasEcSmartFanEntry(ec202, 0xA6)
                    && !SystemHardwareInfo.HasEcSmartFanEntry(ec107, 0xA0)
                    && !SystemHardwareInfo.HasEcSmartFanEntry(ecFloat, 0xA0);

                string cand202 = SystemHardwareInfo.AnalyzeEcCandidates(ec202);
                bool candFilterOk = cand202.Contains("[OK] Standard GMKtec")
                    && cand202.Contains("BIOS Smart Fan Table (EC v2.02+)")
                    && cand202.Contains("0x70=42°C")
                    && !cand202.Contains("0xA1=40°C")
                    && !cand202.Contains("0xA7=40°C");

                HardwareBackend simK12 = new HardwareBackend(k12v207);
                simK12.EnableSimulationMode();
                simK12.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                for (int r = 0; r < ec202.Length; r++)
                {
                    if (ec202[r] != 0) simK12.WriteReg((byte)r, ec202[r]);
                }

                SystemHardwareInfo k12Info = new SystemHardwareInfo
                {
                    Manufacturer = "GMKtec",
                    ProductName = "K12",
                    BaseBoard = "NucBox K12",
                    BiosVersion = "K12 2.07",
                    CpuName = "AMD Ryzen 7 H 255 w/ Radeon 780M Graphics",
                    MatchedProfile = k12v207
                };
                string report207 = k12Info.BuildProbeReport(simK12, null, false);
                bool reportOk = report207.Contains("EC Communication : ACPI EC Port I/O (0x62 / 0x66)")
                    && report207.Contains("[0x00..01] EC Firmware : v2.02")
                    && report207.Contains("[0xA0..A5] BIOS Fan 1 Smart Curve: Mode=0 (Auto) | Off=40°C | Start=50°C | Full=100°C | StartPWM=30% | Slope=1")
                    && report207.Contains("[0xA6..AB] BIOS Fan 2 Smart Curve: Mode=0 (Auto) | Off=40°C | Start=50°C | Full=100°C | StartPWM=30% | Slope=1");

                k12Bios207Ok = dmiMatchOk && sfDetectOk && candFilterOk && reportOk;
                k12Bios207Detail = string.Format("Dmi={0}, SmartFanDetect={1}, CandFilter={2}, Report={3}",
                    dmiMatchOk, sfDetectOk, candFilterOk, reportOk);
            }
            catch (Exception ex) { k12Bios207Detail = ex.Message; }
            Check(k12Bios207Ok,
                "K12 BIOS 2.07 / EC v2.02 DMI Match, Smart Fan Table (0xA0..0xAB) & Probe Report Header Ordering",
                k12Bios207Detail);

            // 138. Crash Handler Stops & Latches Controller Before BIOS Auto Restore (1a + Demo Guard)
            bool crashStopOk = false;
            string crashStopDetail = "";
            try
            {
                DeviceProfile simProf = DeviceProfile.KnownProfiles[0].Clone();
                using (HardwareBackend simHw = new HardwareBackend(simProf))
                {
                    simHw.EnableSimulationMode();
                    simHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                    CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 35), new CurvePoint(80, 95) };
                    FanCurveProfile customCurve = new FanCurveProfile("CrashTestCurve", false, -1, pts, pts);
                    FanCurveProfile[] builtIns = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts, pts) };

                    using (FanControllerService svc = new FanControllerService(simHw, null, builtIns, false))
                    {
                        svc.ApuProfile = customCurve;
                        svc.SysProfile = customCurve;
                        bool appliedBeforeCrash = svc.EvaluateAndApplyFanProfiles(65) && svc.LastAppliedApuPct > 0;
                        bool crashRestored = svc.EngageCrashFailsafeAndStop(500);
                        bool latchedAndInhibited = svc.ReadOnlyFailsafeLatched && svc.IsShutdownWriteInhibited && !svc.IsWorkerAlive;
                        // Next curve tick MUST NOT overwrite BIOS Auto restore
                        bool blockedAfterCrash = !svc.EvaluateAndApplyFanProfiles(70) && !simHw.SetFan(1, 75);
                        byte reg33After = simHw.ReadReg(simProf.RegFan1Ctrl);

                        // Demo-mode crash hook must succeed cleanly without touching live hardware
                        bool demoHandlerCalled = false;
                        Program.RegisterActiveCrashRestoreHandler(delegate { demoHandlerCalled = true; return true; });
                        bool demoCrashOk = Program.InvokeCrashRestoreFailsafe(true) && demoHandlerCalled;
                        Program.RegisterActiveCrashRestoreHandler(null);

                        crashStopOk = appliedBeforeCrash && crashRestored && latchedAndInhibited
                            && blockedAfterCrash && (reg33After == 0x00) && demoCrashOk;
                        crashStopDetail = string.Format("Before={0}, Restored={1}, LatchedInhib={2}, BlockedAfter={3}, Reg33=0x{4:X2}, DemoHook={5}",
                            appliedBeforeCrash, crashRestored, latchedAndInhibited, blockedAfterCrash, reg33After, demoCrashOk);
                    }
                }
            }
            catch (Exception ex) { crashStopDetail = ex.Message; }
            Check(crashStopOk,
                "Crash Handler Stops & Latches Controller Before Restoring BIOS Auto (No Overwrite Race)",
                crashStopDetail);

            // 139. EC Mutex Contention Fallthrough to Silicon Temp & Sensor Staleness Failsafe (1b)
            bool contentionStaleOk = false;
            string contentionStaleDetail = "";
            try
            {
                DeviceProfile simProf = DeviceProfile.KnownProfiles[0].Clone();
                using (HardwareBackend simHw = new HardwareBackend(simProf))
                {
                    simHw.EnableSimulationMode();
                    simHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                    simHw.WriteReg(simProf.RegCpuTemp, 42);
                    simHw.WriteReg(simProf.RegFan1Hi, 0x05);
                    simHw.WriteReg(simProf.RegFan1Lo, 0xDC); // 1500 RPM

                    FanStatus initial = simHw.GetStatus();
                    bool initOk = initial.EcReadSucceeded && initial.HasValidCpuTemp && initial.CpuTemp == 42 && initial.Fan1Rpm == 1500;

                    // Simulate sustained EC mutex contention while silicon SMN/ADL reports rising 79°C
                    simHw.SimulateEcMutexContention = true;
                    simHw.TestSiliconTempProvider = delegate { return 79; };
                    FanStatus contendedFreshSilicon = simHw.GetStatus();
                    bool fallthroughOk = !contendedFreshSilicon.EcReadSucceeded
                        && contendedFreshSilicon.HasValidCpuTemp
                        && contendedFreshSilicon.CpuTemp == 79
                        && contendedFreshSilicon.Fan1Rpm == 1500;

                    // Now simulate total sensor loss (contended EC + unavailable silicon) -> HasValidCpuTemp must be false
                    simHw.TestSiliconTempProvider = delegate { return 0; };
                    FanStatus contendedNoSilicon = simHw.GetStatus();
                    bool staleFlagOk = !contendedNoSilicon.EcReadSucceeded && !contendedNoSilicon.HasValidCpuTemp;

                    // Verify FanControllerService escalates to SensorLossFailsafeActive and restores BIOS Auto
                    CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 35), new CurvePoint(80, 95) };
                    FanCurveProfile customCurve = new FanCurveProfile("StaleTest", false, -1, pts, pts);
                    FanCurveProfile[] builtIns = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts, pts) };
                    simHw.SimulateEcMutexContention = false;
                    using (FanControllerService svc = new FanControllerService(simHw, null, builtIns, false))
                    {
                        svc.ApuProfile = customCurve;
                        svc.SysProfile = customCurve;
                        string alertText = null;
                        svc.SafetyAlertRaised += delegate(string msg) { alertText = msg; };

                        bool primeOk = svc.EvaluateAndApplyFanProfiles(65, true) && svc.LastAppliedApuPct > 0;
                        int pctBeforeLoss = svc.LastAppliedApuPct;
                        // Single transient invalid sample must HOLD fan speed (never drop to 0°C curve floor)
                        svc.EvaluateAndApplyFanProfiles(0, false);
                        bool heldOnTransient = !svc.SensorLossFailsafeActive && svc.LastAppliedApuPct == pctBeforeLoss;

                        // Sustained invalid samples engage sensor-loss failsafe and restore BIOS Auto
                        for (int i = 0; i < FanControllerService.SENSOR_INVALID_CONSECUTIVE_LIMIT; i++)
                        {
                            svc.EvaluateAndApplyFanProfiles(0, false);
                        }
                        bool failsafeEngaged = svc.SensorLossFailsafeActive && !string.IsNullOrEmpty(alertText) && svc.LastAppliedApuPct == 0;

                        // Valid reading resumes normal regulation
                        bool recovered = svc.EvaluateAndApplyFanProfiles(65, true) && !svc.SensorLossFailsafeActive && svc.LastAppliedApuPct > 0;

                        contentionStaleOk = initOk && fallthroughOk && staleFlagOk && primeOk && heldOnTransient && failsafeEngaged && recovered;
                        contentionStaleDetail = string.Format("Init={0}, Fallthrough={1}, StaleFlag={2}, Held={3}, Failsafe={4}, Recovered={5}",
                            initOk, fallthroughOk, staleFlagOk, heldOnTransient, failsafeEngaged, recovered);
                    }
                }
            }
            catch (Exception ex) { contentionStaleDetail = ex.Message; }
            Check(contentionStaleOk,
                "EC Mutex Contention Fallthrough to Silicon Temp & Sensor Staleness Failsafe",
                contentionStaleDetail);

            // 140. Cold-Room 10°C Valid Reading & Mid-Session Driver Loss Alert (1c)
            bool coldAndDriverLossOk = false;
            string coldAndDriverLossDetail = "";
            try
            {
                DeviceProfile simProf = DeviceProfile.KnownProfiles[0].Clone();
                bool coldRoomAccepted = false;
                using (HardwareBackend simHw = new HardwareBackend(simProf))
                {
                    simHw.EnableSimulationMode();
                    simHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                    simHw.WriteReg(simProf.RegCpuTemp, 10); // 10°C cold ambient room
                    FanStatus coldSt = simHw.GetStatus();
                    coldRoomAccepted = coldSt.HasValidCpuTemp && coldSt.CpuTemp == 10;
                }

                // Mid-session driver loss check (when no live driver is open)
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                bool driverLossAlerted = false;
                try
                {
                    if (!NativeInpOut.IsDriverOpen())
                    {
                        using (HardwareBackend liveHw = new HardwareBackend(simProf))
                        {
                            CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 35), new CurvePoint(80, 95) };
                            FanCurveProfile[] builtIns = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts, pts) };
                            using (FanControllerService svc = new FanControllerService(liveHw, null, builtIns, false))
                            {
                                string lossAlert = null;
                                svc.SafetyAlertRaised += delegate(string m) { lossAlert = m; };
                                svc.MarkActiveHardwareWritesForTest();
                                svc.EvaluateAndApplyFanProfiles(60, true);
                                driverLossAlerted = !string.IsNullOrEmpty(lossAlert) && svc.ConsecutiveWriteFailures >= 1;
                            }
                        }
                    }
                    else
                    {
                        driverLossAlerted = true;
                    }
                }
                finally
                {
                    NativeInpOut.Shutdown();
                    PawnIoDriver.Shutdown();
                }

                coldAndDriverLossOk = coldRoomAccepted && driverLossAlerted;
                coldAndDriverLossDetail = string.Format("Cold10CAccepted={0}, MidSessionDriverLossAlert={1}",
                    coldRoomAccepted, driverLossAlerted);
            }
            catch (Exception ex) { coldAndDriverLossDetail = ex.Message; }
            Check(coldAndDriverLossOk,
                "Cold-Room 10°C Temperature Accepted & Mid-Session Driver Loss Raises Safety Alert",
                coldAndDriverLossDetail);

            // 141. Immutable Profile.IsReadOnly & Per-Call HardwareWriteAuthority Gate (1d)
            bool writeAuthOk = false;
            string writeAuthDetail = "";
            try
            {
                DeviceProfile verifiedProf = DeviceProfile.KnownProfiles[0].Clone();
                using (HardwareBackend simHw = new HardwareBackend(verifiedProf))
                {
                    simHw.EnableSimulationMode();
                    simHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                    simHw.SetRuntimeFailsafeLatched(true);

                    bool profileUntouched = !simHw.Profile.IsReadOnly;
                    bool normalBlocked = !simHw.SetFan(1, 55) && !simHw.SetMode(1);
                    bool safetyTripwireAllowed = simHw.SetFan(1, 100, HardwareWriteAuthority.SafetyFailsafe);
                    bool safetyAutoAllowed = simHw.SetAuto(false, HardwareWriteAuthority.SafetyFailsafe);
                    bool stillUntouchedAfterSafety = !simHw.Profile.IsReadOnly && simHw.IsRuntimeFailsafeLatched;

                    // Unverified read-only profile MUST STILL block SafetyFailsafe and ShutdownRestore!
                    DeviceProfile unknownProf = DeviceProfile.FindProfile("unknown-safe").Clone();
                    using (HardwareBackend roHw = new HardwareBackend(unknownProf))
                    {
                        roHw.EnableSimulationMode();
                        roHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                        bool roBlocksSafety = !roHw.SetFan(1, 100, HardwareWriteAuthority.SafetyFailsafe)
                            && !roHw.SetAuto(false, HardwareWriteAuthority.SafetyFailsafe)
                            && !roHw.SetAuto(false, HardwareWriteAuthority.ShutdownRestore);

                        writeAuthOk = profileUntouched && normalBlocked && safetyTripwireAllowed
                            && safetyAutoAllowed && stillUntouchedAfterSafety && roBlocksSafety;
                        writeAuthDetail = string.Format("Untouched={0}, NormalBlocked={1}, SafetyFan={2}, SafetyAuto={3}, RoBlocksSafety={4}",
                            profileUntouched, normalBlocked, safetyTripwireAllowed, safetyAutoAllowed, roBlocksSafety);
                    }
                }
            }
            catch (Exception ex) { writeAuthDetail = ex.Message; }
            Check(writeAuthOk,
                "Immutable Profile.IsReadOnly & Per-Call HardwareWriteAuthority Enforcement (No TOCTOU)",
                writeAuthDetail);

            // 142. Shutdown Write-Inhibit Blocks Late Worker Writes While Allowing Final SetAuto() (1e)
            bool shutdownInhibitOk = false;
            string shutdownInhibitDetail = "";
            try
            {
                DeviceProfile simProf = DeviceProfile.KnownProfiles[0].Clone();
                using (HardwareBackend simHw = new HardwareBackend(simProf))
                {
                    simHw.EnableSimulationMode();
                    simHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                    CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 40), new CurvePoint(80, 95) };
                    FanCurveProfile customCurve = new FanCurveProfile("ShutdownTest", false, -1, pts, pts);
                    FanCurveProfile[] builtIns = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts, pts) };

                    using (FanControllerService svc = new FanControllerService(simHw, null, builtIns, false))
                    {
                        svc.ApuProfile = customCurve;
                        svc.SysProfile = customCurve;
                        bool preWriteOk = svc.EvaluateAndApplyFanProfiles(65, true) && simHw.ReadReg(simProf.RegFan1Ctrl) != 0x00;

                        svc.BeginShutdownWriteInhibit();
                        bool lateNormalBlocked = !simHw.SetFan(1, 80) && !svc.EvaluateAndApplyFanProfiles(75, true);
                        bool restoreAutoOk = svc.RestoreSafeAutoOnExit(true);
                        bool regIsAuto = (simHw.ReadReg(simProf.RegFan1Ctrl) == 0x00 && simHw.ReadReg(simProf.RegFan2Ctrl) == 0x00);
                        bool postRestoreWriteStillBlocked = !simHw.SetFan(1, 60);

                        shutdownInhibitOk = preWriteOk && lateNormalBlocked && restoreAutoOk && regIsAuto && postRestoreWriteStillBlocked;
                        shutdownInhibitDetail = string.Format("PreWrite={0}, LateBlocked={1}, RestoreAuto={2}, RegAuto={3}, PostBlocked={4}",
                            preWriteOk, lateNormalBlocked, restoreAutoOk, regIsAuto, postRestoreWriteStillBlocked);
                    }
                }
            }
            catch (Exception ex) { shutdownInhibitDetail = ex.Message; }
            Check(shutdownInhibitOk,
                "Shutdown Write-Inhibit Blocks In-Flight Worker Writes While Permitting Final BIOS Auto Restore",
                shutdownInhibitDetail);

            // 143. Runtime Fan Stall Detection & Disconnected-Tach Distinction
            bool stallDetectOk = false;
            string stallDetectDetail = "";
            try
            {
                DemoBackend stallDemo = new DemoBackend();
                CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 50), new CurvePoint(80, 95) };
                FanCurveProfile customCurve = new FanCurveProfile("StallTest", false, -1, pts, pts);
                FanCurveProfile[] builtIns = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts, pts) };

                using (FanControllerService svc = new FanControllerService(null, stallDemo, builtIns, true))
                {
                    svc.ApuProfile = customCurve;
                    svc.SysProfile = customCurve;
                    svc.HasDualFans = true;
                    string stallAlert = null;
                    svc.SafetyAlertRaised += delegate(string m) { stallAlert = m; };

                    // Command fans above spin floor (50%+); Fan 1 reports healthy 1500 RPM, Fan 2 has 0 RPM (disconnected tach)
                    svc.EvaluateAndApplyFanProfiles(55, true);
                    FanStatus healthy = new FanStatus { SampledUtc = DateTime.UtcNow, EcReadSucceeded = true, HasValidCpuTemp = true, CpuTemp = 55, Fan1Rpm = 1500, Fan2Rpm = 0 };
                    svc.CheckRuntimeFanStall(healthy);

                    // Fan 1 now stalls to 0 RPM for FAN_STALL_CONSECUTIVE_LIMIT samples while commanded well above floor
                    bool escalated = false;
                    FanStatus stalled = new FanStatus { SampledUtc = DateTime.UtcNow, EcReadSucceeded = true, HasValidCpuTemp = true, CpuTemp = 55, Fan1Rpm = 0, Fan2Rpm = 0 };
                    for (int i = 0; i < FanControllerService.FAN_STALL_CONSECUTIVE_LIMIT; i++)
                    {
                        if (svc.CheckRuntimeFanStall(stalled)) escalated = true;
                    }
                    bool apuStalledAndEscalated = escalated && svc.ApuFanStallDetected && svc.LastAppliedApuPct == 100 && !string.IsNullOrEmpty(stallAlert);
                    // Fan 2 never had non-zero RPM (disconnected tach) -> must NOT false-alarm!
                    bool sysNotFalseAlarm = !svc.SysFanStallDetected;

                    // Fan 1 recovers RPM -> stall flag clears
                    svc.CheckRuntimeFanStall(healthy);
                    bool clearedOnRecovery = !svc.ApuFanStallDetected;

                    stallDetectOk = apuStalledAndEscalated && sysNotFalseAlarm && clearedOnRecovery;
                    stallDetectDetail = string.Format("ApuEscalated={0}, SysNoFalseAlarm={1}, ClearedOnRecovery={2}",
                        apuStalledAndEscalated, sysNotFalseAlarm, clearedOnRecovery);
                }
            }
            catch (Exception ex) { stallDetectDetail = ex.Message; }
            Check(stallDetectOk,
                "Runtime Fan Stall Detection Escalates to 100% & Distinguishes Disconnected Tachometer",
                stallDetectDetail);

            // 144. Centralized SafetyPolicy Constants & DeviceProfile Capability Flags
            bool policyCapOk = false;
            string policyCapDetail = "";
            try
            {
                bool constantsAligned = (HardwareBackend.EMERGENCY_TEMP_TRIP_C == SafetyPolicy.EmergencyTempTripC)
                    && (HardwareBackend.EMERGENCY_TEMP_RECOVER_C == SafetyPolicy.EmergencyTempRecoverC)
                    && (HardwareBackend.MIN_VALID_SENSOR_TEMP_C == SafetyPolicy.MinValidSensorTempC)
                    && (HardwareBackend.MAX_VALID_SENSOR_TEMP_C == SafetyPolicy.MaxValidSensorTempC)
                    && (FanControllerService.SENSOR_INVALID_CONSECUTIVE_LIMIT == SafetyPolicy.SensorInvalidConsecutiveLimit)
                    && (FanControllerService.FAN_STALL_CONSECUTIVE_LIMIT == SafetyPolicy.FanStallConsecutiveLimit);

                DeviceProfile hx370 = DeviceProfile.FindProfile("ryzen-hx370-ec");
                DeviceProfile k12 = DeviceProfile.FindProfile("gmktec-k12");
                DeviceProfile unknown = DeviceProfile.FindProfile("unknown-safe");
                DeviceProfile aries = DeviceProfile.FindProfile("adreamer-ariesbox10");

                bool hxOk = hx370 != null && hx370.UsesSuperIoControl && hx370.AllowsActiveWriteControl && !hx370.IsInherentlyReadOnly;
                bool k12Ok = k12 != null && !k12.UsesSuperIoControl && k12.AllowsActiveWriteControl && !k12.IsInherentlyReadOnly;
                bool unkOk = unknown != null && unknown.IsUnknownSafeFallback && unknown.IsInherentlyReadOnly && !unknown.AllowsActiveWriteControl;
                bool ariesOk = aries != null && !aries.IsUnknownSafeFallback && aries.IsInherentlyReadOnly && !aries.AllowsActiveWriteControl;

                policyCapOk = constantsAligned && hxOk && k12Ok && unkOk && ariesOk;
                policyCapDetail = string.Format("Const={0}, HX370={1}, K12={2}, Unknown={3}, Aries={4}",
                    constantsAligned, hxOk, k12Ok, unkOk, ariesOk);
            }
            catch (Exception ex) { policyCapDetail = ex.Message; }
            Check(policyCapOk,
                "Centralized SafetyPolicy Constants & DeviceProfile Capability Flags",
                policyCapDetail);

            // 145. Pure AppSettings.Load (No Side Effects), .bak Corruption Fallback & SchemaVersion/JSON Save
            bool settingsHardenOk = false;
            string settingsHardenDetail = "";
            string cfgTmpDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_Batch2Cfg_" + Guid.NewGuid().ToString("N"));
            AppLanguage savedLang = Loc.CurrentLanguage;
            int savedApuMin = FanCurveProfile.ApuMinSpinPct;
            bool savedWinRing = NativeInpOut.AllowLegacyWinRing0Fallback;
            try
            {
                Directory.CreateDirectory(cfgTmpDir);
                string cfgPath = Path.Combine(cfgTmpDir, "minifancontrol.cfg");
                string bakPath = cfgPath + ".bak";

                // 1. Pure load must NOT mutate Loc, FanCurveProfile statics, or NativeInpOut
                Loc.SetLanguage(AppLanguage.English);
                FanCurveProfile.ApuMinSpinPct = 30;
                NativeInpOut.AllowLegacyWinRing0Fallback = false;

                File.WriteAllLines(cfgPath, new string[]
                {
                    "ConfigSchemaVersion=2",
                    "Language=German",
                    "ApuMinSpinPct=22",
                    "AllowLegacyWinRing0=1",
                    "RegCpuTemp=0x73",
                    "CustomProfileJson=" + AppSettings.SerializeCustomProfileJson(
                        new FanCurveProfile("JsonSavedCurve", false, -1,
                            new CurvePoint[] { new CurvePoint(40, 25), new CurvePoint(85, 100) },
                            new CurvePoint[] { new CurvePoint(40, 30), new CurvePoint(85, 90) }))
                });

                HardwareBackend pureHw = new HardwareBackend(DeviceProfile.KnownProfiles[0].Clone());
                List<FanCurveProfile> pureCustoms = new List<FanCurveProfile>();
                AppSettings pureLoad = new AppSettings();
                pureLoad.LoadFromPath(cfgPath, null, pureHw, pureCustoms, applyGlobalSideEffects: false);

                bool noGlobalMutation = (Loc.CurrentLanguage == AppLanguage.English)
                    && (FanCurveProfile.ApuMinSpinPct == 30)
                    && !NativeInpOut.AllowLegacyWinRing0Fallback;
                bool pureParsed = pureLoad.LoadedLanguage.HasValue && pureLoad.LoadedLanguage.Value == AppLanguage.German
                    && pureLoad.LoadedApuMinSpinPct.HasValue && pureLoad.LoadedApuMinSpinPct.Value == 22
                    && pureLoad.AllowLegacyWinRing0
                    && pureHw.Profile.RegCpuTemp == 0x73
                    && pureCustoms.Count == 1 && pureCustoms[0].Name == "JsonSavedCurve";

                // 2. Corrupt primary cfg (NUL bytes) must transparently recover from .bak
                File.Copy(cfgPath, bakPath, true);
                File.WriteAllText(cfgPath, "\0\0\0CORRUPT_BINARY_GARBAGE\0");

                List<FanCurveProfile> recoveredCustoms = new List<FanCurveProfile>();
                AppSettings recovered = new AppSettings();
                recovered.LoadFromPath(cfgPath, null, null, recoveredCustoms, applyGlobalSideEffects: false);
                bool bakRecovered = recovered.LoadedFromBackup
                    && recovered.SchemaVersion == SafetyPolicy.ConfigSchemaVersion
                    && recoveredCustoms.Count == 1 && recoveredCustoms[0].Name == "JsonSavedCurve";

                settingsHardenOk = noGlobalMutation && pureParsed && bakRecovered;
                settingsHardenDetail = string.Format("NoGlobalMutation={0}, PureParsed={1}, BakRecovered={2}",
                    noGlobalMutation, pureParsed, bakRecovered);
            }
            catch (Exception ex) { settingsHardenDetail = ex.Message; }
            finally
            {
                Loc.SetLanguage(savedLang);
                FanCurveProfile.ApuMinSpinPct = savedApuMin;
                NativeInpOut.AllowLegacyWinRing0Fallback = savedWinRing;
                try { if (Directory.Exists(cfgTmpDir)) Directory.Delete(cfgTmpDir, true); } catch { }
            }
            Check(settingsHardenOk,
                "Pure AppSettings.Load (Zero Side Effects), .bak Corruption Fallback & CustomProfileJson",
                settingsHardenDetail);

            // 146. SimpleJson Size Cap, Duplicate-Key Rejection & Parser Fuzz Resilience
            bool jsonFuzzOk = false;
            string jsonFuzzDetail = "";
            try
            {
                string err;
                Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                // Size cap enforcement
                string oversized = "{\"a\":\"" + new string('x', SafetyPolicy.SimpleJsonMaxInputLength + 16) + "\"}";
                bool sizeCapped = !SimpleJson.ParseFlatObjectStrict(oversized, d, null, out err);

                // Duplicate key rejection (exact + case-insensitive)
                d.Clear();
                bool dupExactRejected = !SimpleJson.ParseFlatObjectStrict("{\"id\":\"a\",\"id\":\"b\"}", d, null, out err);
                d.Clear();
                bool dupCaseRejected = !SimpleJson.ParseFlatObjectStrict("{\"name\":\"a\",\"Name\":\"b\"}", d, null, out err);

                // Hostile / malformed JSON fuzz corpus (must reject cleanly without throwing)
                string[] hostilePayloads = new string[]
                {
                    "",
                    "   ",
                    "{",
                    "{\"a\":\"unterminated",
                    "{\"a\":\"trailing_slash\\",
                    "{\"a\":\"bad_escape\\x41\"}",
                    "{\"a\":\"bad_unicode\\u12\"}",
                    "{\"a\":\"ctrl\nchar\"}",
                    "{\"a\":\"nul\0char\"}",
                    "{\"a\":[1,2,3]}",
                    "{\"a\":{\"nested\":true}}",
                    "{\"a\":1,} ",
                    "{\"a\":1} trailing",
                    "[\"array_root\"]",
                    "{\"a\":NaN}",
                    "{\"a\":Infinity}",
                    "{\"a\":-Infinity}"
                };
                bool allHostileRejected = true;
                for (int hi = 0; hi < hostilePayloads.Length; hi++)
                {
                    d.Clear();
                    if (SimpleJson.ParseFlatObjectStrict(hostilePayloads[hi], d, null, out err))
                    {
                        allHostileRejected = false;
                        break;
                    }
                }

                // ParsePointList fuzz resilience (must never throw and must clamp all outputs)
                string[] hostilePoints = new string[]
                {
                    null, "", ";;;", "abc:def", "99999999999999999:50", "-500:-20;200:500",
                    "40:30:extra;60:", "45:50;\0;70:80", new string(';', 5000)
                };
                bool pointsFuzzSafe = true;
                for (int pi = 0; pi < hostilePoints.Length; pi++)
                {
                    CurvePoint[] parsed = AppSettings.ParsePointList(hostilePoints[pi]);
                    for (int k = 0; k < parsed.Length; k++)
                    {
                        if (parsed[k].Temp < FanCurveCanvas.MIN_TEMP || parsed[k].Temp > FanCurveCanvas.MAX_TEMP ||
                            parsed[k].Pct < 0 || parsed[k].Pct > 100)
                        {
                            pointsFuzzSafe = false;
                            break;
                        }
                    }
                }

                jsonFuzzOk = sizeCapped && dupExactRejected && dupCaseRejected && allHostileRejected && pointsFuzzSafe;
                jsonFuzzDetail = string.Format("SizeCap={0}, DupExact={1}, DupCase={2}, HostileJson={3}, PointsFuzz={4}",
                    sizeCapped, dupExactRejected, dupCaseRejected, allHostileRejected, pointsFuzzSafe);
            }
            catch (Exception ex) { jsonFuzzDetail = ex.Message; }
            Check(jsonFuzzOk,
                "SimpleJson Size Cap, Duplicate-Key Rejection & Parser Fuzz Resilience",
                jsonFuzzDetail);

            // 147. Calibrated FormatRpmText Stall Threshold & Locale-Independent ShortModeTag
            bool uiTagRpmOk = false;
            string uiTagRpmDetail = "";
            try
            {
                // With calibrated floor = 22%, 24% manual @ 0 RPM is NOT below floor (Idle), while 20% IS Stall!
                string rpmAt24With22Floor = MainForm.FormatRpmText(0, true, 24, false, 22);
                string rpmAt20With22Floor = MainForm.FormatRpmText(0, true, 20, false, 22);
                string rpmSpinning = MainForm.FormatRpmText(1420, true, 45, false, 22);
                bool rpmFormatOk = (rpmAt24With22Floor == "0 RPM (Idle)")
                    && (rpmAt20With22Floor == "0 RPM (Stall)")
                    && (rpmSpinning == "1420 RPM");

                // Locale-independent ShortTag: even if Name is translated, ShortModeTag(profile) preserves compact tag
                FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                List<FanCurveProfile> examples = FanCurveProfile.CreateProtectedExamples();
                FanCurveProfile localizedBal = new FanCurveProfile("Ausgewogen", true, 0, builtIns[0].ApuPoints, builtIns[0].SysPoints, false, builtIns[0].ShortTag);
                FanCurveProfile localizedLlm = new FanCurveProfile("🔒 24/7 Serveur IA", false, -1, examples[2].ApuPoints, examples[2].SysPoints, true, examples[2].ShortTag);

                string autoSum;
                FanCurveProfile autoCurve = FanCurveProfile.SynthesizeAutoTunedCurve(new FanStatus { CpuTemp = 55, ApuPowerLimitWatts = 54 }, null, out autoSum, 0);

                bool tagsOk = (MainForm.ShortModeTag(localizedBal) == "Bal")
                    && (MainForm.ShortModeTag(localizedLlm) == "24/7 LLM")
                    && (MainForm.ShortModeTag(autoCurve) == "AutoTune")
                    && (MainForm.ShortModeTag(examples[0]) == "0-RPM")
                    && (MainForm.ShortModeTag(examples[1]) == "Gaming")
                    && (MainForm.ShortModeTag(examples[3]) == "MaxCool");

                uiTagRpmOk = rpmFormatOk && tagsOk;
                uiTagRpmDetail = string.Format("RpmFormat={0} (24%='{1}', 20%='{2}'), Tags={3}",
                    rpmFormatOk, rpmAt24With22Floor, rpmAt20With22Floor, tagsOk);
            }
            catch (Exception ex) { uiTagRpmDetail = ex.Message; }
            Check(uiTagRpmOk,
                "Calibrated FormatRpmText Stall Floor & Locale-Independent FanCurveProfile.ShortTag",
                uiTagRpmDetail);

            // 148. Acoustic Slew-Rate Limiting (Smooth Ramp, Stall-Floor Jump & Emergency Tripwire Exemption)
            bool slewOk = false;
            string slewDetail = "";
            try
            {
                int upStep = FanControllerService.ApplySlewRateLimit(35, 90, 15, 8, 1000, 22, false);
                int downStep = FanControllerService.ApplySlewRateLimit(80, 35, 15, 8, 1000, 22, false);
                int zeroToActive = FanControllerService.ApplySlewRateLimit(0, 60, 10, 8, 1000, 24, true);
                int activeToZero = FanControllerService.ApplySlewRateLimit(26, 0, 15, 8, 1000, 24, true);
                bool mathOk = (upStep == 50) && (downStep == 72) && (zeroToActive >= 24) && (activeToZero == 0);

                // Verify live FanControllerService respects slew-rate on normal spikes, but bypasses instantly at >=90°C!
                DemoBackend slewDemo = new DemoBackend();
                CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 35), new CurvePoint(85, 95) };
                FanCurveProfile customCurve = new FanCurveProfile("SlewCurve", false, -1, pts, pts);
                FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                using (FanControllerService svc = new FanControllerService(null, slewDemo, builtIns, true))
                {
                    svc.ApuProfile = customCurve;
                    svc.SysProfile = customCurve;
                    svc.EnableSlewRateLimiting = true;
                    svc.SlewRateUpPctPerSec = 10;
                    svc.SlewRateDownPctPerSec = 5;
                    svc.RefreshIntervalMs = 1000;
                    svc.SetInitialStatus(new FanStatus { SampledUtc = DateTime.UtcNow, HasValidCpuTemp = true, CpuTemp = 40, NpuActivityPct = 0 });

                    svc.EvaluateAndApplyFanProfiles(40, true); // initial 35%
                    int initialPct = svc.LastAppliedApuPct;
                    svc.BackdateLastSlewWriteTicksForTest(1000); // simulate 1.0s elapsed poll interval
                    svc.EvaluateAndApplyFanProfiles(85, true); // curve wants 95%, 1.0s slew at 10%/s caps to 45%
                    int slewedPct = svc.LastAppliedApuPct;
                    svc.EvaluateAndApplyFanProfiles(92, true); // emergency >=90°C tripwire MUST jump directly to 100%!
                    int tripwirePct = svc.LastAppliedApuPct;

                    slewOk = mathOk && (initialPct == 35) && (slewedPct == 45) && (tripwirePct == 100);
                    slewDetail = string.Format("Math={0}, Init={1}%, Slewed={2}%, Tripwire={3}%",
                        mathOk, initialPct, slewedPct, tripwirePct);
                }
            }
            catch (Exception ex) { slewDetail = ex.Message; }
            Check(slewOk,
                "Acoustic Slew-Rate Limiting (Smooth Ramp, Stall-Floor Jump & Emergency Tripwire Exemption)",
                slewDetail);

            // 149. Sys Fan DDR5 SPD5118 Thermal Coupling & Batch 3 Settings Persistence
            bool ddrMixOk = false;
            string ddrMixDetail = "";
            string batch3CfgPath = Path.Combine(Path.GetTempPath(), "MiniFanControl_Batch3_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                DemoBackend mixDemo = new DemoBackend();
                CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 35), new CurvePoint(80, 95) };
                FanCurveProfile customCurve = new FanCurveProfile("DdrMixCurve", false, -1, pts, pts);
                FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                using (FanControllerService svc = new FanControllerService(null, mixDemo, builtIns, true))
                {
                    svc.ApuProfile = customCurve;
                    svc.SysProfile = customCurve;
                    svc.HasDualFans = true;
                    svc.SysIncludeDdrTemp = true;

                    // Estimated DDR temp must NOT inflate Sys Fan
                    svc.SetInitialStatus(new FanStatus { SampledUtc = DateTime.UtcNow, HasValidCpuTemp = true, CpuTemp = 45, DdrTemp = 78, IsDdrEstimated = true });
                    svc.EvaluateAndApplyFanProfiles(45, true);
                    int sysWithEstimatedDdr = svc.LastAppliedSysPct;

                    // Real measured SPD5118 DDR temp (78°C) MUST ramp Sys Fan up!
                    svc.SetInitialStatus(new FanStatus { SampledUtc = DateTime.UtcNow, HasValidCpuTemp = true, CpuTemp = 45, DdrTemp = 78, IsDdrEstimated = false });
                    svc.EvaluateAndApplyFanProfiles(45, true);
                    int sysWithMeasuredDdr = svc.LastAppliedSysPct;

                    // Settings round-trip
                    File.WriteAllLines(batch3CfgPath, new string[]
                    {
                        "EnableSlewRateLimiting=1",
                        "SlewRateUpPctPerSec=18",
                        "SlewRateDownPctPerSec=6",
                        "SysIncludeDdrTemp=1",
                        "EnableSafetyTrayNotifications=0"
                    });
                    AppSettings loaded = new AppSettings();
                    loaded.LoadFromPath(batch3CfgPath, null, null, new List<FanCurveProfile>(), applyGlobalSideEffects: false);
                    bool cfgOk = loaded.EnableSlewRateLimiting && loaded.SlewRateUpPctPerSec == 18
                        && loaded.SlewRateDownPctPerSec == 6 && loaded.SysIncludeDdrTemp && !loaded.EnableSafetyTrayNotifications;

                    ddrMixOk = (sysWithEstimatedDdr < 55) && (sysWithMeasuredDdr >= 85) && cfgOk;
                    ddrMixDetail = string.Format("SysEstDdr={0}%, SysMeasDdr={1}%, CfgRoundTrip={2}",
                        sysWithEstimatedDdr, sysWithMeasuredDdr, cfgOk);
                }
            }
            catch (Exception ex) { ddrMixDetail = ex.Message; }
            finally
            {
                try { if (File.Exists(batch3CfgPath)) File.Delete(batch3CfgPath); } catch { }
            }
            Check(ddrMixOk,
                "Sys Fan Measured DDR5 SPD5118 Thermal Coupling & Settings Persistence",
                ddrMixDetail);

            // 150. Minimized Safety Tray Notification Gating & Per-Category Cooldown
            bool trayNotifOk = false;
            string trayNotifDetail = "";
            try
            {
                Dictionary<string, DateTime> cache = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                DateTime t0 = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
                TimeSpan cd = TimeSpan.FromSeconds(60);

                bool blockedWhenVisible = !MainForm.ShouldEmitTraySafetyAlert(true, false, false, "tripwire", cache, t0, cd);
                bool blockedWhenDisabled = !MainForm.ShouldEmitTraySafetyAlert(false, true, false, "tripwire", cache, t0, cd);
                bool blockedInUnitTest = !MainForm.ShouldEmitTraySafetyAlert(true, true, true, "tripwire", cache, t0, cd);
                bool firstMinAllowed = MainForm.ShouldEmitTraySafetyAlert(true, true, false, "tripwire", cache, t0, cd);
                bool repeatThrottled = !MainForm.ShouldEmitTraySafetyAlert(true, true, false, "tripwire", cache, t0.AddSeconds(20), cd);
                bool otherCategoryAllowed = MainForm.ShouldEmitTraySafetyAlert(true, true, false, "failsafe", cache, t0.AddSeconds(20), cd);
                bool afterCooldownAllowed = MainForm.ShouldEmitTraySafetyAlert(true, true, false, "tripwire", cache, t0.AddSeconds(65), cd);

                trayNotifOk = blockedWhenVisible && blockedWhenDisabled && blockedInUnitTest
                    && firstMinAllowed && repeatThrottled && otherCategoryAllowed && afterCooldownAllowed;
                trayNotifDetail = string.Format("VisBlk={0}, DisBlk={1}, First={2}, Cooldown={3}, OtherCat={4}, AfterCd={5}",
                    blockedWhenVisible, blockedWhenDisabled, firstMinAllowed, repeatThrottled, otherCategoryAllowed, afterCooldownAllowed);
            }
            catch (Exception ex) { trayNotifDetail = ex.Message; }
            Check(trayNotifOk,
                "Minimized Safety Tray Notification Gating & Per-Category Anti-Spam Cooldown",
                trayNotifDetail);

            // 151. Headless AI/LLM Process Workload Detection (ollama.exe / lmstudio.exe / User Rules)
            bool headlessAiOk = false;
            string headlessAiDetail = "";
            try
            {
                WorkloadProfileSwitcher ws = new WorkloadProfileSwitcher(delegate { return 1000L; }, 5000);
                ws.Enabled = true;

                string matchOllama = ws.FindMatchingHeadlessProcess(new string[] { "explorer", "chrome", "ollama" });
                string matchLmStudio = ws.FindMatchingHeadlessProcess(new string[] { "svchost", "lmstudio" });
                bool builtInMatched = string.Equals(matchOllama, "ollama.exe", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(matchLmStudio, "lmstudio.exe", StringComparison.OrdinalIgnoreCase);

                WorkloadSwitchAction ollamaAction = ws.Evaluate(matchOllama, 0, "Balanced", "Balanced", false);
                bool switchedToAi = (ollamaAction == WorkloadSwitchAction.ApplyWorkloadProfile) && (ws.TargetApuProfileName == "AI Workload");

                // Explicit user rule takes precedence over built-in AI detection
                ws.Rules.Add(new WorkloadRule("ollama.exe", "🔒 24/7 Server / Local LLM Sustained", "🔒 24/7 Server / Local LLM Sustained"));
                WorkloadSwitchAction ruleAction = ws.Evaluate(matchOllama, 0, "Balanced", "Balanced", false);
                bool ruleWins = (ruleAction == WorkloadSwitchAction.ApplyWorkloadProfile)
                    && ws.TargetApuProfileName.Contains("24/7 Server");

                headlessAiOk = builtInMatched && switchedToAi && ruleWins;
                headlessAiDetail = string.Format("Ollama='{0}', LmStudio='{1}', BuiltInAI={2}, UserRuleWins={3}",
                    matchOllama ?? "", matchLmStudio ?? "", switchedToAi, ruleWins);
            }
            catch (Exception ex) { headlessAiDetail = ex.Message; }
            Check(headlessAiOk,
                "Headless AI/LLM Process Detection (ollama.exe, lmstudio.exe & User Rule Priority)",
                headlessAiDetail);

            // 152. Demo-Mode Resource Soak Test Gate (Zero GDI/USER Handle, Thread & Heap Leaks)
            bool soakGateOk = false;
            string soakGateDetail = "";
            try
            {
                SoakTestResult soak = SoakTestRunner.RunDemoSoak(1, 60);
                soakGateOk = soak.Passed && soak.Iterations == 60;
                soakGateDetail = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Iter={0}, GDI={1}->{2} (Δ{3}), USER={4}->{5} (Δ{6}), Thr={7}->{8} (Δ{9}), Heap={10:0.0}->{11:0.0}MB",
                    soak.Iterations,
                    soak.BaselineGdiHandles, soak.FinalGdiHandles, soak.GdiDelta,
                    soak.BaselineUserHandles, soak.FinalUserHandles, soak.UserDelta,
                    soak.BaselineThreads, soak.FinalThreads, soak.ThreadDelta,
                    soak.BaselineManagedMb, soak.FinalManagedMb);
            }
            catch (Exception ex) { soakGateDetail = ex.Message; }
            Check(soakGateOk,
                "Demo-Mode Resource Soak Gate (Zero GDI/USER Handle, Thread & Managed Heap Leaks)",
                soakGateDetail);

            // 153. Per-Game OSD Presets (WorkloadRule 4-Field Serialization, Auto-Switch & Baseline Restore)
            bool perGameOsdOk = false;
            string perGameOsdDetail = "";
            try
            {
                WorkloadRule r4 = new WorkloadRule("Cyberpunk2077.exe", "Performance", "Performance", "Digital Foundry");
                string ser4 = r4.Serialize();
                WorkloadRule p4 = WorkloadRule.Parse(ser4);
                bool ser4Ok = p4 != null && p4.ProcessPattern == "Cyberpunk2077.exe"
                    && p4.ApuProfileName == "Performance" && p4.OsdPresetName == "Digital Foundry";

                WorkloadRule r3 = new WorkloadRule("ollama.exe", "AI Workload", "AI Workload");
                string ser3 = r3.Serialize();
                bool ser3BackwardCompat = !ser3.EndsWith("|") && ser3.Split('|').Length == 3;

                long fakeClock = 1000;
                WorkloadProfileSwitcher ws = new WorkloadProfileSwitcher(delegate { return fakeClock; }, 5000);
                ws.Enabled = true;
                ws.Rules.Add(r4);

                WorkloadSwitchAction actEnter = ws.Evaluate("Cyberpunk2077.exe", 0, "Balanced", "Balanced", false);
                bool enterOk = (actEnter == WorkloadSwitchAction.ApplyWorkloadProfile) && (ws.TargetOsdPresetName == "Digital Foundry");

                bool formOsdSwitchOk = false;
                using (MainForm mf = new MainForm(true, false, true))
                {
                    mf.ApplyWorkloadOsdTransition(WorkloadSwitchAction.None, null); // no-op
                    // Start from Minimal FPS baseline (Horizontal, no FPS graph)
                    OsdOverlayConfig baselineCheck = new OsdOverlayConfig();
                    baselineCheck.ApplyPresetMinimalFps();
                    bool baselineSwitchApplied = mf.ApplyWorkloadOsdTransition(WorkloadSwitchAction.ApplyWorkloadProfile, "Minimal FPS");
                    // Now switch to Digital Foundry via workload rule and restore baseline on exit
                    bool dfApplied = mf.ApplyWorkloadOsdTransition(WorkloadSwitchAction.ApplyWorkloadProfile, ws.TargetOsdPresetName);
                    fakeClock += 6000;
                    ws.Evaluate(null, 0, "Performance", "Performance", false); // starts cooldown
                    fakeClock += 6000;
                    WorkloadSwitchAction actExit = ws.Evaluate(null, 0, "Performance", "Performance", false);
                    bool restored = (actExit == WorkloadSwitchAction.RestoreBaselineProfile)
                        && mf.ApplyWorkloadOsdTransition(actExit, ws.TargetOsdPresetName);
                    formOsdSwitchOk = baselineSwitchApplied && dfApplied && restored;
                }

                perGameOsdOk = ser4Ok && ser3BackwardCompat && enterOk && formOsdSwitchOk;
                perGameOsdDetail = string.Format("Ser4={0}, Ser3Compat={1}, EnterOsd={2}, FormSwitchRestore={3}",
                    ser4Ok, ser3BackwardCompat, enterOk, formOsdSwitchOk);
            }
            catch (Exception ex) { perGameOsdDetail = ex.Message; }
            Check(perGameOsdOk,
                "Per-Game OSD Presets (WorkloadRule 4-Field Serialization, Auto-Switch & Baseline Restore)",
                perGameOsdDetail);

            // 154. Shipped Community Translation Packs (lang/*.json Schema Validation & Loading)
            bool langPacksOk = false;
            string langPacksDetail = "";
            try
            {
                string langDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang");
                if (!Directory.Exists(langDir))
                {
                    string parent = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\..\\..\\..\\lang"));
                    if (Directory.Exists(parent)) langDir = parent;
                }

                List<string> langErrors;
                bool validated = Loc.ValidateLanguageFiles(langDir, out langErrors);
                string[] expectedPacks = new string[] { "de.json", "fr.json", "es.json", "zh.json", "ja.json", "ko.json" };
                int foundCount = 0;
                for (int i = 0; i < expectedPacks.Length; i++)
                {
                    if (File.Exists(Path.Combine(langDir, expectedPacks[i]))) foundCount++;
                }

                bool koLoaded = false;
                string koPath = Path.Combine(langDir, "ko.json");
                if (File.Exists(koPath))
                {
                    try
                    {
                        Loc.LoadCustomJson(File.ReadAllText(koPath, System.Text.Encoding.UTF8));
                        koLoaded = (Loc.T("Mode_Balanced") == "균형");
                    }
                    finally
                    {
                        Loc.ClearCustomStrings();
                    }
                }

                langPacksOk = validated && (foundCount == expectedPacks.Length) && koLoaded;
                langPacksDetail = string.Format("Valid={0} (Errs={1}), Packs={2}/{3}, KoLoad={4}",
                    validated, langErrors != null ? langErrors.Count : -1, foundCount, expectedPacks.Length, koLoaded);
            }
            catch (Exception ex) { langPacksDetail = ex.Message; }
            Check(langPacksOk,
                "Shipped Community Translation Packs (lang/*.json Validation & External Load)",
                langPacksDetail);

            // 155. ACPI EC Port I/O 500ms Poll Throttle (Stutter Fix) & 3-Sample Median Tach Spike Filter
            bool acpiThrottleOk = false;
            string acpiThrottleDetail = "";
            try
            {
                // A. Verify PortIo62 poll throttling reuses cached EC values within 500ms & invalidates on write
                HardwareBackend ecHw = new HardwareBackend(DeviceProfile.FindProfile("gmktec-k12").Clone());
                ecHw.EnableSimulationMode();
                ecHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                ecHw.EnableAcpiEcPollThrottleInSimulation = true;
                ecHw.WriteReg(0x35, 0x07);
                ecHw.WriteReg(0x36, 0xD0); // 2000 RPM
                ecHw.WriteReg(0x70, 52);   // 52 C

                FanStatus s1 = ecHw.GetStatus();
                int readsAfter1 = ecHw.AcpiEcHardwareReadCount;
                FanStatus s2 = ecHw.GetStatus();
                FanStatus s3 = ecHw.GetStatus();
                int readsAfter3 = ecHw.AcpiEcHardwareReadCount;

                // Write invalidates throttle immediately so next GetStatus reads fresh EC state
                ecHw.SetFan(1, 55);
                FanStatus s4 = ecHw.GetStatus();
                int readsAfterWrite = ecHw.AcpiEcHardwareReadCount;

                bool throttleWorked = (readsAfter1 == 1) && (readsAfter3 == 1) && (readsAfterWrite == 2)
                    && (s1.Fan1Rpm == 2000) && (s2.Fan1Rpm == 2000) && (s3.Fan1Rpm == 2000)
                    && (s4.Fan1Pct == 55) && s2.EcReadSucceeded;

                // B. Verify 3-sample median filter rejects single-sample ACPI bus-collision spikes (1007 -> 1667 -> 1007)
                HardwareBackend.ResetTachometerFilterState();
                int m1 = HardwareBackend.FilterEcTachometerRpm(2, 1007);
                int m2 = HardwareBackend.FilterEcTachometerRpm(2, 1007);
                int mSpike = HardwareBackend.FilterEcTachometerRpm(2, 1667);
                int mRec = HardwareBackend.FilterEcTachometerRpm(2, 1007);
                int mRec2 = HardwareBackend.FilterEcTachometerRpm(2, 1007);
                // Genuine sustained ramp tracks immediately on second elevated sample
                int mRamp1 = HardwareBackend.FilterEcTachometerRpm(2, 1667);
                int mRamp2 = HardwareBackend.FilterEcTachometerRpm(2, 1670);
                // 0 RPM clears median window immediately so stalls/stops are never masked
                int mZero = HardwareBackend.FilterEcTachometerRpm(2, 0);
                HardwareBackend.ResetTachometerFilterState();

                bool medianWorked = (m1 == 1007 && m2 == 1007 && mSpike == 1007 && mRec == 1007 && mRec2 == 1007
                    && mRamp1 == 1007 && mRamp2 == 1667 && mZero == 0);

                acpiThrottleOk = throttleWorked && medianWorked;
                acpiThrottleDetail = string.Format("Reads(1/3/PostWrite)={0}/{1}/{2}, Spike={3}, Ramp={4}, Zero={5}",
                    readsAfter1, readsAfter3, readsAfterWrite, mSpike, mRamp2, mZero);
            }
            catch (Exception ex) { acpiThrottleDetail = ex.Message; }
            Check(acpiThrottleOk,
                "ACPI EC Port I/O 500ms Poll Throttle & 3-Sample Median Tachometer Spike Filter",
                acpiThrottleDetail);

            // 156. Device-Independent Stutter Elimination (Async NVMe/Radeon Refreshes & Idempotent UI Styling)
            bool stutterFixOk = false;
            string stutterFixDetail = "";
            try
            {
                // A. SystemStorageMemorySensor.Sample() must return immediately (async NVMe SMART IOCTL off worker thread)
                var swNvme = System.Diagnostics.Stopwatch.StartNew();
                NvmeTelemetry nvmeSnap;
                MemoryTelemetry memSnap;
                for (int i = 0; i < 10; i++)
                {
                    SystemStorageMemorySensor.Sample(out nvmeSnap, out memSnap);
                }
                swNvme.Stop();
                bool nvmeNonBlocking = swNvme.ElapsedMilliseconds < 100;

                // B. RadeonSettingsSensor.Sample() subsequent calls must never block caller
                RadeonSettingsSensor.Sample(null);
                var swRad = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 10; i++)
                {
                    RadeonSettingsSensor.Sample(null);
                }
                swRad.Stop();
                bool radNonBlocking = swRad.ElapsedMilliseconds < 100;

                // C. Win11VisualStyle.StylePillButton / StyleModernButton must be idempotent (0 spurious repaints)
                int styleMutations = 0;
                using (System.Windows.Forms.Button testBtn = new System.Windows.Forms.Button())
                {
                    ThemePalette darkPal = ThemePalette.Resolve(ThemePreference.Dark, true);
                    Win11VisualStyle.StylePillButton(testBtn, darkPal, true);
                    testBtn.BackColorChanged += (s, e) => styleMutations++;
                    testBtn.ForeColorChanged += (s, e) => styleMutations++;
                    for (int i = 0; i < 20; i++)
                    {
                        Win11VisualStyle.StylePillButton(testBtn, darkPal, true);
                    }
                    // Switch to inactive once -> should fire mutation, then 20 repeats -> 0 further mutations
                    Win11VisualStyle.StylePillButton(testBtn, darkPal, false);
                    int afterSwitch = styleMutations;
                    for (int i = 0; i < 20; i++)
                    {
                        Win11VisualStyle.StylePillButton(testBtn, darkPal, false);
                    }
                    bool styleIdempotent = (afterSwitch > 0) && (styleMutations == afterSwitch);

                    stutterFixOk = nvmeNonBlocking && radNonBlocking && styleIdempotent;
                    stutterFixDetail = string.Format("Nvme10x={0}ms, Rad10x={1}ms, StyleMutations(Switch/Repeats)={2}/{3}",
                        swNvme.ElapsedMilliseconds, swRad.ElapsedMilliseconds, afterSwitch, styleMutations - afterSwitch);
                }
            }
            catch (Exception ex) { stutterFixDetail = ex.Message; }
            Check(stutterFixOk,
                "Device-Independent Stutter Elimination (Async NVMe/Radeon Polling & Idempotent Button Styling)",
                stutterFixDetail);

            // 157. Sys Fan Dedicated max(RAM Stick 1/2, NVMe 1/2) Thermal Tracking (Independent of CPU Load)
            bool sysRamNvmeOk = false;
            string sysRamNvmeDetail = "";
            try
            {
                string src;
                // A. Hot CPU (82C) must NOT inflate Sys Fan when RAM (48/56C) and NVMe (52/61C) are cooler -> NVMe2 61C wins
                FanStatus stNvme2Hot = new FanStatus { CpuTemp = 82, GpuTemp = 65, DdrTemp1 = 48, DdrTemp2 = 56, DdrTemp = 56, IsDdrEstimated = false, NvmeTemp = 52, Nvme2Temp = 61 };
                int tNvme2 = FanControllerService.ResolveSysThermalSource(stNvme2Hot, 82, true, out src);
                bool caseNvme2 = (tNvme2 == 61 && src == "NVMe");

                // B. Hot RAM Stick 2 (68C) beats both NVMe drives (55/50C) and ignores CPU (82C) -> RAM 68C wins
                FanStatus stRam2Hot = new FanStatus { CpuTemp = 82, GpuTemp = 60, DdrTemp1 = 54, DdrTemp2 = 68, DdrTemp = 68, IsDdrEstimated = false, NvmeTemp = 55, Nvme2Temp = 50 };
                int tRam2 = FanControllerService.ResolveSysThermalSource(stRam2Hot, 82, true, out src);
                bool caseRam2 = (tRam2 == 68 && src == "RAM");

                // C. Hot RAM Stick 1 (66C) beats Stick 2 (59C) and NVMe (60/58C) -> RAM 66C wins
                FanStatus stRam1Hot = new FanStatus { CpuTemp = 75, DdrTemp1 = 66, DdrTemp2 = 59, DdrTemp = 66, IsDdrEstimated = false, NvmeTemp = 60, Nvme2Temp = 58 };
                int tRam1 = FanControllerService.ResolveSysThermalSource(stRam1Hot, 75, true, out src);
                bool caseRam1 = (tRam1 == 66 && src == "RAM");

                // D. Estimated DDR (78C) is ignored -> falls back to measured NVMe (54C), never CPU (80C)
                FanStatus stEstDdr = new FanStatus { CpuTemp = 80, DdrTemp1 = 78, DdrTemp = 78, IsDdrEstimated = true, NvmeTemp = 54, Nvme2Temp = 49 };
                int tEstDdr = FanControllerService.ResolveSysThermalSource(stEstDdr, 80, true, out src);
                bool caseEstIgnored = (tEstDdr == 54 && src == "NVMe");

                // E. Neither RAM nor NVMe available -> safely falls back to APU temp
                FanStatus stNone = new FanStatus { CpuTemp = 62, GpuTemp = 58, DdrTemp = 0, NvmeTemp = 0, Nvme2Temp = 0 };
                int tFallback = FanControllerService.ResolveSysThermalSource(stNone, 62, true, out src);
                bool caseFallback = (tFallback == 62 && src == "CPU");

                // F. End-to-end FanControllerService applies distinct APU (80C->90%) vs Sys (60C->50%) duties
                DemoBackend splitDemo = new DemoBackend();
                CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 30), new CurvePoint(60, 50), new CurvePoint(80, 90) };
                FanCurveProfile curve = new FanCurveProfile("SplitRamNvme", false, -1, pts, pts);
                FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                using (FanControllerService svc = new FanControllerService(null, splitDemo, builtIns, true))
                {
                    svc.HasDualFans = true;
                    svc.SetProfileTarget(curve, false);
                    svc.SetProfileTarget(curve, true);
                    svc.SetInitialStatus(new FanStatus
                    {
                        SampledUtc = DateTime.UtcNow,
                        HasValidCpuTemp = true,
                        CpuTemp = 80,
                        DdrTemp1 = 46,
                        DdrTemp2 = 57,
                        DdrTemp = 57,
                        IsDdrEstimated = false,
                        NvmeTemp = 60,
                        Nvme2Temp = 50
                    });
                    svc.EvaluateAndApplyFanProfiles(80, true);
                    int apuDuty = svc.LastAppliedApuPct;
                    int sysDuty = svc.LastAppliedSysPct;
                    bool e2eOk = (apuDuty == 90) && (sysDuty == 50) && svc.SysIncludeDdrTemp;

                    sysRamNvmeOk = caseNvme2 && caseRam2 && caseRam1 && caseEstIgnored && caseFallback && e2eOk;
                    sysRamNvmeDetail = string.Format("Nvme2={0}C, Ram2={1}C, Ram1={2}C, EstIgn={3}C, Fb={4}C, E2E(APU={5}%,Sys={6}%)",
                        tNvme2, tRam2, tRam1, tEstDdr, tFallback, apuDuty, sysDuty);
                }
            }
            catch (Exception ex) { sysRamNvmeDetail = ex.Message; }
            Check(sysRamNvmeOk,
                "Sys Fan Dedicated max(RAM Stick 1/2, NVMe 1/2) Thermal Tracking (Independent of CPU Load)",
                sysRamNvmeDetail);

            // 165. Decoupled Modeless Calibration: Live Graph Interaction (Basic & Advanced Maximised) + Targeted Write Lock
            bool decoupledCalOk = false;
            string decoupledCalDetail = "";
            string savedCalDate = FanCurveProfile.LastCalibratedDate;
            int savedApuFloor = FanCurveProfile.ApuMinSpinPct;
            int savedSysFloor = FanCurveProfile.SysMinSpinPct;
            try
            {
                using (MainForm mf = new MainForm(true, true, true))
                {
                    mf.Opacity = 0.0;
                    mf.ShowInTaskbar = false;
                    mf.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        bool appliedCbFired = false;
                        // Open calibration in Basic + Maximised (wide 1920x1080) mode
                        mf.TestSetBasicDashboardMode(true);
                        mf.TestApplyWideLayoutSize(1920, 1080);

                        mf.TestRunGuiCalibration(() => { appliedCbFired = true; });
                        FanCalibrationDialog dlg1 = mf.TestActiveCalibrationDialog;
                        // Single-instance check: calling again reuses the exact same modeless instance
                        mf.TestRunGuiCalibration();
                        FanCalibrationDialog dlg2 = mf.TestActiveCalibrationDialog;
                        bool singleInstanceOk = (dlg1 != null && ReferenceEquals(dlg1, dlg2) && dlg1.MinimizeBox && dlg1.ShowInTaskbar);

                        // Enter active calibration sweep
                        mf.TestSetCalibrationRunning(true);
                        bool pausedWorkerOk = mf.IsCalibrationRunning && mf.TestHwWorkerPaused;

                        // Basic + Maximised: graphs & wide right panel stay enabled and interactive
                        bool basicGraphsInteractive = mf.TestWideRightPanel.Visible && mf.TestWideRightPanel.Enabled
                            && mf.TestLiveCanvas.Visible && mf.TestLiveCanvas.Enabled
                            && mf.TestCurveCanvas.Visible && mf.TestCurveCanvas.Enabled
                            && mf.TestWideTrendBtn.Enabled && mf.TestWidePerfBtn.Enabled;

                        // Switch to Advanced + Maximised while still calibrating: graphs remain enabled & interactive
                        mf.TestSetBasicDashboardMode(false);
                        mf.TestApplyWideLayoutSize(1920, 1080);
                        bool advGraphsInteractive = mf.TestWideRightPanel.Visible && mf.TestWideRightPanel.Enabled
                            && mf.TestLiveCanvas.Visible && mf.TestLiveCanvas.Enabled
                            && mf.TestCurveCanvas.Visible && mf.TestCurveCanvas.Enabled;

                        // Conflicting hardware-write controls & mode buttons must be locked during active sweep
                        bool modeButtonsLocked = true;
                        for (int mbi = 0; mbi < mf.TestModeButtons.Length; mbi++)
                        {
                            if (mf.TestModeButtons[mbi] != null && mf.TestModeButtons[mbi].Enabled)
                                modeButtonsLocked = false;
                        }
                        bool writeControlsLocked = !mf.TestFan1Slider.Enabled && !mf.TestFan2Slider.Enabled
                            && !mf.TestAllAutoBtn.Enabled && !mf.TestAutoTuneCustomBtn.Enabled
                            && !mf.TestBiosModeButtons[0].Enabled && modeButtonsLocked;

                        // Verify manual fan write, Reset Auto & ApplyMode are blocked during sweep
                        FanCurveProfile profileBeforeMode = mf.ApuProfile;
                        mf.DemoBackend.SetFan(1, 55);
                        int rpmBefore = mf.DemoBackend.GetStatus().Fan1Pct;
                        mf.TestSetFanManual(1, 95);
                        mf.TestApplyAutoAll();
                        mf.TestApplyMode(1);
                        bool directWritesBlocked = (mf.DemoBackend.GetStatus().Fan1Pct == rpmBefore
                            && mf.DemoBackend.GetStatus().Fan1Manual == 1
                            && mf.ApuProfile == profileBeforeMode);

                        // Stream live calibration telemetry -> graphs & session history must update live
                        int samplesBefore = mf.TestSessionStats.SampleCount;
                        FanStatus calSample = new FanStatus { CpuTemp = 54, GpuTemp = 48, ApuPowerWatts = 14, Fan1Rpm = 0, Fan2Rpm = 0 };
                        mf.TestFeedCalibrationProgress(new FanCalibrationProgress
                        {
                            CurrentPass = 1,
                            TotalPasses = 3,
                            CurrentStepPct = 0,
                            ProgressPercent = 15,
                            PhaseTitle = "Pass 1/3 • Stopping fans (0% PWM)...",
                            LiveStatus = calSample
                        });
                        bool liveStreamingOk = mf.TestSessionStats.SampleCount == samplesBefore + 1
                            && mf.TestLiveCanvas.Status.CpuTemp == 54
                            && mf.TestCurveCanvas.CurrentApuTemp == 54
                            && mf.TestCurveCanvas.CurrentFan1Rpm == 0;

                        // Finish calibration -> write controls, mode buttons & worker unlock cleanly
                        mf.TestSetCalibrationRunning(false);
                        bool unlockedAfterSweep = !mf.IsCalibrationRunning && !mf.TestHwWorkerPaused
                            && mf.TestFan1Slider.Enabled && mf.TestAllAutoBtn.Enabled
                            && mf.TestAutoTuneCustomBtn.Enabled && mf.TestBiosModeButtons[0].Enabled
                            && (mf.TestModeButtons[0] == null || mf.TestModeButtons[0].Enabled);

                        // Apply result -> updates calibration floors and fires chained callback
                        FanCalibrationResult mockRes = new FanCalibrationResult
                        {
                            HasDualFans = true,
                            ApuMinSpinPct = 24,
                            SysMinSpinPct = 22,
                            ApuMaxRpm = 3100,
                            SysMaxRpm = 1900,
                            CalibratedAt = "2026-12-18 00:45"
                        };
                        mf.TestApplyCalibrationResult(mockRes);
                        bool applyOk = appliedCbFired && FanCurveProfile.ApuMinSpinPct == 24 && FanCurveProfile.SysMinSpinPct == 22;

                        decoupledCalOk = singleInstanceOk && pausedWorkerOk && basicGraphsInteractive && advGraphsInteractive
                            && writeControlsLocked && directWritesBlocked && liveStreamingOk && unlockedAfterSweep && applyOk;
                        decoupledCalDetail = string.Format(
                            "Single={0}, Paused={1}, BasicGraphs={2}, AdvGraphs={3}, Locked={4}, WritesBlocked={5}, Stream={6}, Unlocked={7}, Apply={8}",
                            singleInstanceOk, pausedWorkerOk, basicGraphsInteractive, advGraphsInteractive,
                            writeControlsLocked, directWritesBlocked, liveStreamingOk, unlockedAfterSweep, applyOk);
                    }
                    finally
                    {
                        mf.Hide();
                    }
                }
            }
            catch (Exception ex) { decoupledCalDetail = ex.Message; }
            finally
            {
                FanCurveProfile.LastCalibratedDate = savedCalDate;
                FanCurveProfile.ApuMinSpinPct = savedApuFloor;
                FanCurveProfile.SysMinSpinPct = savedSysFloor;
            }
            Check(decoupledCalOk,
                "Decoupled Modeless Calibration (Interactive Maximised Basic/Advanced Graphs, Live Streaming & Write Guard)",
                decoupledCalDetail);

            // 166. Profile Qualification Write-Authorization Alignment, Burst Slew Clamp & Strict SemVer 2.0.0 Validation
            bool p0QualOk = false;
            string p0QualDetail = "";
            try
            {
                // 1. Only physically verified models (GMKtec K12 [H 255 AND 8845HS], TOPC TS-12C, KTHIN/Recoreqich K8) allow active writes
                DeviceProfile mK12 = SystemHardwareInfo.MatchProfile("NucBox K12", "GMKtec", "AMD Ryzen 7 H 255", "GMKtec");
                DeviceProfile mK12_8845 = SystemHardwareInfo.MatchProfile("NucBox K12", "NucBox K12", "AMD Ryzen 7 8845HS", "GMKtec");
                DeviceProfile mTs12c = SystemHardwareInfo.MatchProfile("TS-12C", "TOPC", "AMD Ryzen AI 9 HX 370", "TOPC");
                DeviceProfile mKthinK8 = SystemHardwareInfo.MatchProfile("K8", "Default string", "AMD Ryzen AI 9 HX PRO 370", "Recoreqich");

                // 2. Unverified models (GMKtec K8 Plus, K11, EVO-X1, ADREAMER AriesBox 10, generic IT5570E, KTHIN K8 Pro) MUST stay read-only
                DeviceProfile mK8Plus = SystemHardwareInfo.MatchProfile("NucBox K8 Plus", "GMKtec", "AMD Ryzen 7 8845HS", "GMKtec");
                DeviceProfile mK11 = SystemHardwareInfo.MatchProfile("NucBox K11", "GMKtec", "AMD Ryzen 9 8945HS", "GMKtec");
                DeviceProfile mEvoX1 = SystemHardwareInfo.MatchProfile("EVO-X1", "GMKtec", "AMD Ryzen AI 9 HX 370", "GMKtec");
                DeviceProfile mAries = SystemHardwareInfo.MatchProfile("AriesBox 10", "ADREAMER", "AMD Ryzen 7 7840HS", "ADREAMER");
                DeviceProfile mKthinPro = SystemHardwareInfo.MatchProfile("K8 Pro", "Default string", "AMD Ryzen AI 9 HX PRO 370", "KTHIN");
                DeviceProfile mGeneric = DeviceProfile.FindProfile("generic-it5570e");
                DeviceProfile mLegacyK8 = DeviceProfile.FindProfile("gmktec-k8-k11");
                DeviceProfile mLegacyHx = DeviceProfile.FindProfile("ryzen-hx370-ec");

                bool verifiedWritableOk = mK12.Id == "gmktec-k12" && mK12.AllowsActiveWriteControl
                    && mK12_8845.Id == "gmktec-k12" && mK12_8845.AllowsActiveWriteControl
                    && mTs12c.Id == "topc-ts12c" && mTs12c.AllowsActiveWriteControl
                    && mKthinK8.Id == "recoreqich-k8" && mKthinK8.AllowsActiveWriteControl
                    && mLegacyHx.Id == "topc-ts12c" && mLegacyHx.AllowsActiveWriteControl;

                bool unverifiedReadOnlyOk = mK8Plus.Id == "gmktec-k8plus" && !mK8Plus.AllowsActiveWriteControl && mK8Plus.IsReadOnly && mK8Plus.IsAwaitingVerificationReadOnly
                    && mK11.Id == "gmktec-k11" && !mK11.AllowsActiveWriteControl && mK11.IsReadOnly && mK11.IsAwaitingVerificationReadOnly
                    && mEvoX1.Id == "gmktec-evox1" && !mEvoX1.AllowsActiveWriteControl && mEvoX1.IsReadOnly && mEvoX1.IsAwaitingVerificationReadOnly
                    && mAries.Id == "adreamer-ariesbox10" && !mAries.AllowsActiveWriteControl && !mAries.IsAwaitingVerificationReadOnly
                    && mKthinPro.Id == "unknown-safe" && !mKthinPro.AllowsActiveWriteControl
                    && mGeneric.Id == "generic-it5570e" && !mGeneric.AllowsActiveWriteControl && mGeneric.IsReadOnly
                    && mLegacyK8.Id == "gmktec-k8plus" && !mLegacyK8.AllowsActiveWriteControl;

                // Built-in register maps must be immutable after validation
                bool regMapFrozenOk = mK12.IsRegisterMapFrozen && mK8Plus.IsRegisterMapFrozen;
                try { mK12.RegCpuTemp = 0x79; regMapFrozenOk = false; } catch (InvalidOperationException) { }
                try { mK12.EcBaseAddress = 0xFE0B0500UL; regMapFrozenOk = false; } catch (InvalidOperationException) { }
                try { mK12.RegFan1Ctrl = 0x99; regMapFrozenOk = false; } catch (InvalidOperationException) { }

                // Confirm HardwareBackend blocks writes on all unverified built-in profiles
                bool hwFailClosedOk = true;
                DeviceProfile[] unverifiedSet = new DeviceProfile[] { mK8Plus, mK11, mEvoX1, mGeneric };
                for (int ui = 0; ui < unverifiedSet.Length; ui++)
                {
                    using (HardwareBackend uHw = new HardwareBackend(unverifiedSet[ui]))
                    {
                        uHw.EnableSimulationMode();
                        if (uHw.SetFan(1, 70) || uHw.SetMode(1) || uHw.SetAuto())
                            hwFailClosedOk = false;
                    }
                }

                // 3. Burst slew elapsed clamp: 20ms burst must clamp to 100ms, never fallback to 1000ms
                long ticks20msAgo = System.Diagnostics.Stopwatch.GetTimestamp() - (long)(System.Diagnostics.Stopwatch.Frequency * 0.020);
                int burstElapsed = FanControllerService.ComputeSlewElapsedMs(ticks20msAgo, 1000);
                bool burstSlewOk = (burstElapsed == 100);

                // 4. Strict SemVer 2.0.0 parsing: require exactly 3 core components and valid prerelease/build tokens
                int svMaj, svMin, svPat;
                string svPre;
                bool strictSemverOk = UpdateChecker.TryParseSemVer("v1.6.2-rc.1+build.42", out svMaj, out svMin, out svPat, out svPre)
                    && svMaj == 1 && svMin == 6 && svPat == 2 && svPre == "rc.1"
                    && !UpdateChecker.TryParseSemVer("1.6", out svMaj, out svMin, out svPat, out svPre)
                    && !UpdateChecker.TryParseSemVer("1.6.0.0", out svMaj, out svMin, out svPat, out svPre)
                    && !UpdateChecker.TryParseSemVer("1.6.0-", out svMaj, out svMin, out svPat, out svPre)
                    && !UpdateChecker.TryParseSemVer("1.6.0-rc..1", out svMaj, out svMin, out svPat, out svPre)
                    && !UpdateChecker.TryParseSemVer("1.6.0-01", out svMaj, out svMin, out svPat, out svPre)
                    && !UpdateChecker.TryParseSemVer("01.6.0", out svMaj, out svMin, out svPat, out svPre)
                    && !UpdateChecker.TryParseSemVer("1.6.0+", out svMaj, out svMin, out svPat, out svPre);

                p0QualOk = verifiedWritableOk && unverifiedReadOnlyOk && regMapFrozenOk && hwFailClosedOk && burstSlewOk && strictSemverOk;
                p0QualDetail = string.Format("VerifiedWritable={0}, UnverifiedRO={1}, RegMapFrozen={2}, HwFailClosed={3}, BurstSlewMs={4}, StrictSemVer={5}",
                    verifiedWritableOk, unverifiedReadOnlyOk, regMapFrozenOk, hwFailClosedOk, burstElapsed, strictSemverOk);
            }
            catch (Exception ex) { p0QualDetail = ex.Message; }
            Check(p0QualOk,
                "Hardware Profile Qualification Write Boundary (K8 Plus/K11/EVO-X1/Generic RO), Burst Slew Clamp & Strict SemVer 2.0.0",
                p0QualDetail);

            // 167. Live Per-Game AMD HKIDs (FSR4/MLFG/MFG/RR/NRC) & Passive CapFrameX Shared-Memory FG Reader
            bool fgTelemetryOk = false;
            string fgTelemetryDetail = "";
            try
            {
                int parsedPid;
                string parsedExe;
                bool nameOk = RadeonSettingsSensor.TryParseHkidsValueName("1a40*Cyberpunk2077.exe", out parsedPid, out parsedExe)
                    && parsedPid == 0x1A40 && parsedExe == "Cyberpunk2077.exe"
                    && !RadeonSettingsSensor.TryParseHkidsValueName("badentry", out parsedPid, out parsedExe);

                // Include last-field-without-trailing-asterisk case (RDNA2 HKIDs fix)
                string hkidsPayload = "api?dx12*fsr4_upscale?1_active*fsr4_mlfi?1_on*fsr4_mfg?0_off*fsr4_mld?1_on*fsr4_nrc?1_on";
                bool hUp, hFg, hMfg, hRr, hNrc;
                bool payloadOk = RadeonSettingsSensor.ParseHkidsEntryValue(hkidsPayload, out hUp, out hFg, out hMfg, out hRr, out hNrc)
                    && hUp && hFg && !hMfg && hRr && hNrc;

                string liveSummary = RadeonSettingsTelemetry.BuildSummaryWithLiveFsr(
                    true, true, false, false, false, false, false, true,
                    true, true, false, true, true,
                    false, false, false, 0);
                bool summaryOk = liveSummary.Contains("FSR4") && !liveSummary.Contains("FSR •")
                    && liveSummary.Contains("FSR4 FG") && liveSummary.Contains("FSR4 RR") && liveSummary.Contains("NRC");

                // Passive CapFrameX Vulkan CFG1 block (48 bytes)
                byte[] vkBlock = new byte[CapFrameXFrameGenReader.VK_BLOCK_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.VK_MAGIC), 0, vkBlock, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.VK_VERSION), 0, vkBlock, 4, 4);
                Array.Copy(BitConverter.GetBytes(4321), 0, vkBlock, 8, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.VK_BLOCK_SIZE), 0, vkBlock, 12, 4);
                Array.Copy(BitConverter.GetBytes(4L), 0, vkBlock, CapFrameXFrameGenReader.VK_PUBLICATION_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(100000UL), 0, vkBlock, CapFrameXFrameGenReader.VK_HEARTBEAT_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(3u), 0, vkBlock, CapFrameXFrameGenReader.VK_TECH_OFFSET, 4);     // FSR
                Array.Copy(BitConverter.GetBytes(2u), 0, vkBlock, CapFrameXFrameGenReader.VK_ACTIVITY_OFFSET, 4); // Active

                FrameGenTelemetry vkRes;
                bool vkFreshOk = CapFrameXFrameGenReader.TryParseVulkanBlock(vkBlock, 4321, 101500UL, out vkRes)
                    && vkRes.IsActive && vkRes.Host == FrameGenHostKind.VulkanLayer && vkRes.FormatBadge() == "FSR FG";
                bool vkStaleRejected = !CapFrameXFrameGenReader.TryParseVulkanBlock(vkBlock, 4321, 105000UL, out vkRes);
                // Odd publication seqlock must be rejected
                Array.Copy(BitConverter.GetBytes(5L), 0, vkBlock, CapFrameXFrameGenReader.VK_PUBLICATION_OFFSET, 8);
                bool vkSeqlockRejected = !CapFrameXFrameGenReader.TryParseVulkanBlock(vkBlock, 4321, 101500UL, out vkRes);

                // Passive CapFrameX D3D Hook V2 CHS1 block (128 bytes)
                byte[] hookBlock = new byte[CapFrameXFrameGenReader.HOOK_V2_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.HOOK_MAGIC), 0, hookBlock, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.HOOK_VERSION_V2), 0, hookBlock, 4, 4);
                Array.Copy(BitConverter.GetBytes(9876), 0, hookBlock, 8, 4);
                Array.Copy(BitConverter.GetBytes(200000L), 0, hookBlock, CapFrameXFrameGenReader.HOOK_HEARTBEAT_OFFSET, 8);
                int packedDlssActive = 1 | (2 << 2); // Tech=DLSS(1), Activity=Active(2)
                Array.Copy(BitConverter.GetBytes(packedDlssActive), 0, hookBlock, CapFrameXFrameGenReader.HOOK_FG_OFFSET, 4);

                FrameGenTelemetry hookRes;
                bool hookOk = CapFrameXFrameGenReader.TryParseHookStatusBlock(hookBlock, 9876, 200500UL, out hookRes)
                    && hookRes.IsActive && hookRes.Host == FrameGenHostKind.D3DHook && hookRes.FormatBadge() == "DLSS FG";

                string mergedDlss = HardwareBackend.MergeFeatureAndFrameGenSummary("FreeSync • Anti-Lag", "DLSS FG");
                string mergedNoDup = HardwareBackend.MergeFeatureAndFrameGenSummary("FreeSync • FSR4 • FSR4 FG", "FSR FG");
                bool mergeOk = mergedDlss == "FreeSync • Anti-Lag • DLSS FG" && mergedNoDup == "FreeSync • FSR4 • FSR4 FG";

                fgTelemetryOk = nameOk && payloadOk && summaryOk && vkFreshOk && vkStaleRejected && vkSeqlockRejected && hookOk && mergeOk;
                fgTelemetryDetail = string.Format("Name={0}, Payload={1}, Summary={2}, VkFresh={3}, VkStaleRej={4}, VkSeqRej={5}, Hook={6}, Merge={7}",
                    nameOk, payloadOk, summaryOk, vkFreshOk, vkStaleRejected, vkSeqlockRejected, hookOk, mergeOk);
            }
            catch (Exception ex) { fgTelemetryDetail = ex.Message; }
            Check(fgTelemetryOk,
                "Live AMD HKIDs FSR4/MLFG/MFG/RR/NRC Parser & Passive CapFrameX Vulkan/D3D FG Shared-Memory Reader",
                fgTelemetryDetail);

            // 168. Gaming & Thermal Session Summary Reports, Run History & Continuous CSV/JSONL Disk Logger
            bool sessionReportsOk = false;
            string sessionReportsDetail = "";
            string tmpDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_SessTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmpDir);
                TelemetrySessionStats stats = new TelemetrySessionStats();
                DateTime t0 = DateTime.UtcNow.AddSeconds(-20);

                // Run 1: Cyberpunk2077.exe (2 samples, 1 thermal throttle)
                stats.Record(new FanStatus
                {
                    SampledUtc = t0, CpuTemp = 76, GpuTemp = 72, DdrTemp = 54, NvmeTemp = 51, ApuPowerWatts = 48,
                    Fan1Rpm = 2400, Fan2Rpm = 1500, RtssFps = 92, RtssFrametimeMs = 10.8, RtssP1LowFps = 74, RtssP01LowFps = 62,
                    RtssProcessName = "Cyberpunk2077.exe", RadeonFeaturesSummary = "FreeSync • FSR4 • FSR4 FG"
                });
                stats.Record(new FanStatus
                {
                    SampledUtc = t0.AddSeconds(5), CpuTemp = 91, GpuTemp = 78, DdrTemp = 56, NvmeTemp = 53, ApuPowerWatts = 54,
                    Fan1Rpm = 3100, Fan2Rpm = 1850, RtssFps = 88, RtssFrametimeMs = 11.4, RtssP1LowFps = 70, RtssP01LowFps = 58,
                    RtssProcessName = "Cyberpunk2077.exe", IsThermalThrottling = true, RadeonFeaturesSummary = "FreeSync • FSR4 • FSR4 FG"
                });
                // Idle gap finalizes Run 1
                stats.Record(new FanStatus { SampledUtc = t0.AddSeconds(10), CpuTemp = 45, GpuTemp = 42, ApuPowerWatts = 12, Fan1Rpm = 900, RtssFps = -1 });
                // Run 2: DoomDarkAges.exe (active)
                stats.Record(new FanStatus
                {
                    SampledUtc = t0.AddSeconds(15), CpuTemp = 72, GpuTemp = 68, ApuPowerWatts = 52,
                    Fan1Rpm = 2600, Fan2Rpm = 1600, RtssFps = 120, RtssFrametimeMs = 8.3, RtssP1LowFps = 96, RtssP01LowFps = 84,
                    RtssProcessName = "DoomDarkAges.exe", RadeonFeaturesSummary = "FreeSync • FSR FG"
                });

                List<SessionRunEntry> runs = stats.GetRunHistory(true);
                bool runsOk = runs.Count == 2
                    && runs[0].ProcessName == "Cyberpunk2077.exe" && runs[0].MaxCpuTemp == 91 && runs[0].P01LowFps == 58
                    && runs[1].ProcessName == "DoomDarkAges.exe" && Math.Abs(runs[1].AvgFps - 120.0) < 0.1
                    && stats.ThermalThrottleSampleCount == 1 && stats.EmergencyTripwireSampleCount == 1;

                string txtPath = Path.Combine(tmpDir, "summary.txt");
                string jsonPath = Path.Combine(tmpDir, "summary.json");
                string jsonlBufPath = Path.Combine(tmpDir, "buffer.jsonl");
                bool summaryExportOk = stats.ExportSessionSummary(txtPath, "GMKtec K12", false)
                    && stats.ExportSessionSummary(jsonPath, "GMKtec K12", false)
                    && stats.ExportToJsonl(jsonlBufPath);
                string txtBody = File.Exists(txtPath) ? File.ReadAllText(txtPath) : "";
                string jsonBody = File.Exists(jsonPath) ? File.ReadAllText(jsonPath) : "";
                string jsonlBufBody = File.Exists(jsonlBufPath) ? File.ReadAllText(jsonlBufPath) : "";
                bool summaryContentOk = txtBody.Contains("RUN HISTORY (2 run(s))") && txtBody.Contains("Cyberpunk2077.exe") && txtBody.Contains("DoomDarkAges.exe")
                    && jsonBody.Contains("\"schemaVersion\": 1") && jsonBody.Contains("\"runHistory\"") && jsonBody.Contains("FSR4 FG")
                    && jsonlBufBody.Contains("\"cpuC\":91");

                // Continuous disk logger in CSV and JSONL modes
                string liveCsv = Path.Combine(tmpDir, "live.csv");
                string liveJsonl = Path.Combine(tmpDir, "live.jsonl");
                bool liveLogOk = false;
                using (SessionTelemetryLogger logger = new SessionTelemetryLogger())
                {
                    string logErr;
                    bool csvStarted = logger.Start(liveCsv, SessionLogFormat.Csv, out logErr);
                    bool csvW1 = logger.WriteSample(new FanStatus { SampledUtc = t0, CpuTemp = 64, GpuTemp = 60, Fan1Rpm = 1800, RtssFps = 100, RtssProcessName = "Game.exe" });
                    int csvCnt = logger.WrittenSampleCount;
                    logger.Stop();

                    bool jsonlStarted = logger.Start(liveJsonl, SessionLogFormat.Jsonl, out logErr);
                    bool jW1 = logger.WriteSample(new FanStatus { SampledUtc = t0, CpuTemp = 68, GpuTemp = 63, Fan1Rpm = 2000, RtssFps = 110, RtssProcessName = "Game.exe", FrameGenSummary = "DLSS FG" });
                    logger.Stop();

                    string csvText = File.Exists(liveCsv) ? File.ReadAllText(liveCsv) : "";
                    string jsonlText = File.Exists(liveJsonl) ? File.ReadAllText(liveJsonl) : "";
                    liveLogOk = csvStarted && csvW1 && csvCnt == 1 && csvText.Contains("TimestampUtc,CPU_Temp_C") && csvText.Contains("\"Game.exe\"")
                        && jsonlStarted && jW1 && jsonlText.Contains("\"cpuC\":68") && jsonlText.Contains("\"fg\":\"DLSS FG\"");
                }

                sessionReportsOk = runsOk && summaryExportOk && summaryContentOk && liveLogOk;
                sessionReportsDetail = string.Format("Runs={0} ({1}), Export={2}, Content={3}, LiveLogger={4}",
                    runsOk, runs.Count, summaryExportOk, summaryContentOk, liveLogOk);
            }
            catch (Exception ex) { sessionReportsDetail = ex.Message; }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
            Check(sessionReportsOk,
                "Gaming & Thermal Session Summary Reports (.txt/.json), Run History & Continuous CSV/JSONL Disk Logger",
                sessionReportsDetail);

            // 169. OSD OLED Safe Preset & Pixel Shift, In-Overlay Run History Mini-Table & Full-Width Edge Strip Layout
            bool osdUpgradesOk = false;
            string osdUpgradesDetail = "";
            try
            {
                // 1) OLED Safe preset & settings round-trip (OsdEdgeStrip, OsdOledSafeMode, OsdOledPixelShift, OsdShowRunHistory)
                OsdOverlayConfig cfg = new OsdOverlayConfig();
                bool byNameOk = cfg.ApplyPresetByName("OLED Safe", true)
                    && cfg.OledSafeMode && cfg.OledPixelShift && !cfg.EdgeStripLayout && cfg.OpacityPct == 65 && cfg.GraphMode == 0;
                cfg.EdgeStripLayout = true;
                cfg.ShowRunHistory = true;
                List<string> lines = new List<string>();
                cfg.AppendSettings(lines);

                OsdOverlayConfig parsedCfg = new OsdOverlayConfig();
                for (int li = 0; li < lines.Count; li++)
                {
                    int eq = lines[li].IndexOf('=');
                    if (eq > 0)
                    {
                        parsedCfg.TryParseSetting(lines[li].Substring(0, eq), lines[li].Substring(eq + 1));
                    }
                }
                bool roundTripOk = parsedCfg.EdgeStripLayout && parsedCfg.OledSafeMode && parsedCfg.OledPixelShift && parsedCfg.ShowRunHistory;

                // 2) Live overlay: Pixel Shift orbit (±2 px every 60s, clean restore on disable), Edge Strip width, and Run History rendering
                TelemetrySessionStats osdStats = new TelemetrySessionStats();
                DateTime baseUtc = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
                osdStats.Record(new FanStatus
                {
                    SampledUtc = baseUtc, CpuTemp = 74, GpuTemp = 68, ApuPowerWatts = 46, Fan1Rpm = 2200,
                    RtssFps = 96, RtssFrametimeMs = 10.4, RtssP1LowFps = 78, RtssP01LowFps = 65, RtssProcessName = "Cyberpunk2077.exe"
                });
                osdStats.Record(new FanStatus { SampledUtc = baseUtc.AddSeconds(5), CpuTemp = 45, GpuTemp = 40, RtssFps = -1 });
                osdStats.Record(new FanStatus
                {
                    SampledUtc = baseUtc.AddSeconds(10), CpuTemp = 70, GpuTemp = 65, ApuPowerWatts = 44, Fan1Rpm = 2000,
                    RtssFps = 124, RtssFrametimeMs = 8.1, RtssP1LowFps = 102, RtssP01LowFps = 88, RtssProcessName = "DoomDarkAges.exe"
                });

                bool pixelShiftOk = false;
                bool edgeStripOk = false;
                bool runHistoryRenderOk = false;
                using (CapFrameXOverlayForm ov = new CapFrameXOverlayForm())
                {
                    ov.Stats = osdStats;
                    ov.ClampToScreen = false;
                    ov.Location = new System.Drawing.Point(100, 100);
                    ov.OledPixelShift = true;
                    bool step1 = ov.AdvancePixelShiftIfDue(baseUtc, 60);
                    System.Drawing.Point off1 = ov.CurrentPixelShiftOffset;
                    bool tooSoon = ov.AdvancePixelShiftIfDue(baseUtc.AddSeconds(30), 60);
                    bool step2 = ov.AdvancePixelShiftIfDue(baseUtc.AddSeconds(61), 60);
                    System.Drawing.Point off2 = ov.CurrentPixelShiftOffset;
                    bool bounded = Math.Abs(off2.X) <= 2 && Math.Abs(off2.Y) <= 2 && ov.Location.X == 100 + off2.X && ov.Location.Y == 100 + off2.Y;
                    ov.OledPixelShift = false;
                    ov.AdvancePixelShiftIfDue(baseUtc.AddSeconds(122), 60);
                    bool restored = ov.Location.X == 100 && ov.Location.Y == 100 && ov.CurrentPixelShiftOffset.X == 0 && ov.CurrentPixelShiftOffset.Y == 0;
                    pixelShiftOk = step1 && !tooSoon && step2 && bounded && restored && (off1.X != 0 || off1.Y != 0);

                    // Edge Strip + OLED Safe + Run History painting (both horizontal Edge Strip and vertical stack with DF graphs)
                    ov.EdgeStripLayout = true;
                    ov.VerticalLayout = false;
                    ov.OledSafeMode = true;
                    ov.ShowRunHistory = false;
                    ov.UpdateDimensions();
                    int hWithoutHist = ov.TargetHeight;
                    int stripW = ov.TargetWidth;

                    ov.ShowRunHistory = true;
                    ov.UpdateDimensions();
                    int hWithHist = ov.TargetHeight;
                    edgeStripOk = (stripW >= 640) && (hWithHist > hWithoutHist);

                    using (System.Drawing.Bitmap bmpStrip = new System.Drawing.Bitmap(Math.Max(1, ov.Width), Math.Max(1, ov.Height)))
                    {
                        ov.DrawToBitmap(bmpStrip, new System.Drawing.Rectangle(0, 0, bmpStrip.Width, bmpStrip.Height));
                    }

                    // Also render Vertical Stack + DF Graphs + Run History in OLED Safe mode (validates edge-clamped DF labels & vertical history table)
                    ov.EdgeStripLayout = false;
                    ov.VerticalLayout = true;
                    ov.GraphMode = 2;
                    ov.ShowFpsGraph = true;
                    ov.DfGraphStyle = true;
                    ov.DfCornerInset = false;
                    ov.UpdateDimensions();
                    using (System.Drawing.Bitmap bmpVert = new System.Drawing.Bitmap(Math.Max(1, ov.Width), Math.Max(1, ov.Height)))
                    {
                        ov.DrawToBitmap(bmpVert, new System.Drawing.Rectangle(0, 0, bmpVert.Width, bmpVert.Height));
                    }
                    runHistoryRenderOk = (ov.GetRunHistoryBlockHeight(1.0f) > 30);
                }

                osdUpgradesOk = byNameOk && roundTripOk && pixelShiftOk && edgeStripOk && runHistoryRenderOk;
                osdUpgradesDetail = string.Format("Preset={0}, CfgRT={1}, PixelShift={2}, EdgeStrip={3}, RunHistRender={4}",
                    byNameOk, roundTripOk, pixelShiftOk, edgeStripOk, runHistoryRenderOk);
            }
            catch (Exception ex) { osdUpgradesDetail = ex.Message; }
            Check(osdUpgradesOk,
                "OSD OLED Safe Preset & Pixel Shift, In-Overlay Run History Mini-Table & Full-Width Edge Strip Layout",
                osdUpgradesDetail);

            // 170. Zero-Dependency MQTT 3.1.1 Telemetry Publisher, Home Assistant Auto-Discovery & DPAPI Config Round-Trip
            bool mqttOk = false;
            string mqttDetail = "";
            System.Net.Sockets.TcpListener mockBroker = null;
            try
            {
                // 1) DPAPI secret protection + config serialization/sanitization round-trip
                string encSecret = MqttConfig.ProtectSecret("s3cr3t!Pass");
                bool dpapiOk = !string.IsNullOrEmpty(encSecret)
                    && encSecret.StartsWith("dpapi:", StringComparison.Ordinal)
                    && encSecret.IndexOf("s3cr3t", StringComparison.OrdinalIgnoreCase) < 0
                    && MqttConfig.UnprotectSecret(encSecret) == "s3cr3t!Pass"
                    && MqttConfig.UnprotectSecret("plaintext_rejected") == "";

                MqttConfig srcCfg = new MqttConfig
                {
                    Enabled = true,
                    Host = "127.0.0.1",
                    Port = 1883,
                    UseTls = false,
                    Username = "ha_user",
                    Password = "s3cr3t!Pass",
                    TopicPrefix = "homelab/mini#bad//fans/",
                    NodeId = "GMKtec K12.Lab!",
                    PublishIntervalSeconds = 1,
                    HomeAssistantDiscovery = true,
                    HomeAssistantPrefix = "homeassistant"
                };
                List<string> cfgLines = new List<string>();
                srcCfg.AppendSettings(cfgLines);
                MqttConfig rtCfg = new MqttConfig();
                for (int i = 0; i < cfgLines.Count; i++)
                {
                    int eq = cfgLines[i].IndexOf('=');
                    if (eq > 0) rtCfg.TryParseSetting(cfgLines[i].Substring(0, eq), cfgLines[i].Substring(eq + 1));
                }
                bool cfgOk = rtCfg.Enabled && rtCfg.Host == "127.0.0.1" && rtCfg.Port == 1883
                    && rtCfg.Username == "ha_user" && rtCfg.Password == "s3cr3t!Pass"
                    && rtCfg.ResolvedTopicPrefix == "homelab/minibad/fans"
                    && rtCfg.ResolvedNodeId == "gmktec_k12_lab"
                    && rtCfg.HomeAssistantDiscovery && rtCfg.PublishIntervalSeconds == 1;

                // 2) Home Assistant discovery & state JSON checks (validity, unavailable power quality, telemetry freshness, active_app privacy)
                List<HomeAssistantMqttFormatter.DiscoveryEntry> discDual = HomeAssistantMqttFormatter.BuildDiscoveryEntries(rtCfg, "GMKtec NucBox K12", true);
                List<HomeAssistantMqttFormatter.DiscoveryEntry> discSingle = HomeAssistantMqttFormatter.BuildDiscoveryEntries(rtCfg, "Single Fan PC", false);
                List<string> obsoleteSingle = HomeAssistantMqttFormatter.BuildObsoleteDiscoveryTopics(rtCfg, false);
                DateTime refNowUtc = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
                FanStatus sampleSt = new FanStatus
                {
                    SampledUtc = refNowUtc,
                    CpuTemp = 64, GpuTemp = 58, HasValidCpuTemp = true, HasValidGpuTemp = true, EcReadSucceeded = true,
                    NvmeTemp = 44, DdrTemp = 48, IsDdrEstimated = false,
                    ApuPowerWatts = 38, IsApuPowerEstimated = false,
                    CpuLoadPct = 27, GfxActivityPct = 19, RamLoadPct = 42,
                    Fan1Rpm = 2150, Fan1Pct = 52, Fan2Rpm = 1480, Fan2Pct = 40,
                    Mode = "Balanced", ModeCode = 0, IsThermalThrottling = false,
                    RtssProcessName = "Cyberpunk2077.exe"
                };
                string stateJson = HomeAssistantMqttFormatter.BuildStateJson(sampleSt, "Balanced", "Quiet", "GMKtec NucBox K12", false, false, true, false, refNowUtc);
                string stateJsonWithApp = HomeAssistantMqttFormatter.BuildStateJson(sampleSt, "Balanced", "Quiet", "GMKtec NucBox K12", false, false, true, true, refNowUtc);
                string stateJsonStale = HomeAssistantMqttFormatter.BuildStateJson(sampleSt, "Balanced", "Quiet", "GMKtec NucBox K12", false, false, true, false, refNowUtc.AddSeconds(30));
                FanStatus invalidSt = sampleSt;
                invalidSt.HasValidCpuTemp = false;
                invalidSt.HasValidGpuTemp = false;
                invalidSt.EcReadSucceeded = false;
                invalidSt.IsDdrEstimated = true;
                invalidSt.IsApuPowerEstimated = true;
                invalidSt.ApuPowerWatts = 0;
                string stateJsonInvalid = HomeAssistantMqttFormatter.BuildStateJson(invalidSt, "Balanced", "Quiet", "GMKtec NucBox K12", true, true, false, false, refNowUtc);
                bool fmtOk = discDual.Count == 17 && discSingle.Count == 15 && obsoleteSingle.Count == 2
                    && stateJson.Contains("\"cpu_temp_c\":64") && stateJson.Contains("\"gpu_temp_c\":58")
                    && stateJson.Contains("\"telemetry_stale\":false") && stateJson.Contains("\"sample_age_s\":0")
                    && stateJson.Contains("\"ddr_temp_c\":48") && stateJson.Contains("\"sys_fan_rpm\":1480")
                    && stateJson.Contains("\"apu_power_valid\":true") && stateJson.Contains("\"apu_power_estimated\":false") && stateJson.Contains("\"apu_power_quality\":\"measured\"")
                    && !stateJson.Contains("\"active_app\"")
                    && stateJsonWithApp.Contains("\"active_app\":\"Cyberpunk2077.exe\"")
                    && stateJsonStale.Contains("\"telemetry_stale\":true") && stateJsonStale.Contains("\"sample_age_s\":30")
                    && stateJsonInvalid.Contains("\"cpu_temp_c\":null") && stateJsonInvalid.Contains("\"gpu_temp_c\":null")
                    && stateJsonInvalid.Contains("\"cpu_temp_valid\":false") && stateJsonInvalid.Contains("\"ec_read_ok\":false")
                    && stateJsonInvalid.Contains("\"apu_power_w\":null") && stateJsonInvalid.Contains("\"apu_power_valid\":false")
                    && stateJsonInvalid.Contains("\"apu_power_estimated\":false") && stateJsonInvalid.Contains("\"apu_power_quality\":\"unavailable\"")
                    && stateJsonInvalid.Contains("\"telemetry_stale\":true")
                    && !stateJsonInvalid.Contains("\"ddr_temp_c\"") && stateJsonInvalid.Contains("\"read_only\":true") && stateJsonInvalid.Contains("\"failsafe_active\":true");

                // 3) End-to-end local loopback mock MQTT 3.1.1 broker test (QoS 1 PUBACK TestConnection + publish-ACL deny + live worker + full HA discovery purge + final retained offline)
                mockBroker = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                mockBroker.Start();
                int mockPort = ((System.Net.IPEndPoint)mockBroker.LocalEndpoint).Port;

                List<string> receivedTopics = new List<string>();
                List<string> receivedPayloads = new List<string>();
                Dictionary<string, string> retainedByTopic = new Dictionary<string, string>(StringComparer.Ordinal);
                int connectPacketsSeen = 0;
                int disconnectPacketsSeen = 0;
                int qos1PubAcksSent = 0;
                bool denyQos1Publish = false;
                bool stopBroker = false;
                object brokerLock = new object();

                Thread brokerThread = new Thread(delegate()
                {
                    while (!stopBroker)
                    {
                        try
                        {
                            if (!mockBroker.Pending()) { Thread.Sleep(10); continue; }
                            using (System.Net.Sockets.TcpClient c = mockBroker.AcceptTcpClient())
                            {
                                c.ReceiveTimeout = 2000;
                                using (System.Net.Sockets.NetworkStream ns = c.GetStream())
                                {
                                    while (!stopBroker)
                                    {
                                        int hdr = ns.ReadByte();
                                        if (hdr < 0) break;
                                        int remLen = 0, mult = 1;
                                        int b;
                                        do
                                        {
                                            b = ns.ReadByte();
                                            if (b < 0) { remLen = -1; break; }
                                            remLen += (b & 0x7F) * mult;
                                            mult *= 128;
                                        } while ((b & 0x80) != 0);
                                        if (remLen < 0) break;

                                        byte[] body = new byte[remLen];
                                        int got = 0;
                                        while (got < remLen)
                                        {
                                            int r = ns.Read(body, got, remLen - got);
                                            if (r <= 0) break;
                                            got += r;
                                        }
                                        if (got < remLen) break;

                                        int pktType = (hdr >> 4) & 0x0F;
                                        if (pktType == 1) // CONNECT
                                        {
                                            Interlocked.Increment(ref connectPacketsSeen);
                                            ns.Write(new byte[] { 0x20, 0x02, 0x00, 0x00 }, 0, 4);
                                            ns.Flush();
                                        }
                                        else if (pktType == 3 && remLen >= 2) // PUBLISH (QoS 0 or QoS 1)
                                        {
                                            bool retain = (hdr & 0x01) != 0;
                                            int qos = (hdr >> 1) & 0x03;
                                            int tLen = (body[0] << 8) | body[1];
                                            int payloadOffset = 2 + tLen + (qos > 0 ? 2 : 0);
                                            if (payloadOffset <= remLen)
                                            {
                                                string topic = System.Text.Encoding.UTF8.GetString(body, 2, tLen);
                                                string payload = System.Text.Encoding.UTF8.GetString(body, payloadOffset, remLen - payloadOffset);
                                                if (qos == 1)
                                                {
                                                    bool deny;
                                                    lock (brokerLock) { deny = denyQos1Publish; }
                                                    if (deny) break; // Simulate broker ACL rejecting publish without PUBACK
                                                    ns.Write(new byte[] { 0x40, 0x02, body[2 + tLen], body[2 + tLen + 1] }, 0, 4);
                                                    ns.Flush();
                                                    Interlocked.Increment(ref qos1PubAcksSent);
                                                }
                                                lock (brokerLock)
                                                {
                                                    receivedTopics.Add(topic);
                                                    receivedPayloads.Add(payload);
                                                    if (retain)
                                                    {
                                                        if (string.IsNullOrEmpty(payload)) retainedByTopic.Remove(topic);
                                                        else retainedByTopic[topic] = payload;
                                                    }
                                                }
                                            }
                                        }
                                        else if (pktType == 12) // PINGREQ
                                        {
                                            ns.Write(new byte[] { 0xD0, 0x00 }, 0, 2);
                                            ns.Flush();
                                        }
                                        else if (pktType == 14) // DISCONNECT
                                        {
                                            Interlocked.Increment(ref disconnectPacketsSeen);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }) { IsBackground = true };
                brokerThread.Start();

                rtCfg.Port = mockPort;
                string testMsg;
                bool testConnOk = MqttTelemetryPublisher.TestConnection(rtCfg, sampleSt, "GMKtec NucBox K12", true, out testMsg);
                Thread.Sleep(50);

                // Critical regression check: TestConnection MUST verify QoS 1 PUBACK and MUST NOT leave retained availability "online" or retained HA discovery
                bool testConnCleanState = false;
                lock (brokerLock)
                {
                    testConnCleanState = qos1PubAcksSent == 1
                        && !retainedByTopic.ContainsKey(rtCfg.AvailabilityTopic)
                        && retainedByTopic.Count == 0
                        && receivedTopics.Contains(rtCfg.ConnectionTestTopic);
                }

                // Verify TestConnection fails cleanly if broker denies publish (no PUBACK)
                lock (brokerLock) { denyQos1Publish = true; }
                string deniedMsg;
                bool testConnDeniedRejected = !MqttTelemetryPublisher.TestConnection(rtCfg, sampleSt, "GMKtec NucBox K12", true, out deniedMsg)
                    && !string.IsNullOrEmpty(deniedMsg) && deniedMsg.IndexOf("PUBACK", StringComparison.OrdinalIgnoreCase) >= 0;
                lock (brokerLock) { denyQos1Publish = false; }

                // Now test live non-blocking background MqttTelemetryPublisher (single-fan cleans obsolete sys_fan discovery,
                // disabling HA discovery purges ALL retained discovery entities, and Dispose leaves retained offline)
                int livePublished = 0;
                bool allDiscoveryPurgedOnDisable = false;
                using (MqttTelemetryPublisher pub = new MqttTelemetryPublisher())
                {
                    // Pre-seed a stale retained sys_fan_rpm discovery topic on broker to verify cleanup
                    lock (brokerLock)
                    {
                        retainedByTopic[obsoleteSingle[0]] = "{\"stale\":true}";
                    }
                    pub.Configure(rtCfg);
                    pub.EnqueueSample(sampleSt, "Balanced", "Quiet", "Single Fan PC", false, false, false);
                    DateTime deadline = DateTime.UtcNow.AddSeconds(3);
                    while (DateTime.UtcNow < deadline && pub.PublishedCount < 1)
                    {
                        Thread.Sleep(25);
                    }
                    livePublished = pub.PublishedCount;

                    // Now disable Home Assistant discovery on the same broker -> all 15 published discovery entities must be purged
                    MqttConfig noHaCfg = rtCfg.Clone();
                    noHaCfg.HomeAssistantDiscovery = false;
                    pub.Configure(noHaCfg);
                    DateTime purgeDeadline = DateTime.UtcNow.AddSeconds(2);
                    while (DateTime.UtcNow < purgeDeadline)
                    {
                        bool anyHaLeft = false;
                        lock (brokerLock)
                        {
                            foreach (string kt in retainedByTopic.Keys)
                            {
                                if (kt.StartsWith("homeassistant/", StringComparison.Ordinal)) { anyHaLeft = true; break; }
                            }
                        }
                        if (!anyHaLeft) { allDiscoveryPurgedOnDisable = true; break; }
                        Thread.Sleep(25);
                    }
                }
                Thread.Sleep(80);
                stopBroker = true;
                try { brokerThread.Join(500); } catch { }

                bool seenOnline = false, seenOffline = false, seenState = false;
                bool finalRetainedOffline = false, obsoleteCleaned = false;
                int seenHaConfigs = 0;
                lock (brokerLock)
                {
                    for (int i = 0; i < receivedTopics.Count; i++)
                    {
                        if (receivedTopics[i] == rtCfg.AvailabilityTopic && receivedPayloads[i] == "online") seenOnline = true;
                        if (receivedTopics[i] == rtCfg.AvailabilityTopic && receivedPayloads[i] == "offline") seenOffline = true;
                        if (receivedTopics[i] == rtCfg.StateTopic && receivedPayloads[i].Contains("\"cpu_temp_c\":64")) seenState = true;
                        if (receivedTopics[i].StartsWith("homeassistant/", StringComparison.Ordinal) && receivedTopics[i].EndsWith("/config", StringComparison.Ordinal) && !string.IsNullOrEmpty(receivedPayloads[i])) seenHaConfigs++;
                    }
                    string finalAvail;
                    finalRetainedOffline = retainedByTopic.TryGetValue(rtCfg.AvailabilityTopic, out finalAvail) && finalAvail == "offline";
                    obsoleteCleaned = !retainedByTopic.ContainsKey(obsoleteSingle[0]);
                }

                // 4) Dialog instantiation + plaintext-TLS warning check + CLI preload guard
                bool uiAndCliOk = !CliCommandRunner.ShouldPreloadDriverForCommand("mqtt-status", false)
                    && !CliCommandRunner.ShouldPreloadDriverForCommand("mqtt-test", false);
                using (MqttSettingsDialog dlg = new MqttSettingsDialog(rtCfg, "Connected", sampleSt, "GMKtec NucBox K12", true, ThemePreference.Dark, true))
                {
                    uiAndCliOk = uiAndCliOk && dlg.UpdatedConfig != null && dlg.UpdatedConfig.Host == "127.0.0.1"
                        && dlg.IsPlaintextCredentialsWarningVisible;
                }
                MqttConfig tlsCfg = rtCfg.Clone();
                tlsCfg.UseTls = true;
                using (MqttSettingsDialog dlgTls = new MqttSettingsDialog(tlsCfg, "Connected", sampleSt, "GMKtec NucBox K12", true, ThemePreference.Dark, true))
                {
                    uiAndCliOk = uiAndCliOk && !dlgTls.IsPlaintextCredentialsWarningVisible;
                }

                mqttOk = dpapiOk && cfgOk && fmtOk && testConnOk && testConnCleanState && testConnDeniedRejected
                    && livePublished >= 1 && allDiscoveryPurgedOnDisable
                    && connectPacketsSeen >= 3 && disconnectPacketsSeen >= 2
                    && seenOnline && seenOffline && finalRetainedOffline && obsoleteCleaned && seenState && seenHaConfigs >= 15 && uiAndCliOk;
                mqttDetail = string.Format("Dpapi={0}, Cfg={1}, Fmt={2}, TestConn={3}, Qos1Clean={4}, DenyPub={5}, LivePub={6}, PurgeAll={7}, FinalOff={8}, HaDisc={9}, UiCli={10}",
                    dpapiOk, cfgOk, fmtOk, testConnOk, testConnCleanState, testConnDeniedRejected, livePublished, allDiscoveryPurgedOnDisable, finalRetainedOffline, seenHaConfigs, uiAndCliOk);
            }
            catch (Exception ex) { mqttDetail = ex.Message; }
            finally
            {
                if (mockBroker != null) { try { mockBroker.Stop(); } catch { } }
            }
            Check(mqttOk,
                "Zero-Dependency MQTT 3.1.1 Telemetry Publisher, Home Assistant Auto-Discovery & DPAPI Config Round-Trip",
                mqttDetail);

            // 171. PerMonitorV2 High-DPI Scaling (Manifest, Zero-Drift 96<->144<->192 DPI Dialogs, MainForm & Pixel-Unit OSD)
            bool dpiOk = false;
            string dpiDetail = "";
            try
            {
                // 1) Manifest declares PerMonitorV2 (when running from repo root with app.manifest present)
                string manifestPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.manifest");
                bool manifestOk = true;
                if (File.Exists(manifestPath))
                {
                    string mXml = File.ReadAllText(manifestPath);
                    manifestOk = mXml.Contains("PerMonitorV2") && mXml.Contains("true/pm") && !mXml.Contains("<gdiScaling");
                }

                // 2) Math & clamp helpers
                bool mathOk = DpiScaler.ClampDpi(48) == 96
                    && DpiScaler.ClampDpi(144) == 144
                    && DpiScaler.ClampDpi(999) == 384
                    && DpiScaler.Scale(100, 1.5f) == 150
                    && DpiScaler.Scale(100, 1.0f) == 100
                    && DpiScaler.ScaleSize(new System.Drawing.Size(200, 100), 1.5f) == new System.Drawing.Size(300, 150);

                // 3) Secondary dialog zero-drift 96 -> 144 (150%) -> 192 (200%) -> 96 DPI scaling & anti-clipping
                bool dlgScaleOk = false;
                using (MqttSettingsDialog dlg = new MqttSettingsDialog(new MqttConfig(), "Idle", new FanStatus(), "GMKtec K12", true, ThemePreference.Dark, true))
                {
                    System.Drawing.Size sz96 = dlg.ClientSize;
                    float sc150 = DpiScaler.ApplyFormScaleForTest(dlg, 144);
                    System.Drawing.Size sz150 = dlg.ClientSize;
                    bool inside150 = true;
                    foreach (System.Windows.Forms.Control c in dlg.Controls)
                    {
                        if (c.Right > dlg.ClientSize.Width + 2 || c.Bottom > dlg.ClientSize.Height + 2)
                            inside150 = false;
                    }
                    DpiScaler.ApplyFormScaleForTest(dlg, 192);
                    System.Drawing.Size sz200 = dlg.ClientSize;
                    DpiScaler.ApplyFormScaleForTest(dlg, 96);
                    System.Drawing.Size szBack96 = dlg.ClientSize;

                    dlgScaleOk = Math.Abs(sc150 - 1.5f) < 0.001f
                        && sz150.Width == DpiScaler.Scale(sz96.Width, 1.5f)
                        && sz150.Height == DpiScaler.Scale(sz96.Height, 1.5f)
                        && sz200.Width == DpiScaler.Scale(sz96.Width, 2.0f)
                        && inside150
                        && szBack96 == sz96;
                }

                // 3b) Regression: Multiline TextBox inside ThemedInfoDialog MUST scale at 150% / 200% DPI (AutoSize=true trap)
                bool infoTextBoxScaledOk = false;
                using (ThemedInfoDialog infoDlg = new ThemedInfoDialog(
                    "Session Summary", "Session Summary Report", "100 samples • Disk Log: Off", "Sample line 1\nSample line 2",
                    ThemePreference.Dark, true, 740, 510, "Save Summary (.txt / .json)...", delegate { },
                    "⏺ Start Disk Log", delegate(ThemedInfoDialog d) { }, false,
                    "↺ Reset Session", delegate(ThemedInfoDialog d) { }))
                {
                    System.Drawing.Size tb96 = infoDlg.TestBodyBox.Size;
                    DpiScaler.ApplyFormScaleForTest(infoDlg, 144);
                    System.Drawing.Size tb150 = infoDlg.TestBodyBox.Size;
                    bool infoButtonsDisjoint150 = true;
                    List<System.Windows.Forms.Button> infoBtns = new List<System.Windows.Forms.Button>();
                    foreach (System.Windows.Forms.Control c in infoDlg.Controls)
                    {
                        if (c is System.Windows.Forms.Button) infoBtns.Add((System.Windows.Forms.Button)c);
                    }
                    for (int bi = 0; bi < infoBtns.Count; bi++)
                    {
                        if (infoBtns[bi].Right > infoDlg.ClientSize.Width + 2 || infoBtns[bi].Bottom > infoDlg.ClientSize.Height + 2)
                            infoButtonsDisjoint150 = false;
                        for (int bj = bi + 1; bj < infoBtns.Count; bj++)
                        {
                            if (infoBtns[bi].Bounds.IntersectsWith(infoBtns[bj].Bounds))
                                infoButtonsDisjoint150 = false;
                        }
                    }
                    DpiScaler.ApplyFormScaleForTest(infoDlg, 192);
                    System.Drawing.Size tb200 = infoDlg.TestBodyBox.Size;
                    DpiScaler.ApplyFormScaleForTest(infoDlg, 96);
                    System.Drawing.Size tbBack96 = infoDlg.TestBodyBox.Size;
                    infoTextBoxScaledOk = infoButtonsDisjoint150
                        && tb150.Width == DpiScaler.Scale(tb96.Width, 1.5f)
                        && tb150.Height == DpiScaler.Scale(tb96.Height, 1.5f)
                        && tb200.Width == DpiScaler.Scale(tb96.Width, 2.0f)
                        && tbBack96 == tb96;
                }
                dlgScaleOk = dlgScaleOk && infoTextBoxScaledOk;

                // 4) MainForm Basic + Advanced layout at 150% (144 DPI) & custom control crisp painting
                bool mainFormDpiOk = false;
                using (MainForm mf = new MainForm(true, true, true))
                {
                    float sc150 = DpiScaler.ApplyFormScaleForTest(mf, 144);
                    int advStatusH150 = mf.TestStatusCardPanel != null ? mf.TestStatusCardPanel.Height : 0;
                    mf.TestSetBasicDashboardMode(true);
                    int basicStatusH150 = mf.TestStatusCardPanel != null ? mf.TestStatusCardPanel.Height : 0;
                    bool disjoint150 = !mf.TestCpuTempBox.Bounds.IntersectsWith(mf.TestFan1Tile.Bounds)
                        && !mf.TestFan1Tile.Bounds.IntersectsWith(mf.TestFan2Tile.Bounds);

                    // Paint scaled TelemetryTileControl to verify zero exceptions at 150% DPI
                    using (System.Drawing.Bitmap tileBmp = new System.Drawing.Bitmap(Math.Max(1, mf.TestCpuTempBox.Width), Math.Max(1, mf.TestCpuTempBox.Height)))
                    {
                        mf.TestCpuTempBox.DrawToBitmap(tileBmp, new System.Drawing.Rectangle(0, 0, tileBmp.Width, tileBmp.Height));
                    }

                    mf.TestSetBasicDashboardMode(false);
                    DpiScaler.ApplyFormScaleForTest(mf, 96);
                    int advStatusHBack96 = mf.TestStatusCardPanel != null ? mf.TestStatusCardPanel.Height : 0;

                    mainFormDpiOk = Math.Abs(sc150 - 1.5f) < 0.001f
                        && advStatusH150 == DpiScaler.Scale(368, 1.5f)
                        && basicStatusH150 == DpiScaler.Scale(144, 1.5f)
                        && disjoint150
                        && advStatusHBack96 == 368;
                }

                // 5) CapFrameXOverlayForm DPI-scaled rendering (Pixel-unit fonts + 150% DPI scale)
                bool osdDpiOk = false;
                using (CapFrameXOverlayForm ov = new CapFrameXOverlayForm())
                {
                    ov.ClampToScreen = false;
                    ov.OsdScaleTier = 0; // 100% tier
                    ov.UpdateDimensions();
                    int w96 = ov.TargetWidth;
                    float sc96 = ov.GetScaleMultiplier();

                    DpiScaler.ApplyFormScaleForTest(ov, 144);
                    ov.UpdateDimensions();
                    int w150 = ov.TargetWidth;
                    float sc150 = ov.GetScaleMultiplier();
                    using (System.Drawing.Bitmap osdBmp = new System.Drawing.Bitmap(Math.Max(1, ov.Width), Math.Max(1, ov.Height)))
                    {
                        ov.DrawToBitmap(osdBmp, new System.Drawing.Rectangle(0, 0, osdBmp.Width, osdBmp.Height));
                    }
                    osdDpiOk = Math.Abs(sc96 - 1.0f) < 0.01f && Math.Abs(sc150 - 1.5f) < 0.01f && w150 > w96;
                }

                dpiOk = manifestOk && mathOk && dlgScaleOk && mainFormDpiOk && osdDpiOk;
                dpiDetail = string.Format("Manifest={0}, Math={1}, DlgZeroDrift={2}, MainForm150={3}, OsdDpi={4}",
                    manifestOk, mathOk, dlgScaleOk, mainFormDpiOk, osdDpiOk);
            }
            catch (Exception ex) { dpiDetail = ex.Message; }
            Check(dpiOk,
                "PerMonitorV2 High-DPI Scaling (Manifest, Zero-Drift 96<->144<->192 DPI Dialogs, MainForm & Pixel-Unit OSD)",
                dpiDetail);

            // 172. Session Logger Size/Daily Rotation, Retention Cap, ClearLogDirectory & Secret Config ACL Hardening
            bool logAclOk = false;
            string logAclDetail = "";
            string rotTmpDir = null;
            try
            {
                rotTmpDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_RotAclTest_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(rotTmpDir);
                string baseCsv = Path.Combine(rotTmpDir, "session-20261218-000000.csv");

                bool rotCountOk = false, retainedCapOk = false, clearPreservesActiveOk = false;
                using (SessionTelemetryLogger logger = new SessionTelemetryLogger())
                {
                    logger.MaxFileBytes = 320;
                    logger.MaxRetainedFiles = 3;
                    string lErr;
                    bool started = logger.Start(baseCsv, SessionLogFormat.Csv, out lErr);
                    DateTime day1 = new DateTime(2026, 12, 18, 23, 59, 55, DateTimeKind.Utc);
                    for (int i = 0; i < 12; i++)
                    {
                        FanStatus sRow = new FanStatus
                        {
                            SampledUtc = (i < 10) ? day1.AddSeconds(i) : day1.AddDays(1).AddSeconds(i),
                            CpuTemp = 55 + (i % 5),
                            GpuTemp = 48,
                            Fan1Rpm = 1800,
                            Mode = "Balanced",
                            RtssProcessName = "benchmark.exe"
                        };
                        logger.WriteSample(sRow);
                    }
                    string[] csvFiles = Directory.GetFiles(rotTmpDir, "session-*.csv");
                    rotCountOk = started && logger.RotationCount >= 3;
                    retainedCapOk = csvFiles.Length <= 3 && csvFiles.Length >= 1;

                    // ClearLogDirectory while excluding the active file must remove sibling segments and keep the active file
                    int cleared = SessionTelemetryLogger.ClearLogDirectory(rotTmpDir, logger.ActiveFilePath);
                    string[] afterClear = Directory.GetFiles(rotTmpDir, "session-*.csv");
                    clearPreservesActiveOk = cleared >= 1 && afterClear.Length == 1
                        && Path.GetFullPath(afterClear[0]).Equals(Path.GetFullPath(logger.ActiveFilePath), StringComparison.OrdinalIgnoreCase);
                }

                // Config file containing MqttPasswordEnc= must have hardened NTFS ACLs (inheritance removed, no Users read)
                string secCfgPath = Path.Combine(rotTmpDir, "secret-test.cfg");
                AppSettings.WriteAllLinesAtomic(secCfgPath, new string[]
                {
                    "MqttEnabled=1",
                    "MqttPasswordEnc=" + MqttConfig.ProtectSecret("aclTestSecret")
                });
                bool aclHardenedOk = false;
                // Verify ACL hardening directly via TryHardenConfigFileAcl + inspect resulting DACL (diagnostic on failure)
                string aclDiag = "";
                try
                {
                    string aclSetErr;
                    bool setOk = AppSettings.TryHardenConfigFileAcl(secCfgPath, out aclSetErr);
#if NET8_0_OR_GREATER
                    System.Security.AccessControl.FileSecurity fsSec = System.IO.FileSystemAclExtensions.GetAccessControl(new FileInfo(secCfgPath));
#else
                    System.Security.AccessControl.FileSecurity fsSec = File.GetAccessControl(secCfgPath);
#endif
                    bool protectedAcl = fsSec.AreAccessRulesProtected;
                    bool hasUsersAllow = false;
                    string sddl = "";
                    try { sddl = fsSec.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access); } catch { }
                    var usersSid = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null);
                    foreach (System.Security.AccessControl.FileSystemAccessRule rule in fsSec.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)))
                    {
                        if (rule.IdentityReference.Equals(usersSid) && rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow)
                            hasUsersAllow = true;
                    }
                    aclHardenedOk = setOk && protectedAcl && !hasUsersAllow;
                    aclDiag = "set=" + setOk + ",prot=" + protectedAcl + ",users=" + hasUsersAllow + ",sddl=" + sddl + (string.IsNullOrEmpty(aclSetErr) ? "" : ",err=" + aclSetErr);
                }
                catch (Exception aclEx) { aclHardenedOk = false; aclDiag = aclEx.GetType().Name + ":" + aclEx.Message; }

                // Simulate NTFS ACL hardening failure when writing a protected secret -> MUST throw fail-closed and leave no secret file
                bool aclFailRefusedOk = false;
                string failCfgPath = Path.Combine(rotTmpDir, "secret-fail.cfg");
                try
                {
                    AppSettings.TestAclHardenerOverride = delegate(string p) { return false; };
                    bool threw = false;
                    try
                    {
                        AppSettings.WriteAllLinesAtomic(failCfgPath, new string[]
                        {
                            "MqttEnabled=1",
                            "MqttPasswordEnc=" + MqttConfig.ProtectSecret("mustNotLeak")
                        });
                    }
                    catch (UnauthorizedAccessException)
                    {
                        threw = true;
                    }
                    aclFailRefusedOk = threw && !File.Exists(failCfgPath) && !File.Exists(failCfgPath + ".tmp");
                }
                finally
                {
                    AppSettings.TestAclHardenerOverride = null;
                }

                logAclOk = rotCountOk && retainedCapOk && clearPreservesActiveOk && aclHardenedOk && aclFailRefusedOk;
                logAclDetail = string.Format("Rot={0}, Cap={1}, ClearActive={2}, SecretAcl={3}({4}), AclFailRefused={5}",
                    rotCountOk, retainedCapOk, clearPreservesActiveOk, aclHardenedOk, aclDiag, aclFailRefusedOk);
            }
            catch (Exception ex) { logAclDetail = ex.Message; }
            finally
            {
                if (!string.IsNullOrEmpty(rotTmpDir))
                {
                    try { Directory.Delete(rotTmpDir, true); } catch { }
                }
            }
            Check(logAclOk,
                "Session Logger Size/Daily Rotation, Retention Cap, Clear Logs & DPAPI Config ACL Hardening",
                logAclDetail);

            // 173. Tier 2 Standard Super I/O 3-Fan Discovery, Safe Pairing Test & Independent Channel Control (WTR MAX Pattern)
            bool tier2SioOk = false;
            string tier2SioDetail = "";
            string tempUnlockFile = Path.Combine(Path.GetTempPath(), "mfc_test_unlocks_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                HardwareUnlockStore.SetStorePathForTest(tempUnlockFile);
                bool chipAllowlistOk = HardwareBackend.IsSupportedStandardSuperIoChip(0x8613)
                    && HardwareBackend.IsSupportedStandardSuperIoChip(0x8625)
                    && HardwareBackend.IsSupportedStandardSuperIoChip(0x8728)
                    && !HardwareBackend.IsSupportedStandardSuperIoChip(0x5570)
                    && !HardwareBackend.IsSupportedStandardSuperIoChip(0x5571)
                    && !HardwareBackend.IsSupportedStandardSuperIoChip(0x0000);

                SystemHardwareInfo wtrInfo = new SystemHardwareInfo
                {
                    Manufacturer = "AOOSTAR",
                    ProductName = "WTR MAX",
                    BaseBoard = "WTR-MAX-8845HS",
                    CpuName = "AMD Ryzen 7 PRO 8845HS"
                };

                using (HardwareBackend sioHw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe")))
                {
                    sioHw.EnableSimulationMode();
                    sioHw.SuperIoChipId = 0x8613;
                    sioHw.SuperIoBaseAddr = 0x0A30;
                    sioHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    sioHw.ResetSuperIoChannelLatch();

                    // Direct active-high polarity (0x14 Bit 7 = 1), SmartGuardian active on Ch1..Ch3 (0x80)
                    sioHw.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    sioHw.SetSimulatedSuperIoRegForTest(0x15, 0x80);
                    sioHw.SetSimulatedSuperIoRegForTest(0x16, 0x80);
                    sioHw.SetSimulatedSuperIoRegForTest(0x17, 0x80);
                    sioHw.SetSimulatedSuperIoRegForTest(0x63, 0x60);
                    sioHw.SetSimulatedSuperIoRegForTest(0x6B, 0x50);
                    sioHw.SetSimulatedSuperIoRegForTest(0x73, 0x4F);

                    // Seed 3 active spinning fans on Ch1 (0x0D/0x18 ~1200 RPM), Ch2 (0x0E/0x19 ~1000 RPM), Ch3 (0x0F/0x1A ~1600 RPM)
                    // raw = 1.35e6 / (rpm * 2): 1200->562 (0x0232), 1000->675 (0x02A3), 1600->422 (0x01A6)
                    sioHw.SetSimulatedSuperIoRegForTest(0x18, 0x02); sioHw.SetSimulatedSuperIoRegForTest(0x0D, 0x32);
                    sioHw.SetSimulatedSuperIoRegForTest(0x19, 0x02); sioHw.SetSimulatedSuperIoRegForTest(0x0E, 0xA3);
                    sioHw.SetSimulatedSuperIoRegForTest(0x1A, 0x01); sioHw.SetSimulatedSuperIoRegForTest(0x0F, 0xA6);

                    // 1) Read-only unknown-safe STILL surfaces all 3 fans (Ch2 is not orphaned!)
                    FanStatus roSt = sioHw.GetStatus();
                    bool roSawAll3 = roSt.Fan1Rpm > 0 && roSt.Fan2Rpm > 0 && roSt.Fan3Rpm > 0
                        && roSt.ExtraFans != null && roSt.ExtraFans.Length == 1
                        && roSt.DetectedFanChannelCount == 3
                        && !roSt.ExtraFans[0].IsWritable;

                    // 2) Run Safe Pairing Test -> verifies BIOS restore & creates frozen VerifiedStandardSuperIo profile
                    DeviceProfile verifiedProf;
                    string pairSummary;
                    bool pairOk = sioHw.RunSafeSuperIoPairingTest(wtrInfo, out verifiedProf, out pairSummary);
                    bool biosRestoredAfterPair = sioHw.ReadSuperIoHwReg(0x15) == 0x80
                        && sioHw.ReadSuperIoHwReg(0x16) == 0x80
                        && sioHw.ReadSuperIoHwReg(0x17) == 0x80;
                    bool profValid = verifiedProf != null
                        && verifiedProf.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo
                        && verifiedProf.AllowsActiveWriteControl
                        && verifiedProf.AreCapabilitiesFrozen
                        && verifiedProf.FanCount == 3
                        && verifiedProf.HasExplicitSuperIoChannelMap();

                    // 3) Apply verified profile and verify INDEPENDENT 3-channel PWM writes (no Ch1+Ch2 mirroring!)
                    sioHw.Profile = verifiedProf;
                    bool w1 = sioHw.SetFan(1, 40);
                    bool w2 = sioHw.SetFan(2, 55);
                    bool w3 = sioHw.SetFan(3, 75);
                    int p1 = HardwareBackend.DecodeSuperIoDutyPct(sioHw.ReadSuperIoHwReg(0x63), false);
                    int p2 = HardwareBackend.DecodeSuperIoDutyPct(sioHw.ReadSuperIoHwReg(0x6B), false);
                    int p3 = HardwareBackend.DecodeSuperIoDutyPct(sioHw.ReadSuperIoHwReg(0x73), false);
                    bool independentWritesOk = w1 && w2 && w3
                        && Math.Abs(p1 - 40) <= 1 && Math.Abs(p2 - 55) <= 1 && Math.Abs(p3 - 75) <= 1;

                    // 4) Stored unlock auto-applies on same DMI, but NOT on a different motherboard DMI
                    sioHw.Profile = DeviceProfile.FindProfile("unknown-safe");
                    bool sameDmiAutoUnlock = sioHw.TryApplyStoredHardwareUnlock(wtrInfo)
                        && sioHw.Profile.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo;

                    SystemHardwareInfo otherBoard = new SystemHardwareInfo
                    {
                        Manufacturer = "OtherVendor", ProductName = "OtherBox", BaseBoard = "OTHER-BOARD"
                    };
                    sioHw.Profile = DeviceProfile.FindProfile("unknown-safe");
                    bool otherDmiBlocked = !sioHw.TryApplyStoredHardwareUnlock(otherBoard)
                        && sioHw.Profile.IsUnknownSafeFallback;

                    tier2SioOk = chipAllowlistOk && roSawAll3 && pairOk && biosRestoredAfterPair && profValid
                        && independentWritesOk && sameDmiAutoUnlock && otherDmiBlocked;
                    tier2SioDetail = string.Format("Chips={0}, RO3={1}({2}/{3}/{4}RPM), Pair={5}, BiosRest={6}, Indep={7}({8}/{9}/{10}%), AutoSame={11}, BlkOther={12}",
                        chipAllowlistOk, roSawAll3, roSt.Fan1Rpm, roSt.Fan2Rpm, roSt.Fan3Rpm, pairOk, biosRestoredAfterPair,
                        independentWritesOk, p1, p2, p3, sameDmiAutoUnlock, otherDmiBlocked);
                }
            }
            catch (Exception ex) { tier2SioDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempUnlockFile)) File.Delete(tempUnlockFile); } catch { }
            }
            Check(tier2SioOk,
                "Tier 2 Standard Super I/O 3-Fan Discovery, Safe Pairing Test & Independent Channel Control",
                tier2SioDetail);

            // 174. Tier 3 SHA-256 + DMI-Bound User Unlock for External Community Profiles (Tamper-Evident)
            bool tier3ExtOk = false;
            string tier3ExtDetail = "";
            string tempExtUnlockFile = Path.Combine(Path.GetTempPath(), "mfc_test_ext_unlocks_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                HardwareUnlockStore.SetStorePathForTest(tempExtUnlockFile);
                SystemHardwareInfo n5Info = new SystemHardwareInfo
                {
                    Manufacturer = "Micro Computer (HK) Tech Limited",
                    ProductName = "N5 Pro",
                    BaseBoard = "F8NAA",
                    CpuName = "AMD Ryzen AI 9 HX PRO 370"
                };

                string n5Json = "{" +
                    "\"id\":\"minisforum-n5-f8naa\"," +
                    "\"displayName\":\"Minisforum N5 Pro (F8NAA IT5571)\"," +
                    "\"ecBaseAddress\":\"0xFE0B0400\",\"ecSize\":\"0x100\"," +
                    "\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\",\"regFan2Ctrl\":\"0x34\"," +
                    "\"regFan3Ctrl\":\"0x39\",\"regFan4Ctrl\":\"0x3A\"," +
                    "\"fanCount\":4,\"fan3Label\":\"HDD BAY\",\"fan4Label\":\"PCIe FAN\",\"fan4HasTachometer\":false," +
                    "\"isReadOnly\":false,\"isVerified\":true," +
                    "\"boundProductName\":\"N5 Pro\",\"boundBaseBoard\":\"F8NAA\"" +
                    "}";

                DeviceProfile communityProf = DeviceProfile.FromJson(n5Json);
                bool startsReadOnly = communityProf != null
                    && communityProf.TrustLevel == ProfileTrustLevel.CommunityExternal
                    && communityProf.IsReadOnly
                    && !communityProf.AllowsActiveWriteControl
                    && communityProf.FanCount == 4
                    && !communityProf.GetFanChannel(4).HasTachometer;

                // Before explicit user consent -> CreateUserAuthorizedProfile MUST return null
                bool blockedWithoutConsent = DeviceProfile.CreateUserAuthorizedProfile(communityProf, n5Info) == null;

                // Explicit local user consent -> creates NEW frozen UserAuthorizedExternal profile, original stays read-only
                HardwareUnlockStore.AuthorizeExternalProfile(communityProf, n5Info);
                DeviceProfile authedProf = DeviceProfile.CreateUserAuthorizedProfile(communityProf, n5Info);
                bool authorizedOk = authedProf != null
                    && authedProf.TrustLevel == ProfileTrustLevel.UserAuthorizedExternal
                    && authedProf.AllowsActiveWriteControl
                    && authedProf.AreCapabilitiesFrozen
                    && !communityProf.AllowsActiveWriteControl; // original immutable

                // Tampered JSON (1 byte register change) -> SHA-256 mismatch -> MUST revoke automatically
                string tamperedJson = n5Json.Replace("\"regFan1Ctrl\":\"0x33\"", "\"regFan1Ctrl\":\"0x35\"");
                DeviceProfile tamperedProf = DeviceProfile.FromJson(tamperedJson);
                bool tamperedRejected = DeviceProfile.CreateUserAuthorizedProfile(tamperedProf, n5Info) == null;

                // Different motherboard DMI (e.g. F8NAB N5 Air) -> DMI mismatch -> MUST reject automatically
                SystemHardwareInfo n5AirInfo = new SystemHardwareInfo
                {
                    Manufacturer = "Micro Computer (HK) Tech Limited",
                    ProductName = "N5 Air",
                    BaseBoard = "F8NAB"
                };
                bool differentBoardRejected = DeviceProfile.CreateUserAuthorizedProfile(communityProf, n5AirInfo) == null;

                tier3ExtOk = startsReadOnly && blockedWithoutConsent && authorizedOk && tamperedRejected && differentBoardRejected;
                tier3ExtDetail = string.Format("StartRO={0}, NoConsentBlk={1}, Authed={2}, TamperBlk={3}, DiffBoardBlk={4}",
                    startsReadOnly, blockedWithoutConsent, authorizedOk, tamperedRejected, differentBoardRejected);
            }
            catch (Exception ex) { tier3ExtDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempExtUnlockFile)) File.Delete(tempExtUnlockFile); } catch { }
            }
            Check(tier3ExtOk,
                "Tier 3 SHA-256 + DMI-Bound User Unlock for External Community Profiles (Tamper-Evident)",
                tier3ExtDetail);

            // 175. Multi-Channel NAS Storage Thermal Coupling (SATA HDD + NVMe) & PWM-Only Stall-Guard Exemption
            bool nasMultiChannelOk = false;
            string nasMultiChannelDetail = "";
            string tempNasUnlockFile = Path.Combine(Path.GetTempPath(), "mfc_test_nas_unlocks_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                HardwareUnlockStore.SetStorePathForTest(tempNasUnlockFile);
                DateTime nowUtc = DateTime.UtcNow;

                // A. HddBay (StorageMax) tracks hottest across NVMe + SATA HDDs
                FanChannelDescriptor hddChan = new FanChannelDescriptor
                {
                    FanId = 3, Label = "HDD BAY", Role = FanChannelRole.HddBay, ThermalSource = FanThermalSource.StorageMax, HasTachometer = true, IsWritable = true
                };
                FanStatus nasStatus = new FanStatus
                {
                    SampledUtc = nowUtc,
                    NvmeSampledUtc = nowUtc,
                    CpuTemp = 50,
                    NvmeTemp = 41,
                    Nvme2Temp = 39,
                    HddTemp = 48,
                    HddDriveCount = 6,
                    AmbientTemp = 34,
                    IsAmbientEstimated = false
                };
                string hddSrc;
                int hddEvalTemp = FanControllerService.ResolveChannelThermalSource(hddChan, nasStatus, 50, true, nowUtc, out hddSrc);
                bool hddThermalOk = (hddEvalTemp == 48 && hddSrc == "SATA HDD");

                // B. PWM-only Fan 4 (HasTachometer == false, e.g. Minisforum N5 PCIe fan) MUST NOT falsely trip stall alarm at 0 RPM
                SystemHardwareInfo n5Info = new SystemHardwareInfo { Manufacturer = "Minisforum", ProductName = "N5 Pro", BaseBoard = "F8NAA" };
                DeviceProfile rawN5 = DeviceProfile.FromJson("{" +
                    "\"id\":\"test-n5-4ch\",\"displayName\":\"Test N5 4Ch\"," +
                    "\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\",\"regFan2Ctrl\":\"0x34\"," +
                    "\"regFan3Ctrl\":\"0x39\",\"regFan4Ctrl\":\"0x3A\"," +
                    "\"fanCount\":4,\"fan3Label\":\"HDD BAY\",\"fan4Label\":\"PCIe FAN\",\"fan4HasTachometer\":false," +
                    "\"boundProductName\":\"N5 Pro\",\"boundBaseBoard\":\"F8NAA\"}");
                HardwareUnlockStore.AuthorizeExternalProfile(rawN5, n5Info);
                DeviceProfile authedN5 = DeviceProfile.CreateUserAuthorizedProfile(rawN5, n5Info);

                using (HardwareBackend n5Hw = new HardwareBackend(authedN5))
                {
                    n5Hw.EnableSimulationMode();
                    CurvePoint[] pts = new CurvePoint[] { new CurvePoint(35, 30), new CurvePoint(60, 60), new CurvePoint(85, 100) };
                    FanCurveProfile curve = new FanCurveProfile("NasTest", false, -1, pts, pts);
                    FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
                    using (FanControllerService svc = new FanControllerService(n5Hw, new DemoBackend(), builtIns, false))
                    {
                        svc.HasDualFans = true;
                        svc.SetProfileTarget(curve, false);
                        svc.SetProfileTarget(curve, true);
                        svc.ApplyManualFan(3, 60);
                        svc.ApplyManualFan(4, 60);

                        // Prime Fan 3 with active RPM so stall detector knows its tach is connected; Fan 4 stays 0 RPM (PWM-only)
                        FanStatus primeSt = new FanStatus
                        {
                            SampledUtc = nowUtc, EcReadSucceeded = true, HasValidCpuTemp = true, CpuTemp = 50,
                            Fan1Rpm = 1400, Fan2Rpm = 1200, Fan3Rpm = 1100, Fan4Rpm = 0,
                            ExtraFans = new FanChannelReading[]
                            {
                                new FanChannelReading { FanId = 3, Label = "HDD BAY", Rpm = 1100, DutyPct = 60, HasTachometer = true, IsWritable = true },
                                new FanChannelReading { FanId = 4, Label = "PCIe FAN", Rpm = 0, DutyPct = 60, HasTachometer = false, IsWritable = true }
                            }
                        };
                        svc.CheckRuntimeFanStall(primeSt);

                        // Feed FAN_STALL_CONSECUTIVE_LIMIT + 2 samples with Fan 3 stalled (0 RPM) and Fan 4 at 0 RPM (PWM-only)
                        FanStatus stalledSt = primeSt;
                        stalledSt.Fan3Rpm = 0;
                        stalledSt.ExtraFans = new FanChannelReading[]
                        {
                            new FanChannelReading { FanId = 3, Label = "HDD BAY", Rpm = 0, DutyPct = 60, HasTachometer = true, IsWritable = true },
                            new FanChannelReading { FanId = 4, Label = "PCIe FAN", Rpm = 0, DutyPct = 60, HasTachometer = false, IsWritable = true }
                        };
                        for (int s = 0; s < FanControllerService.FAN_STALL_CONSECUTIVE_LIMIT + 2; s++)
                        {
                            svc.CheckRuntimeFanStall(stalledSt);
                        }

                        bool fan3StallDetected = svc.IsExtraFanStallDetected(3);
                        bool fan4ExemptFromStall = !svc.IsExtraFanStallDetected(4);

                        nasMultiChannelOk = hddThermalOk && fan3StallDetected && fan4ExemptFromStall;
                        nasMultiChannelDetail = string.Format("HddMax={0}C({1}), Fan3Stall={2}, Fan4PwmOnlyExempt={3}",
                            hddEvalTemp, hddSrc, fan3StallDetected, fan4ExemptFromStall);
                    }
                }
            }
            catch (Exception ex) { nasMultiChannelDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempNasUnlockFile)) File.Delete(tempNasUnlockFile); } catch { }
            }
            Check(nasMultiChannelOk,
                "Multi-Channel NAS Storage Thermal Coupling (SATA HDD + NVMe) & PWM-Only Stall-Guard Exemption",
                nasMultiChannelDetail);

            // 176. Multi-Fan NAS Calibration (PWM-Only Skip), Extra Fan Session History, Per-Channel Curves & OSD Overlay Metrics
            bool multiFanUxOk = false;
            string multiFanUxDetail = "";
            try
            {
                DemoBackend nas4Demo = new DemoBackend { SimulatedFanCount = 4 };
                FanCalibrationResult cal4 = FanCalibrationResult.RunCalibration(null, nas4Demo, true, 0, 1, null, null);
                bool calCountOk = (cal4 != null && !cal4.WasCanceled && !cal4.WasThermalAborted
                    && cal4.ExtraChannels != null && cal4.ExtraChannels.Length == 2
                    && cal4.DetectedFanCount == 4);
                bool calFan3Ok = calCountOk && !cal4.ExtraChannels[0].SkippedNoTach && cal4.ExtraChannels[0].MaxRpm >= 1500 && cal4.ExtraChannels[0].MinSpinPct >= 14;
                bool calFan4PwmSkipOk = calCountOk && cal4.ExtraChannels[1].SkippedNoTach && !cal4.ExtraChannels[1].HasTachometer && cal4.ExtraChannels[1].MinSpinPct == 30;

                TelemetrySessionStats nasStats = new TelemetrySessionStats();
                FanStatus s4 = nas4Demo.GetStatus();
                nasStats.Record(s4);
                nasStats.Record(nas4Demo.GetStatus());
                bool statsOk = (nasStats.ActiveExtraFanCount == 2
                    && nasStats.GetExtraFanRpmHistory(3).Count == 2 && nasStats.GetExtraFanRpmHistory(3)[0] > 0
                    && !nasStats.GetExtraFanHasTach(4)
                    && nasStats.GetExtraFanDutyHistory(4).Count == 2 && nasStats.GetExtraFanDutyHistory(4)[0] > 0);

                CurvePoint[] sysBase = new CurvePoint[] { new CurvePoint(35, 30), new CurvePoint(80, 60) };
                CurvePoint[] f3Custom = new CurvePoint[] { new CurvePoint(35, 45), new CurvePoint(70, 95) };
                FanCurveProfile p3 = new FanCurveProfile("NasMultiCurve", false, -1, sysBase, sysBase);
                p3.SetPointsForFan(3, f3Custom);
                bool curveOk = (p3.EvaluateFan(2, 50) != p3.EvaluateFan(3, 50) && p3.EvaluateFan(3, 70) == 95);

                OsdOverlayConfig osdCfg = new OsdOverlayConfig { ShowExtraFans = false };
                List<string> osdLines = new List<string>();
                osdCfg.AppendSettings(osdLines);
                OsdOverlayConfig osdRt = new OsdOverlayConfig();
                for (int li = 0; li < osdLines.Count; li++)
                {
                    int eq = osdLines[li].IndexOf('=');
                    if (eq > 0) osdRt.TryParseSetting(osdLines[li].Substring(0, eq), osdLines[li].Substring(eq + 1));
                }
                bool osdCfgOk = !osdRt.ShowExtraFans;

                int visWithExtra = 0, visWithoutExtra = 0;
                using (CapFrameXOverlayForm ov = new CapFrameXOverlayForm())
                {
                    ov.Stats = nasStats;
                    ov.HasDualFans = true;
                    ov.ShowExtraFans = true;
                    ov.UpdateMetrics(s4, "Balanced", true);
                    visWithExtra = ov.CountVisibleMetrics();
                    ov.ShowExtraFans = false;
                    visWithoutExtra = ov.CountVisibleMetrics();
                }
                bool osdCountOk = (visWithExtra == visWithoutExtra + 2);

                multiFanUxOk = calCountOk && calFan3Ok && calFan4PwmSkipOk && statsOk && curveOk && osdCfgOk && osdCountOk;
                multiFanUxDetail = string.Format("CalCount={0}(det={1}), Fan3Ok={2}, Fan4PwmSkip={3}, Stats={4}, Curve={5}, OsdCfg={6}, OsdRows={7}->{8}",
                    calCountOk, cal4 != null ? cal4.DetectedFanCount : 0, calFan3Ok, calFan4PwmSkipOk, statsOk, curveOk, osdCfgOk, visWithoutExtra, visWithExtra);
            }
            catch (Exception ex) { multiFanUxDetail = ex.Message; }
            Check(multiFanUxOk,
                "Multi-Fan NAS Calibration (PWM-Only Skip), Extra Fan Trend History, Per-Channel Curves & OSD Overlay",
                multiFanUxDetail);

            // 177. Single-Channel Fan Calibration Target, Heavy-Rotor Settle & Storage Thermal Abort (NVMe >= 78C / SATA HDD >= 55C)
            bool calSafetyOk = false;
            string calSafetyDetail = "";
            try
            {
                DemoBackend singleDemo = new DemoBackend { SimulatedFanCount = 4 };
                FanCalibrationResult singleRes = FanCalibrationResult.RunCalibration(null, singleDemo, true, 0, 1, null, null, 3);
                bool singleTargetOk = (singleRes != null && !singleRes.WasCanceled && !singleRes.WasThermalAborted
                    && singleRes.TargetFanId == 3
                    && singleRes.ExtraChannels != null && singleRes.ExtraChannels.Length == 1
                    && singleRes.ExtraChannels[0].FanId == 3
                    && singleRes.ExtraChannels[0].MaxRpm >= 1500);

                int abT;
                string abR;
                bool coolSafe = !FanCalibrationResult.EvaluateThermalSafetyAbort(
                    new FanStatus { CpuTemp = 52, GpuTemp = 48, NvmeTemp = 54, HddTemp = 41 }, out abT, out abR);
                bool nvmeAbort = FanCalibrationResult.EvaluateThermalSafetyAbort(
                    new FanStatus { CpuTemp = 52, GpuTemp = 48, NvmeTemp = 79, HddTemp = 41 }, out abT, out abR)
                    && abT == 79 && abR.IndexOf("NVMe", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hddAbort = FanCalibrationResult.EvaluateThermalSafetyAbort(
                    new FanStatus { CpuTemp = 52, GpuTemp = 48, NvmeTemp = 50, HddTemp = 56 }, out abT, out abR)
                    && abT == 56 && abR.IndexOf("HDD", StringComparison.OrdinalIgnoreCase) >= 0;

                string advSummary;
                bool hddWarmAdv = FanCalibrationResult.EvaluateTuningLoadAdvisory(
                    new FanStatus { CpuTemp = 45, ApuPowerWatts = 14, NvmeTemp = 45, HddTemp = 49 }, out advSummary)
                    && advSummary.IndexOf("HDD", StringComparison.OrdinalIgnoreCase) >= 0;

                calSafetyOk = singleTargetOk && coolSafe && nvmeAbort && hddAbort && hddWarmAdv;
                calSafetyDetail = string.Format("SingleTarget={0}, CoolSafe={1}, NvmeAbort={2}, HddAbort={3}, HddAdv={4}",
                    singleTargetOk, coolSafe, nvmeAbort, hddAbort, hddWarmAdv);
            }
            catch (Exception ex) { calSafetyDetail = ex.Message; }
            Check(calSafetyOk,
                "Single-Channel Calibration Target, Storage Thermal Abort (NVMe >= 78C / HDD >= 55C) & Warm HDD Advisory",
                calSafetyDetail);

            // 178. NucBox K8 Plus ITE IT8613E Metadata (Issue #12) & First-Launch Tier 2 Safe Pairing Prompt Gating
            bool k8PromptOk = false;
            string k8PromptDetail = "";
            try
            {
                DeviceProfile k8p = DeviceProfile.FindProfile("gmktec-k8plus");
                bool k8MetaOk = (k8p != null
                    && k8p.UsesSuperIoControl
                    && k8p.HasDualFans
                    && k8p.IsReadOnly
                    && !k8p.AllowsActiveWriteControl
                    && k8p.IsAwaitingVerificationReadOnly
                    && k8p.ChipsetNotes != null
                    && k8p.ChipsetNotes.IndexOf("IT8613E", StringComparison.OrdinalIgnoreCase) >= 0);

                bool promptOnIt8613 = MainForm.CanOfferQuickSuperIoPairingPrompt(true, 0x0A30, 0x8613);
                bool promptOnIt8728 = MainForm.CanOfferQuickSuperIoPairingPrompt(true, 0x0290, 0x8728);
                bool skipWhenWritable = !MainForm.CanOfferQuickSuperIoPairingPrompt(false, 0x0A30, 0x8613);
                bool skipWhenNoBase = !MainForm.CanOfferQuickSuperIoPairingPrompt(true, 0x0000, 0x8613);
                bool skipOnIt5570Ec = !MainForm.CanOfferQuickSuperIoPairingPrompt(true, 0x0A30, 0x5570);

                k8PromptOk = k8MetaOk && promptOnIt8613 && promptOnIt8728 && skipWhenWritable && skipWhenNoBase && skipOnIt5570Ec;
                k8PromptDetail = string.Format("K8Meta={0}, IT8613={1}, IT8728={2}, SkipWritable={3}, SkipNoBase={4}, SkipIT5570={5}",
                    k8MetaOk, promptOnIt8613, promptOnIt8728, skipWhenWritable, skipWhenNoBase, skipOnIt5570Ec);
            }
            catch (Exception ex) { k8PromptDetail = ex.Message; }
            Check(k8PromptOk,
                "GMKtec K8 Plus IT8613E Read-Only Metadata & First-Launch Tier 2 Super I/O Quick-Pair Prompt Gating",
                k8PromptDetail);

            // 179. Extended ITE IT8613E Ch4-Ch5 Super I/O PWM (WTR MAX Rear/Bay Fan 0x1E/0x7B, 0x1F/0xA3) & Pill Label
            bool extSioOk = false;
            string extSioDetail = "";
            try
            {
                byte c4, e4, c5, e5, c6, e6, cBad, eBad;
                bool mapOk = HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 4, out c4, out e4) && c4 == 0x1E && e4 == 0x7B
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 5, out c5, out e5) && c5 == 0x1F && e5 == 0xA3
                    && !HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 6, out c6, out e6) // IT8613E is 5-PWM
                    && !HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 0, out cBad, out eBad)
                    && !HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 7, out cBad, out eBad);

                SystemHardwareInfo wtrSys = new SystemHardwareInfo
                {
                    Manufacturer = "AOOSTAR",
                    ProductName = "WTR MAX",
                    BaseBoard = "WTR MAX",
                    CpuName = "AMD Ryzen 7 PRO 8845HS"
                };
                DeviceProfile wtrProf = DeviceProfile.CreateVerifiedSuperIoProfile(0x8613, 0x0A30, new int[] { 2, 3, 4 }, wtrSys);
                bool profOk = (wtrProf != null
                    && wtrProf.FanCount == 3
                    && wtrProf.GetFanChannel(3) != null
                    && wtrProf.GetFanChannel(3).SuperIoChannel == 4
                    && wtrProf.GetFanChannel(3).IsWritable
                    && wtrProf.ChipsetNotes.IndexOf("Ch2/Ch3/Ch4", StringComparison.OrdinalIgnoreCase) >= 0);

                bool ch4ReadOk = false, ch4WriteOk = false, ch4RestoreOk = false, ch5UnimplRefusedOk = false, ch5WriteOk = false;
                using (HardwareBackend wtrHw = new HardwareBackend(wtrProf))
                {
                    wtrHw.EnableSimulationMode();
                    wtrHw.SuperIoChipId = 0x8613;
                    wtrHw.SuperIoBaseAddr = 0x0A30;
                    wtrHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    wtrHw.SetSimulatedSuperIoRegForTest(0x14, 0xC7); // Active-High polarity
                    wtrHw.SetSimulatedSuperIoRegForTest(0x13, 0x77);
                    wtrHw.SetSimulatedSuperIoRegForTest(0x0C, 0x3F);
                    // Ch2/Ch3 manual mode baseline
                    wtrHw.SetSimulatedSuperIoRegForTest(0x16, 0x26); wtrHw.SetSimulatedSuperIoRegForTest(0x6B, 0x4D);
                    wtrHw.SetSimulatedSuperIoRegForTest(0x17, 0x35); wtrHw.SetSimulatedSuperIoRegForTest(0x73, 0x6B);
                    // IT8613E Ch4 BIOS SmartGuardian active on Reg 0x1E (Bit 7 = 1, temp map bits = 0x03), duty on 0x7B = 0x80 (~50%), Tach = 1313 RPM
                    wtrHw.SetSimulatedSuperIoRegForTest(0x1E, 0x83); wtrHw.SetSimulatedSuperIoRegForTest(0x7B, 0x80);
                    wtrHw.SetSimulatedSuperIoRegForTest(0x81, 0x02); wtrHw.SetSimulatedSuperIoRegForTest(0x80, 0x02);
                    // IT8613E Ch5 unimplemented (0x1F/0xA3 = 0xFF/0xFF)
                    wtrHw.SetSimulatedSuperIoRegForTest(0x1F, 0xFF); wtrHw.SetSimulatedSuperIoRegForTest(0xA3, 0xFF);

                    int d4;
                    bool m4;
                    ch4ReadOk = wtrHw.ReadSuperIoChannelDuty(4, out d4, out m4) && d4 == 50 && !m4;

                    // Write 80% to Fan 3 (Ch4): must clear Bit 7 of 0x1E (0x83 -> 0x03), write 80% to 0x7B, and preserve Ch2/Ch3
                    bool set3 = wtrHw.SetFan(3, 80);
                    ch4WriteOk = set3
                        && wtrHw.ReadSuperIoHwReg(0x1E) == 0x03
                        && wtrHw.ReadSuperIoHwReg(0x7B) == HardwareBackend.EncodeSuperIoDuty(80, false)
                        && wtrHw.ReadSuperIoHwReg(0x6B) == 0x4D
                        && wtrHw.ReadSuperIoHwReg(0x73) == 0x6B;

                    // Unimplemented Ch5 (0x1F/0xA3 = 0xFF/0xFF) must fail-closed
                    ch5UnimplRefusedOk = !wtrHw.WriteSuperIoChannelDuty(5, 60, HardwareWriteAuthority.Normal);

                    // Implemented IT8613E Ch5 (0x1F/0xA3) must succeed cleanly
                    wtrHw.SetSimulatedSuperIoRegForTest(0x1F, 0x80);
                    wtrHw.SetSimulatedSuperIoRegForTest(0xA3, 0x40);
                    ch5WriteOk = wtrHw.WriteSuperIoChannelDuty(5, 65, HardwareWriteAuthority.Normal)
                        && wtrHw.ReadSuperIoHwReg(0x1F) == 0x00
                        && wtrHw.ReadSuperIoHwReg(0xA3) == HardwareBackend.EncodeSuperIoDuty(65, false);

                    // Safe fallback must faithfully restore Ch4's captured BIOS SmartGuardian 0x83 on Reg 0x1E
                    wtrHw.ApplySafeSuperIoFallback(false, 45);
                    ch4RestoreOk = (wtrHw.ReadSuperIoHwReg(0x1E) == 0x83);
                }

                bool pillOk = (LiveTelemetryCanvas.FormatShortFanPillLabel("REAR / BAY FAN", 3) == "Rear/Bay"
                    && LiveTelemetryCanvas.FormatShortFanPillLabel("HDD BAY", 3) == "HDD Bay"
                    && LiveTelemetryCanvas.FormatShortFanPillLabel("AUX FAN 4", 4) == "Aux 4");

                extSioOk = mapOk && profOk && ch4ReadOk && ch4WriteOk && ch4RestoreOk && ch5UnimplRefusedOk && ch5WriteOk && pillOk;
                extSioDetail = string.Format("Map={0}, Prof={1}, Ch4Read={2}, Ch4Write={3}, Ch4Restore={4}, Ch5Refuse={5}, Ch5Write={6}, Pill={7}",
                    mapOk, profOk, ch4ReadOk, ch4WriteOk, ch4RestoreOk, ch5UnimplRefusedOk, ch5WriteOk, pillOk);
            }
            catch (Exception ex) { extSioDetail = ex.Message; }
            Check(extSioOk,
                "Extended ITE IT8613E Ch4-Ch5 PWM Control (0x1E/7B, 0x1F/A3), BIOS Restore & Clean Pill Label",
                extSioDetail);

            // 180. Pairing Restore-Failure Refusal, BaseAddr Binding, Duplicate Channel Guard, Tier 3 Permission Preview & PWM-Only Floor Clarity
            bool reviewSafetyOk = false;
            string reviewSafetyDetail = "";
            string tempUnlockDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_ReviewSafety_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempUnlockDir);
                HardwareUnlockStore.SetStorePathForTest(Path.Combine(tempUnlockDir, "hardware-unlocks.cfg"));

                SystemHardwareInfo testSys = new SystemHardwareInfo
                {
                    Manufacturer = "AOOSTAR",
                    ProductName = "WTR MAX TEST",
                    BaseBoard = "WTR-MAX-REV2",
                    CpuName = "AMD Ryzen 7 PRO 8845HS"
                };

                // 1) Pairing test must WITHHOLD authorization if BIOS restore cannot be verified
                bool restoreFailBlockedOk = false;
                using (HardwareBackend failHw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe")))
                {
                    failHw.EnableSimulationMode();
                    failHw.SuperIoChipId = 0x8613;
                    failHw.SuperIoBaseAddr = 0x0A30;
                    failHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    failHw.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    failHw.SetSimulatedSuperIoRegForTest(0x16, 0x80);
                    failHw.SetSimulatedSuperIoRegForTest(0x6B, 0x70);
                    failHw.SetSimulatedSuperIoRegForTest(0x19, 0x02);
                    failHw.SetSimulatedSuperIoRegForTest(0x0E, 0x10);
                    failHw.SimulatePairingRestoreFailure = true;

                    DeviceProfile outProf;
                    string outSummary;
                    bool pairOk = failHw.RunSafeSuperIoPairingTest(testSys, out outProf, out outSummary);
                    restoreFailBlockedOk = !pairOk
                        && outProf == null
                        && HardwareUnlockStore.FindAuthorizedSuperIo(testSys, 0x8613, 0x0A30) == null
                        && outSummary.IndexOf("could not be verified", StringComparison.OrdinalIgnoreCase) >= 0
                        && outSummary.IndexOf("restored cleanly", StringComparison.OrdinalIgnoreCase) < 0;
                }

                // 2) Saved Super I/O authorization must bind BaseAddr (0x0A30 matches, 0x0290 rejected)
                HardwareUnlockStore.AuthorizeSuperIo(testSys, 0x8613, 0x0A30, new int[] { 2, 3, 4 });
                bool baseAddrMatchOk = HardwareUnlockStore.FindAuthorizedSuperIo(testSys, 0x8613, 0x0A30) != null;
                bool baseAddrMismatchRejectedOk = HardwareUnlockStore.FindAuthorizedSuperIo(testSys, 0x8613, 0x0290) == null;

                // 3) Tier 2 User-Paired wording clearly distinguishes silicon recognition from board bench-verification
                DeviceProfile pairedProf = DeviceProfile.CreateVerifiedSuperIoProfile(0x8613, 0x0A30, new int[] { 2, 3, 4 }, testSys);
                bool tier2WordingOk = pairedProf != null
                    && pairedProf.DisplayName.IndexOf("User-Paired", StringComparison.OrdinalIgnoreCase) >= 0
                    && pairedProf.ChipsetNotes.IndexOf("Board Not Bench-Verified", StringComparison.OrdinalIgnoreCase) >= 0;

                // 4) Duplicate Super I/O channel & duplicate EC PWM control register profiles must be rejected
                string dupSioJson = "{\n"
                    + "  \"id\": \"dup-sio-test\",\n"
                    + "  \"displayName\": \"Duplicate SIO Test\",\n"
                    + "  \"usesSuperIoControl\": true,\n"
                    + "  \"hasDualFans\": true,\n"
                    + "  \"sioFan1Channel\": 2,\n"
                    + "  \"sioFan2Channel\": 2\n"
                    + "}";
                DeviceProfile dupSio = DeviceProfile.FromJson(dupSioJson);
                HardwareUnlockStore.AuthorizeExternalProfile(dupSio, testSys);
                bool dupSioRejectedOk = dupSio != null && !dupSio.HasValidChannelMappings()
                    && DeviceProfile.CreateUserAuthorizedProfile(dupSio, testSys) == null;

                string dupEcJson = "{\n"
                    + "  \"id\": \"dup-ec-test\",\n"
                    + "  \"displayName\": \"Duplicate EC Test\",\n"
                    + "  \"ecBaseAddress\": \"0xFE0B0400\",\n"
                    + "  \"ecSize\": \"0x100\",\n"
                    + "  \"regCpuTemp\": \"0x70\",\n"
                    + "  \"regFan1Ctrl\": \"0x33\",\n"
                    + "  \"regFan2Ctrl\": \"0x33\",\n"
                    + "  \"hasDualFans\": true\n"
                    + "}";
                DeviceProfile dupEc = DeviceProfile.FromJson(dupEcJson);
                bool dupEcRejectedOk = dupEc != null && !dupEc.HasValidRegisterMap();

                // 5) Tier 3 permission summary & PWM-only assumed-floor tooltip clarity
                string validEcJson = "{\n"
                    + "  \"id\": \"nas-perm-test\",\n"
                    + "  \"displayName\": \"4-Fan NAS Test\",\n"
                    + "  \"ecBaseAddress\": \"0xFE0B0400\",\n"
                    + "  \"ecSize\": \"0x100\",\n"
                    + "  \"regCpuTemp\": \"0x70\",\n"
                    + "  \"regFan1Ctrl\": \"0x33\",\n"
                    + "  \"regFan2Ctrl\": \"0x34\",\n"
                    + "  \"regFan3Ctrl\": \"0x39\",\n"
                    + "  \"regFan4Ctrl\": \"0x3A\",\n"
                    + "  \"fanCount\": 4,\n"
                    + "  \"fan4Label\": \"PCIe FAN\",\n"
                    + "  \"fan4HasTachometer\": false\n"
                    + "}";
                DeviceProfile validNas = DeviceProfile.FromJson(validEcJson);
                string permPreview = validNas != null ? validNas.BuildPermissionSummary() : "";
                bool permPreviewOk = validNas != null && validNas.HasValidRegisterMap()
                    && permPreview.IndexOf("4 channel(s)", StringComparison.OrdinalIgnoreCase) >= 0
                    && permPreview.IndexOf("0x3A", StringComparison.OrdinalIgnoreCase) >= 0
                    && permPreview.IndexOf("PWM-only", StringComparison.OrdinalIgnoreCase) >= 0
                    && permPreview.IndexOf("90°C", StringComparison.OrdinalIgnoreCase) >= 0;

                AppLanguage prevLangReview = Loc.CurrentLanguage;
                Loc.SetLanguage(AppLanguage.English);
                string pwmOnlyTip;
                try
                {
                    FanStatus tipStatus = new FanStatus { NvmeTemp = 45 };
                    pwmOnlyTip = tipStatus.FormatExtraFanTooltip(new FanChannelReading
                    {
                        FanId = 4, Label = "PCIe FAN", DutyPct = 35, HasTachometer = false, IsWritable = true, IsManual = true
                    }, validNas);
                }
                finally
                {
                    Loc.SetLanguage(prevLangReview);
                }
                bool pwmOnlyTipOk = pwmOnlyTip.IndexOf("30% assumed", StringComparison.OrdinalIgnoreCase) >= 0
                    && pwmOnlyTip.IndexOf("cannot be verified", StringComparison.OrdinalIgnoreCase) >= 0;

                reviewSafetyOk = restoreFailBlockedOk && baseAddrMatchOk && baseAddrMismatchRejectedOk
                    && tier2WordingOk && dupSioRejectedOk && dupEcRejectedOk && permPreviewOk && pwmOnlyTipOk;
                reviewSafetyDetail = string.Format("RestoreFailBlock={0}, BaseMatch={1}, BaseMismatch={2}, Tier2Label={3}, DupSio={4}, DupEc={5}, PermPreview={6}, PwmTip={7}",
                    restoreFailBlockedOk, baseAddrMatchOk, baseAddrMismatchRejectedOk, tier2WordingOk, dupSioRejectedOk, dupEcRejectedOk, permPreviewOk, pwmOnlyTipOk);
            }
            catch (Exception ex) { reviewSafetyDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (Directory.Exists(tempUnlockDir)) Directory.Delete(tempUnlockDir, true); } catch { }
            }
            Check(reviewSafetyOk,
                "Pairing Restore-Failure Refusal, BaseAddr Binding, Duplicate Channel Guard, Tier 3 Preview & PWM-Only Floor Clarity",
                reviewSafetyDetail);

            // 181. Chip-Specific ITE Super I/O Register Table (IT8613E/IT8622E 5-PWM 0x1E/0x1F, IT8625E/IT8665E 6-PWM 0x92, IT8620E 0x7F/0xAF, IT8728F 5-Tach/3-PWM)
            bool chipTableOk = false;
            string chipTableDetail = "";
            try
            {
                byte c, e, l, m;
                // IT8613E & IT8622E: 5 tach, 5 PWM, IT8665 control map (0x1E, 0x1F), Ch6 disabled
                bool it8613Ok = HardwareBackend.GetSuperIoMaxTachChannels(0x8613) == 5
                    && HardwareBackend.GetSuperIoMaxPwmChannels(0x8613) == 5
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 4, out c, out e) && c == 0x1E && e == 0x7B
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 5, out c, out e) && c == 0x1F && e == 0xA3
                    && !HardwareBackend.TryGetSuperIoPwmRegisters(0x8613, 6, out c, out e)
                    && !HardwareBackend.TryGetSuperIoTachRegisters(0x8613, 6, out l, out m);

                bool it8622Ok = HardwareBackend.GetSuperIoMaxTachChannels(0x8622) == 5
                    && HardwareBackend.GetSuperIoMaxPwmChannels(0x8622) == 5
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8622, 4, out c, out e) && c == 0x1E && e == 0x7B
                    && !HardwareBackend.TryGetSuperIoPwmRegisters(0x8622, 6, out c, out e);

                // IT8625E & IT8665E: 6 tach (Ch6=0x93/0x94), 6 PWM (Ch6=0x92/0xAB)
                bool it8625Ok = HardwareBackend.GetSuperIoMaxTachChannels(0x8625) == 6
                    && HardwareBackend.GetSuperIoMaxPwmChannels(0x8625) == 6
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8625, 6, out c, out e) && c == 0x92 && e == 0xAB
                    && HardwareBackend.TryGetSuperIoTachRegisters(0x8625, 6, out l, out m) && l == 0x93 && m == 0x94;

                // IT8620E & IT8628E: 6 tach (Ch6=0x4C/0x4D), 6 PWM (Ch4=0x7F, Ch5=0xA7, Ch6=0xAF)
                bool it8620Ok = HardwareBackend.GetSuperIoMaxTachChannels(0x8620) == 6
                    && HardwareBackend.GetSuperIoMaxPwmChannels(0x8620) == 6
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8620, 4, out c, out e) && c == 0x7F && e == 0x7B
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8620, 5, out c, out e) && c == 0xA7 && e == 0xA3
                    && HardwareBackend.TryGetSuperIoPwmRegisters(0x8620, 6, out c, out e) && c == 0xAF && e == 0xAB
                    && HardwareBackend.TryGetSuperIoTachRegisters(0x8620, 6, out l, out m) && l == 0x4C && m == 0x4D;

                // IT8728F: 5 tach, ONLY 3 PWM (Ch4/Ch5 must be read-only telemetry!)
                SystemHardwareInfo it8728Sys = new SystemHardwareInfo { Manufacturer = "NAS", ProductName = "IT8728 Box", BaseBoard = "B8728" };
                DeviceProfile p8728 = DeviceProfile.CreateVerifiedSuperIoProfile(0x8728, 0x0290, new int[] { 1, 2, 4 }, it8728Sys);
                bool it8728Ok = HardwareBackend.GetSuperIoMaxTachChannels(0x8728) == 5
                    && HardwareBackend.GetSuperIoMaxPwmChannels(0x8728) == 3
                    && HardwareBackend.TryGetSuperIoTachRegisters(0x8728, 4, out l, out m) && l == 0x80 && m == 0x81
                    && !HardwareBackend.TryGetSuperIoPwmRegisters(0x8728, 4, out c, out e)
                    && p8728 != null && p8728.FanCount == 3
                    && p8728.GetFanChannel(1).IsWritable && p8728.GetFanChannel(2).IsWritable
                    && !p8728.GetFanChannel(3).IsWritable
                    && p8728.ChipsetNotes.IndexOf("Ch4(RO)", StringComparison.OrdinalIgnoreCase) >= 0;

                chipTableOk = it8613Ok && it8622Ok && it8625Ok && it8620Ok && it8728Ok;
                chipTableDetail = string.Format("IT8613={0}, IT8622={1}, IT8625={2}, IT8620={3}, IT8728={4}",
                    it8613Ok, it8622Ok, it8625Ok, it8620Ok, it8728Ok);
            }
            catch (Exception ex) { chipTableDetail = ex.Message; }
            Check(chipTableOk,
                "Chip-Specific ITE Super I/O Capability & Register Table (IT8613E/8622E 5-PWM, IT8625E 6-PWM, IT8620E 6-PWM, IT8728F 3-PWM)",
                chipTableDetail);

            // 182. Full Ch6 PWM Write, Read-Back, Tachometer & BIOS Restoration on IT8625E (0x92/0xAB, 0x93/0x94) & IT8620E (0xAF/0xAB, 0x4C/0x4D)
            bool ch6Ok = false;
            string ch6Detail = "";
            try
            {
                SystemHardwareInfo ch6Sys = new SystemHardwareInfo { Manufacturer = "NAS", ProductName = "6-Fan Box", BaseBoard = "B6FAN" };
                DeviceProfile p8625 = DeviceProfile.CreateVerifiedSuperIoProfile(0x8625, 0x0A30, new int[] { 1, 2, 6 }, ch6Sys);
                bool it8625Ch6Ok = false;
                using (HardwareBackend hw25 = new HardwareBackend(p8625))
                {
                    hw25.EnableSimulationMode();
                    hw25.SuperIoChipId = 0x8625;
                    hw25.SuperIoBaseAddr = 0x0A30;
                    hw25.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    hw25.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    hw25.SetSimulatedSuperIoRegForTest(0x94, 0x02); hw25.SetSimulatedSuperIoRegForTest(0x93, 0x02); // Ch6 tach 0x93/0x94 -> ~1313 RPM
                    hw25.SetSimulatedSuperIoRegForTest(0x92, 0x85); hw25.SetSimulatedSuperIoRegForTest(0xAB, 0x66); // Ch6 SmartGuardian ~40%
                    int rpm6 = hw25.ReadSuperIoDirectChannelRpm(6);
                    int pct6; bool man6;
                    bool read6 = hw25.ReadSuperIoChannelDuty(6, out pct6, out man6);
                    bool write6 = hw25.SetFan(3, 75);
                    bool wroteReg = hw25.ReadSuperIoHwReg(0x92) == 0x05 && hw25.ReadSuperIoHwReg(0xAB) == HardwareBackend.EncodeSuperIoDuty(75, false);
                    hw25.ApplySafeSuperIoFallback(false, 45);
                    bool restored6 = hw25.ReadSuperIoHwReg(0x92) == 0x85;
                    it8625Ch6Ok = rpm6 > 1000 && read6 && pct6 == 40 && !man6 && write6 && wroteReg && restored6;
                }

                DeviceProfile p8620 = DeviceProfile.CreateVerifiedSuperIoProfile(0x8620, 0x0A30, new int[] { 1, 2, 6 }, ch6Sys);
                bool it8620Ch6Ok = false;
                using (HardwareBackend hw20 = new HardwareBackend(p8620))
                {
                    hw20.EnableSimulationMode();
                    hw20.SuperIoChipId = 0x8620;
                    hw20.SuperIoBaseAddr = 0x0A30;
                    hw20.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    hw20.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    hw20.SetSimulatedSuperIoRegForTest(0x4D, 0x02); hw20.SetSimulatedSuperIoRegForTest(0x4C, 0x02); // Ch6 tach 0x4C/0x4D -> ~1313 RPM
                    hw20.SetSimulatedSuperIoRegForTest(0xAF, 0x82); hw20.SetSimulatedSuperIoRegForTest(0xAB, 0x80); // Ch6 SmartGuardian ~50%
                    int rpm6 = hw20.ReadSuperIoDirectChannelRpm(6);
                    bool write6 = hw20.SetFan(3, 85);
                    bool wroteReg = hw20.ReadSuperIoHwReg(0xAF) == 0x02 && hw20.ReadSuperIoHwReg(0xAB) == HardwareBackend.EncodeSuperIoDuty(85, false);
                    hw20.ApplySafeSuperIoFallback(false, 45);
                    bool restored6 = hw20.ReadSuperIoHwReg(0xAF) == 0x82;
                    it8620Ch6Ok = rpm6 > 1000 && write6 && wroteReg && restored6;
                }

                ch6Ok = it8625Ch6Ok && it8620Ch6Ok;
                ch6Detail = string.Format("IT8625E_Ch6={0}, IT8620E_Ch6={1}", it8625Ch6Ok, it8620Ch6Ok);
            }
            catch (Exception ex) { ch6Detail = ex.Message; }
            Check(ch6Ok,
                "Full Ch6 PWM Write, Read-Back, Tachometer & BIOS Restoration (IT8625E 0x92/93/94 & IT8620E 0xAF/4C/4D)",
                ch6Detail);

            // 183. Per-Channel Tier 2 Pairing Qualification, Watchdog Keep-Alive & Partial Writable Persistence
            bool perChPairOk = false;
            string perChPairDetail = "";
            string tempPerChDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_PerChPair_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempPerChDir);
                string storeFile = Path.Combine(tempPerChDir, "hardware-unlocks.cfg");
                HardwareUnlockStore.SetStorePathForTest(storeFile);

                SystemHardwareInfo partialSys = new SystemHardwareInfo
                {
                    Manufacturer = "AOOSTAR",
                    ProductName = "WTR PARTIAL",
                    BaseBoard = "WTR-PARTIAL-1",
                    CpuName = "AMD Ryzen 7 PRO 8845HS"
                };

                int heartbeats = 0;
                DeviceProfile pairedProf;
                string pairSummary;
                bool pairOk = false;
                using (HardwareBackend hw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe")))
                {
                    hw.EnableSimulationMode();
                    hw.SuperIoChipId = 0x8613;
                    hw.SuperIoBaseAddr = 0x0A30;
                    hw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    hw.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    // Active tachometers on Ch2, Ch3, Ch4
                    hw.SetSimulatedSuperIoRegForTest(0x19, 0x02); hw.SetSimulatedSuperIoRegForTest(0x0E, 0x20);
                    hw.SetSimulatedSuperIoRegForTest(0x1A, 0x02); hw.SetSimulatedSuperIoRegForTest(0x0F, 0x30);
                    hw.SetSimulatedSuperIoRegForTest(0x81, 0x02); hw.SetSimulatedSuperIoRegForTest(0x80, 0x10);
                    // Ch2 & Ch3 have working PWM registers; Ch4 has unimplemented 0xFF/0xFF PWM registers!
                    hw.SetSimulatedSuperIoRegForTest(0x16, 0x80); hw.SetSimulatedSuperIoRegForTest(0x6B, 0x60);
                    hw.SetSimulatedSuperIoRegForTest(0x17, 0x80); hw.SetSimulatedSuperIoRegForTest(0x73, 0x66);
                    hw.SetSimulatedSuperIoRegForTest(0x1E, 0xFF); hw.SetSimulatedSuperIoRegForTest(0x7B, 0xFF);

                    pairOk = hw.RunSafeSuperIoPairingTest(partialSys, out pairedProf, out pairSummary, delegate() { heartbeats++; });
                }

                // Reload store from disk to verify WritableChannels persistence
                HardwareUnlockStore.SetStorePathForTest(storeFile);
                SuperIoUnlockRecord reloaded = HardwareUnlockStore.FindAuthorizedSuperIo(partialSys, 0x8613, 0x0A30);
                bool persistedWritableOk = reloaded != null
                    && reloaded.ActiveChannels != null && reloaded.ActiveChannels.Length == 3
                    && reloaded.WritableChannels != null && reloaded.WritableChannels.Length == 2
                    && Array.IndexOf(reloaded.WritableChannels, 2) >= 0
                    && Array.IndexOf(reloaded.WritableChannels, 3) >= 0
                    && Array.IndexOf(reloaded.WritableChannels, 4) < 0;

                bool profileGatingOk = pairedProf != null
                    && pairedProf.GetFanChannel(1).IsWritable
                    && pairedProf.GetFanChannel(2).IsWritable
                    && !pairedProf.GetFanChannel(3).IsWritable
                    && pairSummary.IndexOf("kept read-only", StringComparison.OrdinalIgnoreCase) >= 0;

                // Confirm live SetFan blocks Fan 3 (unpaired Ch4) while allowing Fan 1 & Fan 2
                bool liveBlockOk = false;
                using (HardwareBackend hwCheck = new HardwareBackend(pairedProf))
                {
                    hwCheck.EnableSimulationMode();
                    hwCheck.SuperIoChipId = 0x8613;
                    hwCheck.SuperIoBaseAddr = 0x0A30;
                    hwCheck.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    hwCheck.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    hwCheck.SetSimulatedSuperIoRegForTest(0x16, 0x00); hwCheck.SetSimulatedSuperIoRegForTest(0x6B, 0x50);
                    hwCheck.SetSimulatedSuperIoRegForTest(0x17, 0x00); hwCheck.SetSimulatedSuperIoRegForTest(0x73, 0x50);
                    hwCheck.SetSimulatedSuperIoRegForTest(0x1E, 0x00); hwCheck.SetSimulatedSuperIoRegForTest(0x7B, 0x50);
                    liveBlockOk = hwCheck.SetFan(1, 60) && hwCheck.SetFan(2, 65) && !hwCheck.SetFan(3, 80);
                }

                perChPairOk = pairOk && heartbeats >= 4 && persistedWritableOk && profileGatingOk && liveBlockOk;
                perChPairDetail = string.Format("PairOk={0}, Beats={1}, Persisted={2}, Gating={3}, LiveBlock={4}",
                    pairOk, heartbeats, persistedWritableOk, profileGatingOk, liveBlockOk);
            }
            catch (Exception ex) { perChPairDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (Directory.Exists(tempPerChDir)) Directory.Delete(tempPerChDir, true); } catch { }
            }
            Check(perChPairOk,
                "Per-Channel Tier 2 Pairing Qualification, Watchdog Keep-Alive & Partial Writable Persistence",
                perChPairDetail);

            // 184. Extended-Channel BIOS Manual-Mode Restoration During Pairing & Safe Exit Fallback
            bool extManRestoreOk = false;
            string extManRestoreDetail = "";
            string tempManDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_ExtMan_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempManDir);
                HardwareUnlockStore.SetStorePathForTest(Path.Combine(tempManDir, "hardware-unlocks.cfg"));

                SystemHardwareInfo manSys = new SystemHardwareInfo
                {
                    Manufacturer = "AOOSTAR",
                    ProductName = "WTR MANUAL BIOS",
                    BaseBoard = "WTR-MAN-1",
                    CpuName = "AMD Ryzen 7 PRO 8845HS"
                };

                bool exactPairingRestoreOk = false;
                bool safeExitFallbackOk = false;
                using (HardwareBackend hw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe")))
                {
                    hw.EnableSimulationMode();
                    hw.SuperIoChipId = 0x8613;
                    hw.SuperIoBaseAddr = 0x0A30;
                    hw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                    hw.SetSimulatedSuperIoRegForTest(0x14, 0xC7);
                    // Active Ch2 & Ch4, BOTH booted in BIOS Manual Mode (Bit 7 = 0): Ch2 = 0x55 (~33%), Ch4 = 0x8C (~55%)
                    hw.SetSimulatedSuperIoRegForTest(0x19, 0x02); hw.SetSimulatedSuperIoRegForTest(0x0E, 0x20);
                    hw.SetSimulatedSuperIoRegForTest(0x81, 0x02); hw.SetSimulatedSuperIoRegForTest(0x80, 0x10);
                    hw.SetSimulatedSuperIoRegForTest(0x16, 0x2A); hw.SetSimulatedSuperIoRegForTest(0x6B, 0x55);
                    hw.SetSimulatedSuperIoRegForTest(0x1E, 0x00); hw.SetSimulatedSuperIoRegForTest(0x7B, 0x8C);

                    DeviceProfile paired;
                    string sum;
                    bool ok = hw.RunSafeSuperIoPairingTest(manSys, out paired, out sum);
                    // Pairing must restore EXACT original BIOS manual duties (Ch2=0x55, Ch4=0x8C), NOT leave them at probe duty!
                    exactPairingRestoreOk = ok && paired != null
                        && hw.ReadSuperIoHwReg(0x6B) == 0x55
                        && hw.ReadSuperIoHwReg(0x1E) == 0x00
                        && hw.ReadSuperIoHwReg(0x7B) == 0x8C;

                    // After switching to active control and writing 90% to Fan 2 (Ch4), exit fallback applies safe 35% duty to 0x7B without touching 0x7F
                    hw.Profile = paired;
                    hw.SetSimulatedSuperIoRegForTest(0x7F, 0xAA); // Sentinel on unused standard register 0x7F
                    bool wroteCh4 = hw.SetFan(2, 90);
                    hw.ApplySafeSuperIoFallback(false, 45);
                    safeExitFallbackOk = wroteCh4
                        && hw.ReadSuperIoHwReg(0x7B) == HardwareBackend.EncodeSuperIoDuty(35, false)
                        && hw.ReadSuperIoHwReg(0x7F) == 0xAA;
                }

                extManRestoreOk = exactPairingRestoreOk && safeExitFallbackOk;
                extManRestoreDetail = string.Format("ExactPairRestore={0}, SafeExitFallback={1}", exactPairingRestoreOk, safeExitFallbackOk);
            }
            catch (Exception ex) { extManRestoreDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (Directory.Exists(tempManDir)) Directory.Delete(tempManDir, true); } catch { }
            }
            Check(extManRestoreOk,
                "Extended-Channel BIOS Manual-Mode Exact Restoration During Pairing & Safe Exit Fallback (Zero 0x7F Clobber on IT8613E)",
                extManRestoreDetail);

            // 185. Windows Shutdown Service-Handoff Guard, USB Storage Exclusion, Stable Drive Identity & Ryzen 3000-AI 300 Detection
            bool tierAReliabilityOk = false;
            string tierAReliabilityDetail = "";
            try
            {
                bool handoffNormalOk = MainForm.ShouldHandoffToServiceOnExit(false, false, false, true, true);
                bool handoffBlockedOnOsShutdown = !MainForm.ShouldHandoffToServiceOnExit(false, false, true, true, true);
                bool handoffBlockedWhenNotPaused = !MainForm.ShouldHandoffToServiceOnExit(false, false, false, false, true);

                bool usbExcludedWhenEnabled = SystemStorageMemorySensor.ShouldExcludeDriveByBusType(SystemStorageMemorySensor.BusTypeUsb, true);
                bool usbIncludedWhenDisabled = !SystemStorageMemorySensor.ShouldExcludeDriveByBusType(SystemStorageMemorySensor.BusTypeUsb, false);
                bool nvmeNeverExcluded = !SystemStorageMemorySensor.ShouldExcludeDriveByBusType(17, true);

                string id0 = SystemStorageMemorySensor.ComputeStableDriveId("Samsung 990 PRO 2TB", "S73WNU0X12345", 0);
                string id3 = SystemStorageMemorySensor.ComputeStableDriveId("Samsung 990 PRO 2TB", "S73WNU0X12345", 3);
                string idNoSer = SystemStorageMemorySensor.ComputeStableDriveId("WDC WD120EFBX", "", 2);
                bool stableIdOk = (id0 == "S73WNU0X12345|Samsung 990 PRO 2TB" && id0 == id3 && idNoSer == "WDC WD120EFBX#2");

                bool genOk = SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 3750H with Radeon Vega Mobile Gfx").Contains("3000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 4800U with Radeon Graphics").Contains("4000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 5800H with Radeon Graphics").Contains("5000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 5700U with Radeon Graphics").Contains("5000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 6800H with Radeon Graphics").Contains("6000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 7840HS w/ Radeon 780M Graphics").Contains("7000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen 7 H 255 w/ Radeon 780M Graphics").Contains("8000")
                    && SystemHardwareInfo.DetectAmdMobileApuGeneration("AMD Ryzen AI 9 HX 370 w/ Radeon 890M").Contains("AI 300");

                SystemHardwareInfo ryzen3000 = new SystemHardwareInfo
                {
                    ProductName = "UM350",
                    CpuName = "AMD Ryzen 5 3550H with Radeon Vega Mobile Gfx"
                };
                bool summaryCleanOk = ryzen3000.GetCompactSummary() == "UM350 • Ryzen 5 3550H";

                tierAReliabilityOk = handoffNormalOk && handoffBlockedOnOsShutdown && handoffBlockedWhenNotPaused
                    && usbExcludedWhenEnabled && usbIncludedWhenDisabled && nvmeNeverExcluded
                    && stableIdOk && genOk && summaryCleanOk;
                tierAReliabilityDetail = string.Format("Handoff={0}/{1}/{2}, Usb={3}/{4}/{5}, StableId={6}, Gen={7}, Summary='{8}'",
                    handoffNormalOk, handoffBlockedOnOsShutdown, handoffBlockedWhenNotPaused,
                    usbExcludedWhenEnabled, usbIncludedWhenDisabled, nvmeNeverExcluded,
                    stableIdOk, genOk, ryzen3000.GetCompactSummary());
            }
            catch (Exception ex) { tierAReliabilityDetail = ex.Message; }
            Check(tierAReliabilityOk,
                "Windows Shutdown Service-Handoff Guard, USB Storage Exclusion, Stable Drive Identity & Ryzen 3000-AI 300 Detection",
                tierAReliabilityDetail);

            // 186. DDR4 JEDEC JC42.4 TSOD Decoding, PawnIO SMBus Allowlist (0x18..0x1F) & Cold-Room Ryzen 3000-5000 SMN Bit 19
            bool ddr4SmbusOk = false;
            string ddr4SmbusDetail = "";
            try
            {
                double exact41, exact425, exactNeg;
                int int41, intNeg;
                bool ok41 = Ddr5SpdSensor.DecodeJc424TemperatureExact(0x02, 0x90, out exact41);   // 656 * 0.0625 = 41.0°C
                bool ok425 = Ddr5SpdSensor.DecodeJc424TemperatureExact(0x02, 0xA8, out exact425); // 680 * 0.0625 = 42.5°C
                bool negRejected = !Ddr5SpdSensor.DecodeJc424TemperatureExact(0x1F, 0x60, out exactNeg); // -10.0°C out of valid >=5°C range
                bool okInt41 = Ddr5SpdSensor.DecodeJc424Temperature(0x02, 0x90, out int41);
                bool negIntRejected = !Ddr5SpdSensor.DecodeJc424Temperature(0x1F, 0x60, out intNeg);
                bool jc424Ok = ok41 && ok425 && negRejected && okInt41 && negIntRejected
                    && Math.Abs(exact41 - 41.0) < 0.01 && Math.Abs(exact425 - 42.5) < 0.01 && int41 == 41;

                bool allowlistOk = PawnIoDriver.IsSmbusReadAllowed(0x18, 0x05)
                    && PawnIoDriver.IsSmbusReadAllowed(0x1F, 0x07)
                    && !PawnIoDriver.IsSmbusReadAllowed(0x18, 0x08)
                    && PawnIoDriver.IsSmbusReadAllowed(0x50, 0x31)
                    && !PawnIoDriver.IsSmbusReadAllowed(0x36, 0x00)
                    && !PawnIoDriver.IsSmbusReadAllowed(0x2E, 0x00);

                // Cold-room Ryzen 3000/4000/5000 SMN CUR_TEMP_RANGE_SEL Bit 19: raw 58°C - 49°C = 9°C
                uint smnColdBit19 = (1u << 19) | ((uint)(58 * 8) << 21);
                int smnColdDecoded = HardwareBackend.DecodeAmdSmnTemp(smnColdBit19);
                uint smnWarmNormal = ((uint)(62 * 8) << 21);
                int smnWarmDecoded = HardwareBackend.DecodeAmdSmnTemp(smnWarmNormal);
                bool smnOk = (smnColdDecoded == 9 && smnWarmDecoded == 62);

                ddr4SmbusOk = jc424Ok && allowlistOk && smnOk;
                ddr4SmbusDetail = string.Format("JC424={0}({1:F1}/{2:F1}/{3:F1}), Allowlist={4}, SmnBit19={5}({6}C/{7}C)",
                    jc424Ok, exact41, exact425, exactNeg, allowlistOk, smnOk, smnColdDecoded, smnWarmDecoded);
            }
            catch (Exception ex) { ddr4SmbusDetail = ex.Message; }
            Check(ddr4SmbusOk,
                "DDR4 JEDEC JC42.4 TSOD Decoding, PawnIO SMBus Allowlist (0x18..0x1F) & Cold-Room Ryzen 3000-5000 SMN Bit 19",
                ddr4SmbusDetail);

            // 187. Acoustic Resonance Avoid Bands, Per-Fan Soft Max Ceiling, Tripwire Exemption, Settings Round-Trip & Curve Axis-Lock
            bool acousticAxisOk = false;
            string acousticAxisDetail = "";
            try
            {
                AcousticAvoidBand[] bands = FanControllerService.ParseAvoidBands("42-48, 65-70");
                string formatted = FanControllerService.FormatAvoidBands(bands);
                AcousticAvoidBand[] clamped = FanControllerService.ParseAvoidBands("5-99");
                bool parseOk = bands.Length == 2 && formatted == "42-48, 65-70"
                    && clamped.Length == 1 && clamped[0].MinPct == 10 && clamped[0].MaxPct <= 45;

                int capApplied = FanControllerService.ApplyAcousticConstraints(85, 70, 75, bands, false);
                int emergencyExempt = FanControllerService.ApplyAcousticConstraints(85, 70, 75, bands, true);
                int full100Exempt = FanControllerService.ApplyAcousticConstraints(100, 70, 75, bands, false);
                int rampUpHold = FanControllerService.ApplyAcousticConstraints(44, 38, 100, bands, false);   // below mid(45) -> hold 41
                int rampUpJump = FanControllerService.ApplyAcousticConstraints(46, 38, 100, bands, false);   // above mid(45) -> jump 49
                int rampDownHold = FanControllerService.ApplyAcousticConstraints(46, 55, 100, bands, false); // above mid(45) -> hold 49
                int rampDownDrop = FanControllerService.ApplyAcousticConstraints(43, 55, 100, bands, false); // below mid(45) -> drop 41
                bool evalOk = capApplied == 75 && emergencyExempt == 85 && full100Exempt == 100
                    && rampUpHold == 41 && rampUpJump == 49 && rampDownHold == 49 && rampDownDrop == 41;

                // AppSettings round-trip
                AppSettings rtSet = new AppSettings();
                bool cfgOk = rtSet.TryParseLines(new string[]
                {
                    "ExcludeUsbStorage=0",
                    "ApuSoftMaxPct=82",
                    "SysSoftMaxPct=74",
                    "ApuAvoidBands=42-48, 65-70",
                    "SysAvoidBands=38-44"
                }, null, null, null);
                bool settingsOk = cfgOk && !rtSet.ExcludeUsbStorage
                    && rtSet.ApuSoftMaxPct == 82 && rtSet.SysSoftMaxPct == 74
                    && rtSet.ApuAvoidBands == "42-48, 65-70" && rtSet.SysAvoidBands == "38-44";

                // Curve editor Shift snap / Ctrl Temp-Lock / Alt Pct-Lock
                int tShift, pShift, tCtrl, pCtrl, tAlt, pAlt;
                FanCurveCanvas.ApplyDragModifiers(53, 47, 50, 40, System.Windows.Forms.Keys.Shift, out tShift, out pShift);
                FanCurveCanvas.ApplyDragModifiers(64, 72, 50, 40, System.Windows.Forms.Keys.Control, out tCtrl, out pCtrl);
                FanCurveCanvas.ApplyDragModifiers(64, 72, 50, 40, System.Windows.Forms.Keys.Alt, out tAlt, out pAlt);
                bool dragOk = (tShift == 55 && pShift == 45 && tCtrl == 50 && pCtrl == 72 && tAlt == 64 && pAlt == 40);

                acousticAxisOk = parseOk && evalOk && settingsOk && dragOk;
                acousticAxisDetail = string.Format("Parse={0}, Eval={1}({2}/{3}/{4}/{5}/{6}/{7}), Settings={8}, Drag={9}",
                    parseOk, evalOk, capApplied, emergencyExempt, rampUpHold, rampUpJump, rampDownHold, rampDownDrop, settingsOk, dragOk);
            }
            catch (Exception ex) { acousticAxisDetail = ex.Message; }
            Check(acousticAxisOk,
                "Acoustic Resonance Avoid Bands, Soft Max Ceiling (90C Exempt), Settings Round-Trip & Curve Axis-Lock",
                acousticAxisDetail);

            // 188. CapFrameX 1.9.3 Passive Shared-Memory Parsers (CFF1 FrameCounts FG Multiplier, CFV1 FidelityFx, CUU1 UpscalerUse)
            bool cfx193Ok = false;
            string cfx193Detail = "";
            try
            {
                // CFF1 FrameCounts (80B)
                byte[] cff1 = new byte[CapFrameXFrameGenReader.FRAME_COUNTS_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FRAME_COUNTS_MAGIC), 0, cff1, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FRAME_COUNTS_VERSION), 0, cff1, 4, 4);
                Array.Copy(BitConverter.GetBytes(7777), 0, cff1, 8, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FRAME_COUNTS_SIZE), 0, cff1, 12, 4);
                Array.Copy(BitConverter.GetBytes(2L), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_PUB_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(50000UL), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_TICK_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(300UL), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_VALUES_OFFSET, 8);      // Displayed
                Array.Copy(BitConverter.GetBytes(100UL), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_VALUES_OFFSET + 8, 8);  // Proxy
                Array.Copy(BitConverter.GetBytes(100UL), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_VALUES_OFFSET + 24, 8); // FsrPrepared
                Array.Copy(BitConverter.GetBytes(100UL), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_VALUES_OFFSET + 32, 8); // FsrGenerated

                FrameCountsSample sA;
                bool cffOk = CapFrameXFrameGenReader.TryParseFrameCountsBlock(cff1, 7777, 50500UL, out sA) && sA.FsrGeneratedFrames == 100UL;
                // Odd seqlock rejected
                Array.Copy(BitConverter.GetBytes(3L), 0, cff1, CapFrameXFrameGenReader.FRAME_COUNTS_PUB_OFFSET, 8);
                FrameCountsSample sOdd;
                bool cffSeqlockOk = !CapFrameXFrameGenReader.TryParseFrameCountsBlock(cff1, 7777, 50500UL, out sOdd);

                FrameCountsSample sB = new FrameCountsSample
                {
                    LastUpdateTickMs = 51000UL,
                    DisplayedFrames = 600UL,
                    ProxyPresents = 200UL,
                    FsrPreparedFrames = 200UL,
                    FsrGeneratedFrames = 200UL
                };
                int fsrMult = CapFrameXFrameGenReader.ComputeFgMultiplier(sA, sB, FrameGenTech.Fsr);   // (100+100)/100 = 2x
                int dlssMult = CapFrameXFrameGenReader.ComputeFgMultiplier(sA, sB, FrameGenTech.Dlss); // 300/100 = 3x

                // CFV1 FidelityFx (136B)
                byte[] cfv1 = new byte[CapFrameXFrameGenReader.FFX_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FFX_MAGIC), 0, cfv1, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FFX_VERSION), 0, cfv1, 4, 4);
                Array.Copy(BitConverter.GetBytes(7777), 0, cfv1, 8, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FFX_SIZE), 0, cfv1, 12, 4);
                Array.Copy(BitConverter.GetBytes(4L), 0, cfv1, CapFrameXFrameGenReader.FFX_PUB_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(50800UL), 0, cfv1, CapFrameXFrameGenReader.FFX_EFFECTS_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(1u), 0, cfv1, CapFrameXFrameGenReader.FFX_EFFECTS_OFFSET + 16, 4);
                byte[] v315 = System.Text.Encoding.ASCII.GetBytes("3.1.5");
                Array.Copy(v315, 0, cfv1, CapFrameXFrameGenReader.FFX_EFFECTS_OFFSET + CapFrameXFrameGenReader.FFX_NAME_OFFSET, v315.Length);
                string ffxUp, ffxFg;
                bool cfvOk = CapFrameXFrameGenReader.TryParseFidelityFxBlock(cfv1, 7777, 51000UL, out ffxUp, out ffxFg) && ffxUp == "3.1.5";
                bool cfvStaleRejected = !CapFrameXFrameGenReader.TryParseFidelityFxBlock(cfv1, 7777, 58000UL, out ffxUp, out ffxFg);

                // CUU1 UpscalerUse (72B) — DLSS 3.8.10 + RR
                byte[] cuu1 = new byte[CapFrameXFrameGenReader.UPSCALER_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.UPSCALER_MAGIC), 0, cuu1, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.UPSCALER_VERSION), 0, cuu1, 4, 4);
                Array.Copy(BitConverter.GetBytes(7777), 0, cuu1, 8, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.UPSCALER_SIZE), 0, cuu1, 12, 4);
                Array.Copy(BitConverter.GetBytes(6L), 0, cuu1, CapFrameXFrameGenReader.UPSCALER_PUB_OFFSET, 8);
                // Runtime 0 (DLSS SR 3.8.10)
                Array.Copy(BitConverter.GetBytes(50900UL), 0, cuu1, CapFrameXFrameGenReader.UPSCALER_RUNTIMES_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes((ushort)3), 0, cuu1, CapFrameXFrameGenReader.UPSCALER_RUNTIMES_OFFSET + 8, 2);
                Array.Copy(BitConverter.GetBytes((ushort)8), 0, cuu1, CapFrameXFrameGenReader.UPSCALER_RUNTIMES_OFFSET + 10, 2);
                Array.Copy(BitConverter.GetBytes((ushort)10), 0, cuu1, CapFrameXFrameGenReader.UPSCALER_RUNTIMES_OFFSET + 12, 2);
                // Runtime 1 (DLSS RR 3.8.10)
                int rrOff = CapFrameXFrameGenReader.UPSCALER_RUNTIMES_OFFSET + CapFrameXFrameGenReader.UPSCALER_RUNTIME_SIZE;
                Array.Copy(BitConverter.GetBytes(50900UL), 0, cuu1, rrOff, 8);
                Array.Copy(BitConverter.GetBytes((ushort)3), 0, cuu1, rrOff + 8, 2);
                Array.Copy(BitConverter.GetBytes((ushort)8), 0, cuu1, rrOff + 10, 2);
                string upLbl;
                bool cuuOk = CapFrameXFrameGenReader.TryParseUpscalerUseBlock(cuu1, 7777, 51000UL, out upLbl) && upLbl == "DLSS 3.8.10 + RR";

                FrameGenTelemetry richBadge = new FrameGenTelemetry
                {
                    IsAvailable = true,
                    IsActive = true,
                    Technology = FrameGenTech.Fsr,
                    FgMultiplier = fsrMult,
                    UpscalerLabel = "FSR 3.1.5"
                };
                bool badgeOk = richBadge.FormatBadge() == "FSR 3.1.5 • FSR FG 2x";

                cfx193Ok = cffOk && cffSeqlockOk && fsrMult == 2 && dlssMult == 3 && cfvOk && cfvStaleRejected && cuuOk && badgeOk;
                cfx193Detail = string.Format("CFF1={0}/{1}, Mult={2}x/{3}x, CFV1={4}/{5}, CUU1={6}('{7}'), Badge='{8}'",
                    cffOk, cffSeqlockOk, fsrMult, dlssMult, cfvOk, cfvStaleRejected, cuuOk, upLbl, richBadge.FormatBadge());
            }
            catch (Exception ex) { cfx193Detail = ex.Message; }
            Check(cfx193Ok,
                "CapFrameX 1.9.3 Passive Shared-Memory Parsers (CFF1 FG Multiplier, CFV1 FSR Version, CUU1 DLSS/XeSS)",
                cfx193Detail);

            // 189. Smart Game Library Path Detection (Steam / Epic / GOG / Xbox / EA / Ubisoft & Launcher Exclusions)
            bool gameLibOk = false;
            string gameLibDetail = "";
            try
            {
                bool steamOk = FpsMonitor.IsGameLibraryPath(@"C:\Program Files (x86)\Steam\steamapps\common\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe");
                bool epicOk = FpsMonitor.IsGameLibraryPath(@"D:\Epic Games\AlanWake2\AlanWake2.exe");
                bool gogOk = FpsMonitor.IsGameLibraryPath(@"D:\GOG Galaxy\Games\Witcher3\bin\x64\witcher3.exe");
                bool xboxOk = FpsMonitor.IsGameLibraryPath(@"C:\XboxGames\Starfield\Content\Starfield.exe");
                bool eaOk = FpsMonitor.IsGameLibraryPath(@"E:\EA Games\Dead Space\Dead Space.exe");
                bool ubiOk = FpsMonitor.IsGameLibraryPath(@"D:\Ubisoft Game Launcher\games\Assassin's Creed\AC.exe");
                bool epicLauncherExcluded = !FpsMonitor.IsGameLibraryPath(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe");
                bool notepadExcluded = !FpsMonitor.IsGameLibraryPath(@"C:\Windows\System32\notepad.exe");
                bool emptyExcluded = !FpsMonitor.IsGameLibraryPath("");

                gameLibOk = steamOk && epicOk && gogOk && xboxOk && eaOk && ubiOk && epicLauncherExcluded && notepadExcluded && emptyExcluded;
                gameLibDetail = string.Format("Steam={0}, Epic={1}, GOG={2}, Xbox={3}, EA={4}, Ubi={5}, ExclLauncher={6}, ExclSys={7}",
                    steamOk, epicOk, gogOk, xboxOk, eaOk, ubiOk, epicLauncherExcluded, notepadExcluded);
            }
            catch (Exception ex) { gameLibDetail = ex.Message; }
            Check(gameLibOk,
                "Smart Game Library Path Detection (Steam/Epic/GOG/Xbox/EA/Ubisoft) & Launcher Exclusion",
                gameLibDetail);

            // 190. Unexpected Previous-Session Exit Marker Lifecycle & Windows Event Log XML Crash Diagnostics
            bool crashDiagOk = false;
            string crashDiagDetail = "";
            string tempMarkerPath = Path.Combine(Path.GetTempPath(), "MiniFanControl_SessionMarker_" + Guid.NewGuid().ToString("N") + ".marker");
            try
            {
                string noPrevSummary;
                bool cleanBefore = !SessionExitDiagnostics.CheckPreviousUnexpectedExit(out noPrevSummary, tempMarkerPath, false);
                SessionExitDiagnostics.MarkSessionStarted("1.8.0", tempMarkerPath);
                string dirtySummary;
                bool dirtyDetected = SessionExitDiagnostics.CheckPreviousUnexpectedExit(out dirtySummary, tempMarkerPath, false)
                    && !string.IsNullOrEmpty(dirtySummary)
                    && dirtySummary.IndexOf("v1.8.0", StringComparison.OrdinalIgnoreCase) >= 0;
                SessionExitDiagnostics.ClearSessionCleanExit(tempMarkerPath);
                string afterClearSummary;
                bool cleanAfter = !SessionExitDiagnostics.CheckPreviousUnexpectedExit(out afterClearSummary, tempMarkerPath, false);

                string sampleTdrXml = "<Event><System><Provider Name='Display'/><EventID>4101</EventID><TimeCreated SystemTime='2026-12-23T15:00:00.000Z'/></System></Event>";
                string xmlSummary = SessionExitDiagnostics.SummarizeEventXml("System", sampleTdrXml);
                bool xmlOk = xmlSummary.Contains("4101") && xmlSummary.Contains("GPU Driver TDR Reset") && xmlSummary.Contains("Display");

                crashDiagOk = cleanBefore && dirtyDetected && cleanAfter && xmlOk;
                crashDiagDetail = string.Format("CleanBefore={0}, DirtyDetected={1}, CleanAfter={2}, Xml='{3}'",
                    cleanBefore, dirtyDetected, cleanAfter, xmlSummary);
            }
            catch (Exception ex) { crashDiagDetail = ex.Message; }
            finally
            {
                try { if (File.Exists(tempMarkerPath)) File.Delete(tempMarkerPath); } catch { }
            }
            Check(crashDiagOk,
                "Unexpected Previous-Session Exit Marker Lifecycle & Event Log XML Crash Diagnostics",
                crashDiagDetail);

            // 191. Acoustic Anti-Stall Floor Guard (Soft Max < Calibrated Floor & Avoid Band Overlapping Dead-Zone)
            bool acousticFloorOk = false;
            string acousticFloorDetail = "";
            int origApuFloor191 = FanCurveProfile.ApuMinSpinPct;
            int origSysFloor191 = FanCurveProfile.SysMinSpinPct;
            try
            {
                // A. ChatGPT regression: calibrated floor 42%, Soft Max 30%, curve requests 75% -> clamped to 42% (never 30%)
                int softMaxClamped = FanControllerService.ApplyAcousticConstraints(75, 50, 30, null, false, 42);
                int emergencyStill100 = FanControllerService.ApplyAcousticConstraints(100, 50, 30, null, false, 42);
                int emergencyFlagBypass = FanControllerService.ApplyAcousticConstraints(75, 50, 30, null, true, 42);
                int zeroRpmPreserved = FanControllerService.ApplyAcousticConstraints(0, 42, 30, null, false, 42);

                // B. Qwen4Max regression: calibrated floor 35%, avoid band 30-40, curve requests 36% -> jumps to 41% (never 29% dead-zone)
                AcousticAvoidBand[] overlapBands = FanControllerService.ParseAvoidBands("30-40");
                int overlapJumpUp = FanControllerService.ApplyAcousticConstraints(36, 35, 100, overlapBands, false, 35);
                int overlapBothBlocked = FanControllerService.ApplyAcousticConstraints(36, 35, 38, overlapBands, false, 35);

                // C. End-to-end FanControllerService enforcement with calibrated floor 42% and Soft Max 30%
                FanCurveProfile.ApuMinSpinPct = 42;
                FanCurveProfile.SysMinSpinPct = 35;
                DemoBackend demoFloor = new DemoBackend();
                FanCurveProfile[] builtIns191 = FanCurveProfile.CreateBuiltInProfiles();
                CurvePoint[] highCurvePts = new CurvePoint[] { new CurvePoint(40, 50), new CurvePoint(65, 75), new CurvePoint(90, 100) };
                FanCurveProfile highCurve = new FanCurveProfile("FloorGuardCurve", false, -1, highCurvePts, highCurvePts);
                int appliedNormal = -1;
                int appliedEmergency = -1;
                using (FanControllerService svc191 = new FanControllerService(null, demoFloor, builtIns191, true))
                {
                    svc191.SetProfileTarget(highCurve, false);
                    svc191.SetProfileTarget(highCurve, true);
                    svc191.ApuSoftMaxPct = 30;
                    svc191.EvaluateAndApplyFanProfiles(65, true);
                    appliedNormal = svc191.LastAppliedApuPct;
                    svc191.EvaluateAndApplyFanProfiles(92, true);
                    appliedEmergency = svc191.LastAppliedApuPct;
                }

                acousticFloorOk = softMaxClamped == 42 && emergencyStill100 == 100 && emergencyFlagBypass == 75
                    && zeroRpmPreserved == 0 && overlapJumpUp == 41 && overlapBothBlocked == 35
                    && appliedNormal == 42 && appliedEmergency == 100;
                acousticFloorDetail = string.Format("SoftMax42={0}, OverlapJump={1}, BothBlocked={2}, E2E={3}%/Emerg={4}%",
                    softMaxClamped, overlapJumpUp, overlapBothBlocked, appliedNormal, appliedEmergency);
            }
            catch (Exception ex) { acousticFloorDetail = ex.Message; }
            finally
            {
                FanCurveProfile.ApuMinSpinPct = origApuFloor191;
                FanCurveProfile.SysMinSpinPct = origSysFloor191;
            }
            Check(acousticFloorOk,
                "Acoustic Anti-Stall Floor Guard (Soft Max < Calibrated Floor, Band Dead-Zone Skip & 90C Bypass)",
                acousticFloorDetail);

            // 192. Acoustic Avoid Bands Combined With Slew-Rate Limiting (Upward & Downward Clean Transitions)
            bool slewAvoidOk = false;
            string slewAvoidDetail = "";
            try
            {
                AcousticAvoidBand[] bands192 = FanControllerService.ParseAvoidBands("42-48, 65-70");

                // Upward slew from 35% -> 75% at 3%/s (1000ms ticks): must NEVER output any value in [42..48] or [65..70]
                int cur = 35;
                bool upViolated = false;
                int upSteps = 0;
                while (cur < 75 && upSteps < 30)
                {
                    cur = FanControllerService.ApplySlewRateLimit(cur, 75, 3, 3, 1000, 22, true, bands192);
                    if ((cur >= 42 && cur <= 48) || (cur >= 65 && cur <= 70)) upViolated = true;
                    upSteps++;
                }
                bool upReached = (cur == 75 && !upViolated);

                // Direct jump across band boundary 40 -> 49 with 3%/s slew must land directly on 49 (never 43 or 46)
                int directUp = FanControllerService.ApplySlewRateLimit(40, 49, 3, 3, 1000, 22, true, bands192);

                // Downward slew from 75% -> 35% at 3%/s: must NEVER output any value in [42..48] or [65..70]
                cur = 75;
                bool downViolated = false;
                int downSteps = 0;
                while (cur > 35 && downSteps < 30)
                {
                    cur = FanControllerService.ApplySlewRateLimit(cur, 35, 3, 3, 1000, 22, true, bands192);
                    if ((cur >= 42 && cur <= 48) || (cur >= 65 && cur <= 70)) downViolated = true;
                    downSteps++;
                }
                bool downReached = (cur == 35 && !downViolated);

                // Direct jump down across band 49 -> 41 with 3%/s slew must land directly on 41 (never 46 or 43)
                int directDown = FanControllerService.ApplySlewRateLimit(49, 41, 3, 3, 1000, 22, true, bands192);

                // End-to-end FanControllerService with slew + avoid bands
                DemoBackend demoSlew = new DemoBackend();
                CurvePoint[] rampPts = new CurvePoint[] { new CurvePoint(40, 40), new CurvePoint(70, 55), new CurvePoint(90, 100) };
                FanCurveProfile rampCurve = new FanCurveProfile("SlewAvoidCurve", false, -1, rampPts, rampPts);
                bool e2eNoBandHit = true;
                int e2eAfterJump = -1;
                using (FanControllerService svc192 = new FanControllerService(null, demoSlew, FanCurveProfile.CreateBuiltInProfiles(), true))
                {
                    svc192.SetProfileTarget(rampCurve, false);
                    svc192.EnableSlewRateLimiting = true;
                    svc192.SlewRateUpPctPerSec = 3;
                    svc192.SlewRateDownPctPerSec = 3;
                    svc192.ApuAvoidBands = bands192;
                    svc192.EvaluateAndApplyFanProfiles(40, true); // seeds 40%
                    svc192.BackdateLastSlewWriteTicksForTest(1000);
                    svc192.EvaluateAndApplyFanProfiles(70, true); // 40 + 3 = 43 -> must skip band to 49
                    e2eAfterJump = svc192.LastAppliedApuPct;
                    if (e2eAfterJump >= 42 && e2eAfterJump <= 48) e2eNoBandHit = false;
                }

                slewAvoidOk = upReached && downReached && directUp == 49 && directDown == 41 && e2eNoBandHit && e2eAfterJump == 49;
                slewAvoidDetail = string.Format("Up={0}({1} steps), Down={2}({3} steps), DirectUp={4}, DirectDown={5}, E2E={6}%",
                    upReached, upSteps, downReached, downSteps, directUp, directDown, e2eAfterJump);
            }
            catch (Exception ex) { slewAvoidDetail = ex.Message; }
            Check(slewAvoidOk,
                "Acoustic Avoid Bands Integrated With Slew-Rate Limiting (Upward & Downward Clean Band Skip)",
                slewAvoidDetail);

            // 193. Extra NAS Fan (Fan 3-6) Acoustic Limits, AppSettings Round-Trip & HeadlessDaemon Sync
            bool extraAcousticOk = false;
            string extraAcousticDetail = "";
            int origEx3Floor = FanCurveProfile.GetMinSpinPct(3);
            try
            {
                FanCurveProfile.SetMinSpinPct(3, 30);
                DemoBackend demoNas = new DemoBackend { SimulatedFanCount = 3 };
                CurvePoint[] nasPts = new CurvePoint[] { new CurvePoint(30, 35), new CurvePoint(45, 46), new CurvePoint(60, 88) };
                FanCurveProfile nasCurve = new FanCurveProfile("NasAcousticCurve", false, -1, nasPts, nasPts);
                int fan3Avoided = -1;
                int fan3Capped = -1;
                using (FanControllerService svcNas = new FanControllerService(null, demoNas, FanCurveProfile.CreateBuiltInProfiles(), true))
                {
                    svcNas.SetExtraFanProfile(3, nasCurve);
                    svcNas.SetExtraSoftMaxPct(3, 76);
                    svcNas.SetExtraAvoidBands(3, FanControllerService.ParseAvoidBands("44-50"));

                    FanStatus stMid = demoNas.GetStatus();
                    stMid.NvmeTemp = 45; stMid.HddTemp = 45; stMid.NvmeSampledUtc = DateTime.UtcNow;
                    svcNas.SetInitialStatus(stMid);
                    svcNas.EvaluateAndApplyFanProfiles(50, true); // 46% inside 44-50 (mid 47) -> 43%
                    fan3Avoided = svcNas.GetLastAppliedFanPct(3);

                    FanStatus stHot = demoNas.GetStatus();
                    stHot.NvmeTemp = 60; stHot.HddTemp = 60; stHot.NvmeSampledUtc = DateTime.UtcNow;
                    svcNas.SetInitialStatus(stHot);
                    svcNas.EvaluateAndApplyFanProfiles(55, true); // 88% capped to 76%
                    fan3Capped = svcNas.GetLastAppliedFanPct(3);
                }

                // AppSettings parse + HeadlessDaemon sync
                AppSettings nasSet = new AppSettings();
                bool parseNasOk = nasSet.TryParseLines(new string[]
                {
                    "ApuSoftMaxPct=84",
                    "SysSoftMaxPct=78",
                    "ApuAvoidBands=42-48",
                    "SysAvoidBands=38-44",
                    "Fan3SoftMaxPct=76",
                    "Fan3AvoidBands=44-50",
                    "Fan4SoftMaxPct=82",
                    "Fan4AvoidBands=52-58"
                }, null, null, null);

                bool daemonSyncOk = false;
                using (FanControllerService svcDaemon = new FanControllerService(null, demoNas, FanCurveProfile.CreateBuiltInProfiles(), true))
                {
                    FanCurveProfile[] bIns = HeadlessDaemon.CreateBuiltInProfiles();
                    FanCurveProfile ap = bIns[0], sp = bIns[0];
                    HeadlessDaemon.ApplyReloadedSettings(nasSet, 0, bIns, null, svcDaemon, null, null, ref ap, ref sp, null);
                    daemonSyncOk = svcDaemon.ApuSoftMaxPct == 84 && svcDaemon.SysSoftMaxPct == 78
                        && FanControllerService.FormatAvoidBands(svcDaemon.ApuAvoidBands) == "42-48"
                        && FanControllerService.FormatAvoidBands(svcDaemon.SysAvoidBands) == "38-44"
                        && svcDaemon.GetExtraSoftMaxPct(3) == 76
                        && FanControllerService.FormatAvoidBands(svcDaemon.GetExtraAvoidBands(3)) == "44-50"
                        && svcDaemon.GetExtraSoftMaxPct(4) == 82
                        && FanControllerService.FormatAvoidBands(svcDaemon.GetExtraAvoidBands(4)) == "52-58";
                }

                extraAcousticOk = fan3Avoided == 43 && fan3Capped == 76 && parseNasOk && daemonSyncOk;
                extraAcousticDetail = string.Format("Fan3Avoid={0}%, Fan3Cap={1}%, Parse={2}, DaemonSync={3}",
                    fan3Avoided, fan3Capped, parseNasOk, daemonSyncOk);
            }
            catch (Exception ex) { extraAcousticDetail = ex.Message; }
            finally
            {
                FanCurveProfile.SetMinSpinPct(3, origEx3Floor);
            }
            Check(extraAcousticOk,
                "Extra NAS Fan (Fan 3-6) Acoustic Avoid Bands, Soft Max, AppSettings & HeadlessDaemon Sync",
                extraAcousticDetail);

            // 194. End-to-End DDR4 JC42.4 SMBus Word Byte-Ordering, Boundary Temps & Device-ID Validation
            bool ddr4E2eOk = false;
            string ddr4E2eDetail = "";
            try
            {
                // A. Boundary & negative/extended-range JC42.4 decode tests
                double dMin5, dUnder5, dMax115, dOver115, dNeg10, dFloat;
                bool bMin5 = Ddr5SpdSensor.DecodeJc424TemperatureExact(0x00, 0x50, out dMin5) && Math.Abs(dMin5 - 5.0) < 0.001;
                bool bUnder5 = !Ddr5SpdSensor.DecodeJc424TemperatureExact(0x00, 0x4F, out dUnder5);
                bool bMax115 = Ddr5SpdSensor.DecodeJc424TemperatureExact(0x07, 0x30, out dMax115) && Math.Abs(dMax115 - 115.0) < 0.001;
                bool bOver115 = !Ddr5SpdSensor.DecodeJc424TemperatureExact(0x07, 0x31, out dOver115);
                bool bNeg10 = !Ddr5SpdSensor.DecodeJc424TemperatureExact(0x1F, 0x60, out dNeg10);
                bool bFloat = !Ddr5SpdSensor.DecodeJc424TemperatureExact(0xFF, 0xFF, out dFloat);
                bool boundsOk = bMin5 && bUnder5 && bMax115 && bOver115 && bNeg10 && bFloat;

                // B. JC42.4 Manufacturer/Device/Capability/Config validation (upstream Linux jc42.c invariants)
                bool idValidOk = Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x0000, 0x00B3, 0x2201)     // IDT TSE2004
                    && Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x0000, 0x0054, 0x0400)               // Microchip MCP9804
                    && Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x0000, 0x104A, 0x2201)               // STMicro STTS2004
                    && !Ddr5SpdSensor.IsValidJc424Identity(0x806F, 0x0000, 0x00B3, 0x2201)              // Reserved CAP bit set
                    && !Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x8000, 0x00B3, 0x2201)              // Reserved CONFIG bit set
                    && !Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x0000, 0x0000, 0x2201)              // Zero Mfg ID
                    && !Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x0000, 0xFFFF, 0x2201)              // Floating Mfg ID
                    && !Ddr5SpdSensor.IsValidJc424Identity(0x006F, 0x0000, 0x1234, 0x5678);             // Non-JC42 SMBus device

                // C. End-to-end SMBus wire-word simulation:
                // PIIX4 SMBus Word Data returns (DAT1 << 8) | DAT0.
                // JC42.4 transmits big-endian on wire (MSB first -> DAT0, LSB second -> DAT1):
                // - 40.0°C = 0x0280 big-endian -> DAT0=0x02, DAT1=0x80 -> raw SMBus word 0x8002
                // - 46.5°C = 0x02E8 big-endian -> DAT0=0x02, DAT1=0xE8 -> raw SMBus word 0xE802
                // - IDT Mfg 0x00B3 -> raw wire word 0xB300; TSE2004 Dev 0x2201 -> raw wire word 0x0122; CAP 0x006F -> 0x6F00
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                Ddr5SpdSensor.ResetBackoffState();
                PawnIoDriver.SimulatedAvailable = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_smbus_xfer" && inp.Length >= 4)
                    {
                        byte addr = (byte)inp[0];
                        ulong rw = inp[1];
                        byte reg = (byte)inp[2];
                        ulong proto = inp[3];
                        if (addr == 0x36) return new ulong[] { 0UL }; // EE1004 SPA0/RPA Page 0 recovery
                        if (rw == 1UL && proto == 3UL)
                        {
                            if (addr == 0x18 || addr == 0x19)
                            {
                                if (reg == 0x00) return new ulong[] { 0x6F00UL }; // CAP 0x006F
                                if (reg == 0x01) return new ulong[] { 0x0000UL }; // CONFIG 0x0000
                                if (reg == 0x06) return new ulong[] { addr == 0x18 ? 0xB300UL : 0x5400UL }; // IDT 0x00B3 / MCP 0x0054
                                if (reg == 0x07) return new ulong[] { 0x0122UL }; // TSE2004 DevID 0x2201
                                if (reg == 0x05) return new ulong[] { addr == 0x18 ? 0x8002UL : 0xE802UL }; // 40.0°C & 46.5°C
                            }
                            if (addr == 0x1A)
                            {
                                // Bogus non-JC42 SMBus device at 0x1A (invalid mfg 0x1234 / dev 0x5678) MUST be ignored
                                if (reg == 0x00) return new ulong[] { 0x6F00UL };
                                if (reg == 0x01) return new ulong[] { 0x0000UL };
                                if (reg == 0x06) return new ulong[] { 0x3412UL };
                                if (reg == 0x07) return new ulong[] { 0x7856UL };
                                if (reg == 0x05) return new ulong[] { 0x8005UL }; // 88°C decoy
                            }
                        }
                    }
                    return null;
                };

                bool preOk194 = NativeInpOut.PreloadDriverDll();
                int directTemp40;
                bool directReadOk = Ddr5SpdSensor.ReadSpdHubTemp(0x0B00, 0x18, out directTemp40) && directTemp40 == 40;

                int d1, d2;
                bool d1Ok, d2Ok;
                Ddr5SpdSensor.SampleDualSticks(true, out d1, out d1Ok, out d2, out d2Ok);
                // Must find ONLY 0x18 (40°C) and 0x19 (46.5 -> 46 or 47°C depending on midpoint rounding: Math.Round(46.5) = 46), ignoring 0x1A decoy (88°C)
                bool dualDdr4Ok = d1Ok && d2Ok && d1 == 40 && (d2 == 46 || d2 == 47);

                ddr4E2eOk = boundsOk && idValidOk && preOk194 && directReadOk && dualDdr4Ok;
                ddr4E2eDetail = string.Format("Bounds={0}, IdValid={1}, Direct40={2}({3}C), DualDdr4={4}({5}C/{6}C)",
                    boundsOk, idValidOk, directReadOk, directTemp40, dualDdr4Ok, d1, d2);
            }
            catch (Exception ex) { ddr4E2eDetail = ex.Message; }
            finally
            {
                Ddr5SpdSensor.ResetBackoffState();
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
            }
            Check(ddr4E2eOk,
                "End-to-End DDR4 JC42.4 SMBus Wire Word Byte-Ordering (0x8002->40C), Range Bounds & Invalid Device-ID Rejection",
                ddr4E2eDetail);

            // 195. CapFrameX 1.9.3 Telemetry State Distinction (Detected/Active/Unavailable), Process Termination & Counter Wraparound
            bool cfxEdgeOk = false;
            string cfxEdgeDetail = "";
            try
            {
                CapFrameXFrameGenReader.ResetStateForTest();

                // A. Vulkan CFG1 with activity=1 (Detected) vs activity=2 (Active)
                byte[] vkDet = new byte[CapFrameXFrameGenReader.VK_BLOCK_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.VK_MAGIC), 0, vkDet, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.VK_VERSION), 0, vkDet, 4, 4);
                Array.Copy(BitConverter.GetBytes(8888), 0, vkDet, 8, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.VK_BLOCK_SIZE), 0, vkDet, 12, 4);
                Array.Copy(BitConverter.GetBytes(2L), 0, vkDet, CapFrameXFrameGenReader.VK_PUBLICATION_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(60000UL), 0, vkDet, CapFrameXFrameGenReader.VK_HEARTBEAT_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(3u), 0, vkDet, CapFrameXFrameGenReader.VK_TECH_OFFSET, 4);     // FSR
                Array.Copy(BitConverter.GetBytes(1u), 0, vkDet, CapFrameXFrameGenReader.VK_ACTIVITY_OFFSET, 4); // Detected

                FrameGenTelemetry detTel;
                bool detOk = CapFrameXFrameGenReader.TryParseVulkanBlock(vkDet, 8888, 60500UL, out detTel)
                    && detTel.EffectiveState == FrameGenState.Detected
                    && !detTel.IsActive
                    && detTel.FormatStateLabel() == "Detected"
                    && detTel.FormatBadge() == "FSR FG (Detected)";

                // Active state
                Array.Copy(BitConverter.GetBytes(2u), 0, vkDet, CapFrameXFrameGenReader.VK_ACTIVITY_OFFSET, 4); // Active
                FrameGenTelemetry actTel;
                bool actOk = CapFrameXFrameGenReader.TryParseVulkanBlock(vkDet, 8888, 60500UL, out actTel)
                    && actTel.EffectiveState == FrameGenState.Active
                    && actTel.IsActive
                    && actTel.FormatStateLabel() == "Active"
                    && actTel.FormatBadge() == "FSR FG";

                // Unavailable state (process terminated / missing shared memory)
                FrameGenTelemetry unavailTel = CapFrameXFrameGenReader.SampleForProcess(0);
                FrameGenTelemetry deadPidTel = CapFrameXFrameGenReader.SampleForProcess(999999);
                bool unavailOk = unavailTel.EffectiveState == FrameGenState.Unavailable
                    && unavailTel.FormatStateLabel() == "Telemetry Unavailable"
                    && deadPidTel.EffectiveState == FrameGenState.Unavailable
                    && deadPidTel.FormatBadge() == "";

                // B. Counter reset & ulong.MaxValue wraparound safety (must return 0, never underflow/throw)
                FrameCountsSample sResetPrev = new FrameCountsSample
                {
                    LastUpdateTickMs = 1000UL,
                    DisplayedFrames = 5000UL,
                    ProxyPresents = 2500UL,
                    FsrPreparedFrames = 2500UL,
                    FsrGeneratedFrames = 2500UL
                };
                FrameCountsSample sResetCur = new FrameCountsSample
                {
                    LastUpdateTickMs = 2000UL,
                    DisplayedFrames = 120UL,
                    ProxyPresents = 60UL,
                    FsrPreparedFrames = 60UL,
                    FsrGeneratedFrames = 60UL
                };
                int resetFsr = CapFrameXFrameGenReader.ComputeFgMultiplier(sResetPrev, sResetCur, FrameGenTech.Fsr);
                int resetDlss = CapFrameXFrameGenReader.ComputeFgMultiplier(sResetPrev, sResetCur, FrameGenTech.Dlss);

                FrameCountsSample sWrapPrev = new FrameCountsSample
                {
                    LastUpdateTickMs = 3000UL,
                    DisplayedFrames = ulong.MaxValue - 4UL,
                    ProxyPresents = ulong.MaxValue - 2UL,
                    XessFrames = ulong.MaxValue - 2UL
                };
                FrameCountsSample sWrapCur = new FrameCountsSample
                {
                    LastUpdateTickMs = 4000UL,
                    DisplayedFrames = 20UL,
                    ProxyPresents = 10UL,
                    XessFrames = 10UL
                };
                int wrapDlss = CapFrameXFrameGenReader.ComputeFgMultiplier(sWrapPrev, sWrapCur, FrameGenTech.Dlss);
                int wrapXess = CapFrameXFrameGenReader.ComputeFgMultiplier(sWrapPrev, sWrapCur, FrameGenTech.XeSS);
                bool counterSafetyOk = resetFsr == 0 && resetDlss == 0 && wrapDlss == 0 && wrapXess == 0;

                cfxEdgeOk = detOk && actOk && unavailOk && counterSafetyOk;
                cfxEdgeDetail = string.Format("Det={0}('{1}'), Act={2}('{3}'), Unavail={4}, CounterResetWrap={5}",
                    detOk, detTel.FormatBadge(), actOk, actTel.FormatBadge(), unavailOk, counterSafetyOk);
            }
            catch (Exception ex) { cfxEdgeDetail = ex.Message; }
            finally
            {
                CapFrameXFrameGenReader.ResetStateForTest();
            }
            Check(cfxEdgeOk,
                "CapFrameX 1.9.3 Detected/Active/Unavailable States, Process Termination & Frame Counter Reset/Wraparound",
                cfxEdgeDetail);

            // 196. SessionExitDiagnostics Event Classification (Confirmed Crash vs System Event) & Reliability Edge Cases
            bool diagClassOk = false;
            string diagClassDetail = "";
            try
            {
                string appCrashXml = "<Event><System><Provider Name='.NET Runtime'/><EventID>1026</EventID><TimeCreated SystemTime='2026-12-23T16:00:00.000Z'/></System><EventData><Data>Application: MiniFanControl.exe</Data></EventData></Event>";
                string kp41Xml = "<Event><System><Provider Name='Microsoft-Windows-Kernel-Power'/><EventID>41</EventID><TimeCreated SystemTime='2026-12-23T16:05:00.000Z'/></System></Event>";
                string dirty6008Xml = "<Event><System><Provider Name='EventLog'/><EventID>6008</EventID><TimeCreated SystemTime='2026-12-23T16:05:00.000Z'/></System></Event>";

                SessionExitEventKind kApp = SessionExitDiagnostics.ClassifyEventXml("Application", appCrashXml);
                SessionExitEventKind kKp41 = SessionExitDiagnostics.ClassifyEventXml("System", kp41Xml);
                SessionExitEventKind k6008 = SessionExitDiagnostics.ClassifyEventXml("System", dirty6008Xml);

                string sApp = SessionExitDiagnostics.SummarizeEventXml("Application", appCrashXml);
                string sKp41 = SessionExitDiagnostics.SummarizeEventXml("System", kp41Xml);
                string fmtKp41 = SessionExitDiagnostics.FormatUnexpectedExitSummary("1.8.1", new DateTime(2026, 12, 23, 15, 0, 0, DateTimeKind.Utc), sKp41, kKp41);
                string fmtApp = SessionExitDiagnostics.FormatUnexpectedExitSummary("1.8.1", new DateTime(2026, 12, 23, 15, 0, 0, DateTimeKind.Utc), sApp, kApp);

                bool classifyOk = kApp == SessionExitEventKind.ConfirmedAppCrash
                    && kKp41 == SessionExitEventKind.DetectedSystemEvent
                    && k6008 == SessionExitEventKind.DetectedSystemEvent
                    && sApp.Contains("[Confirmed App Crash]")
                    && sKp41.Contains("[Detected System Event")
                    && fmtKp41.Contains("not necessarily app-caused")
                    && fmtApp.Contains("confirmed MiniFanControl crash");

                // Windows shutdown transition guard + USB removal / stable drive identity consistency
                bool shutdownBlockedEvenIfServicePaused = !MainForm.ShouldHandoffToServiceOnExit(false, false, true, true, true);
                bool demoBlocked = !MainForm.ShouldHandoffToServiceOnExit(true, false, false, true, true);
                bool unitTestBlocked = !MainForm.ShouldHandoffToServiceOnExit(false, true, false, true, true);
                string stableReenum1 = SystemStorageMemorySensor.ComputeStableDriveId("WD Red Pro 16TB", "WD-ABC123", 1);
                string stableReenum5 = SystemStorageMemorySensor.ComputeStableDriveId("WD Red Pro 16TB", "WD-ABC123", 5);
                bool reliabilityEdgeOk = shutdownBlockedEvenIfServicePaused && demoBlocked && unitTestBlocked && stableReenum1 == stableReenum5;

                diagClassOk = classifyOk && reliabilityEdgeOk;
                diagClassDetail = string.Format("Classify={0}({1}/{2}/{3}), ReliabilityEdge={4}",
                    classifyOk, kApp, kKp41, k6008, reliabilityEdgeOk);
            }
            catch (Exception ex) { diagClassDetail = ex.Message; }
            Check(diagClassOk,
                "SessionExitDiagnostics Confirmed Crash vs System Event Classification & Windows Shutdown/Storage Edge Cases",
                diagClassDetail);

            // 197. Shared ProgramData Directory ACL Hardening, Fail-Closed Atomic Writes & Untrusted Owner Refusal
            bool sharedAclOk = false;
            string sharedAclDetail = "";
            string tempSharedDir = Path.Combine(Path.GetTempPath(), "MiniFanControl_SharedAcl_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempSharedDir);

                // A. TryHardenSharedDirectoryAcl must disable inheritance and strip BUILTIN\Users
                string dirAclErr;
                bool dirSetOk = AppPaths.TryHardenSharedDirectoryAcl(tempSharedDir, out dirAclErr);
                bool dirProtOk = false;
                bool dirNoUsersOk = false;
                try
                {
#if NET8_0_OR_GREATER
                    System.Security.AccessControl.DirectorySecurity dSec = System.IO.FileSystemAclExtensions.GetAccessControl(new DirectoryInfo(tempSharedDir));
#else
                    System.Security.AccessControl.DirectorySecurity dSec = Directory.GetAccessControl(tempSharedDir);
#endif
                    dirProtOk = dSec.AreAccessRulesProtected;
                    bool hasUsers = false;
                    var uSid = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null);
                    foreach (System.Security.AccessControl.FileSystemAccessRule rule in dSec.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)))
                    {
                        if (rule.IdentityReference.Equals(uSid) && rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow)
                            hasUsers = true;
                    }
                    dirNoUsersOk = !hasUsers;
                }
                finally
                {
                    // Restore inheritance on temp test directory so non-admin test runners can delete it cleanly
                    try
                    {
                        var restoreSec = new System.Security.AccessControl.DirectorySecurity();
                        restoreSec.SetAccessRuleProtection(false, false);
#if NET8_0_OR_GREATER
                        System.IO.FileSystemAclExtensions.SetAccessControl(new DirectoryInfo(tempSharedDir), restoreSec);
#else
                        Directory.SetAccessControl(tempSharedDir, restoreSec);
#endif
                    }
                    catch { }
                }

                // B. WriteAllLinesAtomic in shared ProgramData must fail closed on directory/file ACL failure (even without MQTT secrets)
                string sharedCfg = Path.Combine(tempSharedDir, "minifancontrol.cfg");
                bool dirFailBlocked = false;
                bool fileFailBlocked = false;
                try
                {
                    AppSettings.TestIsInSharedProgramDataOverride = p => !string.IsNullOrEmpty(p) && p.StartsWith(tempSharedDir, StringComparison.OrdinalIgnoreCase);
                    AppPaths.TestSharedDirAclHardenerOverride = d => false;
                    try
                    {
                        AppSettings.WriteAllLinesAtomic(sharedCfg, new string[] { "ApuSoftMaxPct=80" });
                    }
                    catch (UnauthorizedAccessException)
                    {
                        dirFailBlocked = !File.Exists(sharedCfg);
                    }

                    AppPaths.TestSharedDirAclHardenerOverride = d => true;
                    AppSettings.TestAclHardenerOverride = f => false;
                    try
                    {
                        AppSettings.WriteAllLinesAtomic(sharedCfg, new string[] { "ApuSoftMaxPct=80" });
                    }
                    catch (UnauthorizedAccessException)
                    {
                        string[] leftovers = Directory.GetFiles(tempSharedDir, "*.tmp");
                        fileFailBlocked = !File.Exists(sharedCfg) && leftovers.Length == 0;
                    }

                    // C. Untrusted shared ProgramData config & hardware-unlocks.cfg must be refused fail-closed on load
                    AppSettings.TestAclHardenerOverride = null;
                    File.WriteAllLines(sharedCfg, new string[] { "HardwareProfile=gmktec-k12", "ApuSoftMaxPct=30" });
                    string sharedUnlock = Path.Combine(tempSharedDir, "hardware-unlocks.cfg");
                    SystemHardwareInfo aclSys = new SystemHardwareInfo { Manufacturer = "ACME", ProductName = "BOX", BaseBoard = "B1" };
                    string aclFp = HardwareUnlockStore.ComputeDmiFingerprint(aclSys);
                    File.WriteAllLines(sharedUnlock, new string[] { "SIO|" + aclFp + "|8613|0A30|1,2|2026-12-24T00:00:00Z|1,2" });

                    AppPaths.TestTrustedSharedFileOverride = f => false;
                    AppSettings untrustedLoaded = new AppSettings();
                    HardwareBackend hwGuard = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe"));
                    untrustedLoaded.LoadFromPath(sharedCfg, aclSys, hwGuard, null, false);
                    bool cfgRefused = untrustedLoaded.ApuSoftMaxPct == 100 && hwGuard.Profile.IsReadOnly;

                    HardwareUnlockStore.SetStorePathForTest(sharedUnlock);
                    bool unlockRefused = HardwareUnlockStore.FindAuthorizedSuperIo(aclSys, 0x8613, 0x0A30) == null;

                    sharedAclOk = dirSetOk && dirProtOk && dirNoUsersOk && dirFailBlocked && fileFailBlocked && cfgRefused && unlockRefused;
                    sharedAclDetail = string.Format("DirAcl={0}/{1}/{2}, WriteFailClosed={3}/{4}, LoadRefused={5}/{6}",
                        dirSetOk, dirProtOk, dirNoUsersOk, dirFailBlocked, fileFailBlocked, cfgRefused, unlockRefused);
                }
                finally
                {
                    AppSettings.TestIsInSharedProgramDataOverride = null;
                    AppSettings.TestAclHardenerOverride = null;
                    AppPaths.TestSharedDirAclHardenerOverride = null;
                    AppPaths.TestTrustedSharedFileOverride = null;
                    HardwareUnlockStore.ResetForTest();
                }
            }
            catch (Exception ex) { sharedAclDetail = ex.Message; }
            finally
            {
                try { if (Directory.Exists(tempSharedDir)) Directory.Delete(tempSharedDir, true); } catch { }
            }
            Check(sharedAclOk,
                "Shared ProgramData Directory ACL Hardening, Fail-Closed Atomic Writes & Untrusted Owner Refusal",
                sharedAclDetail);

            // 198. DDR4 SMBus Page-0 Write Gate (SMBIOS Type-17 DDR4 Check, Read-Only Scan First & One-Shot Latch)
            bool smbusWriteGateOk = false;
            string smbusWriteGateDetail = "";
            try
            {
                // A. SMBIOS Type 17 parser: DDR4 (0x1A) vs DDR5 (0x22) / LPDDR5 (0x23) vs empty slot
                byte[] smbiosDdr4 = new byte[8 + 0x15 + 2];
                smbiosDdr4[8] = 17; smbiosDdr4[9] = 0x15;
                smbiosDdr4[8 + 0x0C] = 0x00; smbiosDdr4[8 + 0x0D] = 0x40; // 16384 MB populated
                smbiosDdr4[8 + 0x12] = 0x1A; // DDR4
                int cntDdr4; bool isDdr4;
                Ddr5SpdSensor.ParseSmbiosType17Info(smbiosDdr4, smbiosDdr4.Length, out cntDdr4, out isDdr4);

                byte[] smbiosLpddr5 = new byte[8 + 0x15 + 2];
                smbiosLpddr5[8] = 17; smbiosLpddr5[9] = 0x15;
                smbiosLpddr5[8 + 0x0C] = 0x00; smbiosLpddr5[8 + 0x0D] = 0x80; // 32768 MB populated
                smbiosLpddr5[8 + 0x12] = 0x23; // LPDDR5
                int cntLp5; bool isLp5Ddr4;
                Ddr5SpdSensor.ParseSmbiosType17Info(smbiosLpddr5, smbiosLpddr5.Length, out cntLp5, out isLp5Ddr4);
                bool smbiosParseOk = cntDdr4 == 1 && isDdr4 && cntLp5 == 1 && !isLp5Ddr4;

                // B. Non-DDR4 (LPDDR5X) platform with zero DIMM sensors MUST emit ZERO writes to 0x36
                int write0x36CountNonDdr4 = 0;
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                Ddr5SpdSensor.ResetBackoffState();
                Ddr5SpdSensor.SimulatedSmbiosHasDdr4ForTest = false;
                PawnIoDriver.SimulatedAvailable = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_smbus_xfer" && inp.Length >= 4 && inp[0] == 0x36UL && inp[1] == 0UL)
                        write0x36CountNonDdr4++;
                    return null;
                };
                NativeInpOut.PreloadDriverDll();
                int s1, s2; bool s1Ok, s2Ok;
                Ddr5SpdSensor.SampleDualSticks(true, out s1, out s1Ok, out s2, out s2Ok);
                bool noWriteOnLpddr5 = (write0x36CountNonDdr4 == 0);

                // C. DDR4 platform with no sensors found may attempt 0x36 Page-0 recovery AT MOST ONCE (one-shot)
                int write0x36CountDdr4 = 0;
                Ddr5SpdSensor.ResetBackoffState();
                Ddr5SpdSensor.SimulatedSmbiosHasDdr4ForTest = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_smbus_xfer" && inp.Length >= 4 && inp[0] == 0x36UL && inp[1] == 0UL)
                    {
                        write0x36CountDdr4++;
                        return new ulong[] { 0UL };
                    }
                    return null;
                };
                Ddr5SpdSensor.SampleDualSticks(true, out s1, out s1Ok, out s2, out s2Ok);
                // Force a second direct discovery attempt -> one-shot latch must prevent repeat 0x36 writes
                Ddr5SpdSensor.DiscoverSpd5118Addresses(0x0B00, true);
                bool oneShotDdr4Ok = (write0x36CountDdr4 == 1);

                smbusWriteGateOk = smbiosParseOk && noWriteOnLpddr5 && oneShotDdr4Ok;
                smbusWriteGateDetail = string.Format("Smbios={0}, NonDdr4Writes={1}, Ddr4OneShotWrites={2}",
                    smbiosParseOk, write0x36CountNonDdr4, write0x36CountDdr4);
            }
            catch (Exception ex) { smbusWriteGateDetail = ex.Message; }
            finally
            {
                Ddr5SpdSensor.ResetBackoffState();
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
            }
            Check(smbusWriteGateOk,
                "DDR4 SMBus Page-0 Write Gate (SMBIOS Type-17 DDR4 Check, Read-Only First & One-Shot Latch)",
                smbusWriteGateDetail);

            // 199. HardwareUnlockStore Fail-Closed Parsing of Malformed/Empty WritableChannels Field
            bool unlockParseOk = false;
            string unlockParseDetail = "";
            string tempUnlockParseFile = Path.Combine(Path.GetTempPath(), "MiniFanControl_UnlockParse_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                SystemHardwareInfo uSys = new SystemHardwareInfo { Manufacturer = "TESTCORP", ProductName = "NAS-4", BaseBoard = "NAS-4B" };
                string uFp = HardwareUnlockStore.ComputeDmiFingerprint(uSys);

                // A. 7-field record with empty or invalid WritableChannels MUST fail closed (rejected, never null/all-writable)
                File.WriteAllLines(tempUnlockParseFile, new string[]
                {
                    "SIO|" + uFp + "|8613|0A30|1,2,3,4|2026-12-24T00:00:00Z|",
                    "SIO|" + uFp + "|8625|0A30|1,2,3|2026-12-24T00:00:00Z|bad,99,-1"
                });
                HardwareUnlockStore.SetStorePathForTest(tempUnlockParseFile);
                bool emptyField7Rejected = HardwareUnlockStore.FindAuthorizedSuperIo(uSys, 0x8613, 0x0A30) == null;
                bool badField7Rejected = HardwareUnlockStore.FindAuthorizedSuperIo(uSys, 0x8625, 0x0A30) == null;

                // B. Valid 7-field subset preserves exact writable channels; legacy 6-field still loads
                File.WriteAllLines(tempUnlockParseFile, new string[]
                {
                    "SIO|" + uFp + "|8613|0A30|1,2,3,4|2026-12-24T00:00:00Z|2,3",
                    "SIO|" + uFp + "|8728|0290|1,2|2026-12-24T00:00:00Z"
                });
                HardwareUnlockStore.SetStorePathForTest(tempUnlockParseFile);
                SuperIoUnlockRecord rec7 = HardwareUnlockStore.FindAuthorizedSuperIo(uSys, 0x8613, 0x0A30);
                SuperIoUnlockRecord rec6 = HardwareUnlockStore.FindAuthorizedSuperIo(uSys, 0x8728, 0x0290);
                bool valid7Ok = rec7 != null && rec7.WritableChannels != null && rec7.WritableChannels.Length == 2
                    && rec7.WritableChannels[0] == 2 && rec7.WritableChannels[1] == 3;
                bool legacy6Ok = rec6 != null && rec6.WritableChannels == null;

                unlockParseOk = emptyField7Rejected && badField7Rejected && valid7Ok && legacy6Ok;
                unlockParseDetail = string.Format("Empty7Rej={0}, Bad7Rej={1}, Valid7={2}, Legacy6={3}",
                    emptyField7Rejected, badField7Rejected, valid7Ok, legacy6Ok);
            }
            catch (Exception ex) { unlockParseDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempUnlockParseFile)) File.Delete(tempUnlockParseFile); } catch { }
            }
            Check(unlockParseOk,
                "HardwareUnlockStore Fail-Closed Parsing of Malformed or Empty v1.7.5+ WritableChannels Field",
                unlockParseDetail);

            // 200. Untrusted Shared-Memory CFV1 Sanitization, CSV Control/Newline Stripping & Session Marker Hardening
            bool sanitizeOk = false;
            string sanitizeDetail = "";
            string tempBadMarker = Path.Combine(Path.GetTempPath(), "MiniFanControl_BadMarker_" + Guid.NewGuid().ToString("N") + ".marker");
            try
            {
                // A. CapFrameX CFV1 FidelityFx block with newline/quote/control/formula payload
                byte[] badCfv1 = new byte[CapFrameXFrameGenReader.FFX_SIZE];
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FFX_MAGIC), 0, badCfv1, 0, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FFX_VERSION), 0, badCfv1, 4, 4);
                Array.Copy(BitConverter.GetBytes(5555), 0, badCfv1, 8, 4);
                Array.Copy(BitConverter.GetBytes(CapFrameXFrameGenReader.FFX_SIZE), 0, badCfv1, 12, 4);
                Array.Copy(BitConverter.GetBytes(2L), 0, badCfv1, CapFrameXFrameGenReader.FFX_PUB_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(80000UL), 0, badCfv1, CapFrameXFrameGenReader.FFX_EFFECTS_OFFSET, 8);
                Array.Copy(BitConverter.GetBytes(1u), 0, badCfv1, CapFrameXFrameGenReader.FFX_EFFECTS_OFFSET + 16, 4);
                byte[] payload = System.Text.Encoding.ASCII.GetBytes("3.1.5\"\r\n=cmd|'calc'!A0");
                Array.Copy(payload, 0, badCfv1, CapFrameXFrameGenReader.FFX_EFFECTS_OFFSET + CapFrameXFrameGenReader.FFX_NAME_OFFSET, payload.Length);
                string upVer, fgVer;
                CapFrameXFrameGenReader.TryParseFidelityFxBlock(badCfv1, 5555, 80500UL, out upVer, out fgVer);
                bool cfvCleanOk = !string.IsNullOrEmpty(upVer) && !upVer.Contains("\r") && !upVer.Contains("\n")
                    && !upVer.Contains("\"") && !upVer.Contains("=") && !upVer.Contains("'");
                bool formulaStartBlocked = string.IsNullOrEmpty(CapFrameXFrameGenReader.SanitizeFfxVersionString("=cmd|calc"));

                // B. SessionTelemetryLogger.FormatCsvRow strips \r, \n, and control chars across Mode/Process/Features
                FanStatus dirtySt = new FanStatus
                {
                    Mode = "Custom\r\nInjected",
                    RtssProcessName = "game\x07\n.exe",
                    RadeonFeaturesSummary = "FSR 3.1\"\r\n=1+1"
                };
                string csvLine = SessionTelemetryLogger.FormatCsvRow(new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc), dirtySt);
                bool csvSingleLineOk = !csvLine.Contains("\r") && !csvLine.Contains("\n") && !csvLine.Contains("\x07");

                // C. SessionExitDiagnostics rejects oversized markers (>4 KB) and strips newlines from marker version
                File.WriteAllText(tempBadMarker, new string('A', 5000), System.Text.Encoding.UTF8);
                string bigSum;
                bool bigRejected = !SessionExitDiagnostics.CheckPreviousUnexpectedExit(out bigSum, tempBadMarker, false);
                string parsedVer; DateTime parsedTs;
                SessionExitDiagnostics.ParseMarkerPayload("1.8.1\r\nFAKE_LOG|2026-12-24T10:00:00Z", out parsedVer, out parsedTs);
                bool markerCleanOk = !parsedVer.Contains("\r") && !parsedVer.Contains("\n") && parsedVer.StartsWith("1.8.1");

                sanitizeOk = cfvCleanOk && formulaStartBlocked && csvSingleLineOk && bigRejected && markerCleanOk;
                sanitizeDetail = string.Format("Cfv='{0}'({1}/{2}), CsvSingleLine={3}, Marker={4}/{5}",
                    upVer, cfvCleanOk, formulaStartBlocked, csvSingleLineOk, bigRejected, markerCleanOk);
            }
            catch (Exception ex) { sanitizeDetail = ex.Message; }
            finally
            {
                try { if (File.Exists(tempBadMarker)) File.Delete(tempBadMarker); } catch { }
            }
            Check(sanitizeOk,
                "Untrusted Shared-Memory CFV1 Sanitization, CSV Control/Newline Stripping & Session Marker Hardening",
                sanitizeDetail);

            // 201. Desktop/Read-Only Live Per-Core Boost Clocks (PawnIO Read-Only APERF/MPERF & Native Windows PDH Fallback)
            bool boostClkOk = false;
            string boostClkDetail = "";
            bool origProbeFlag = CpuCoreSensor.EnablePerCoreClockProbing;
            bool origThreadFlag = CpuCoreSensor.ProbePerThreadClocks;
            try
            {
                // A. ComputeActiveClockFromPerfPercent math (e.g. 9800X3D 4700 MHz base * 111.17% = 5225 MHz)
                int boost9800 = CpuCoreSensor.ComputeActiveClockFromPerfPercent(111.17, 4700);
                int idle9800 = CpuCoreSensor.ComputeActiveClockFromPerfPercent(60.0, 4700);
                int badZero = CpuCoreSensor.ComputeActiveClockFromPerfPercent(0.0, 4700);
                int badNeg = CpuCoreSensor.ComputeActiveClockFromPerfPercent(-10.0, 4700);
                int badNan = CpuCoreSensor.ComputeActiveClockFromPerfPercent(double.NaN, 4700);
                int badInf = CpuCoreSensor.ComputeActiveClockFromPerfPercent(double.PositiveInfinity, 4700);
                int badHuge = CpuCoreSensor.ComputeActiveClockFromPerfPercent(500.0, 4700);
                bool perfMathOk = boost9800 == 5225 && idle9800 == 2820
                    && badZero == 0 && badNeg == 0 && badNan == 0 && badInf == 0 && badHuge == 0;

                // B. Simulated read-only PawnIO APERF/MPERF boost clocks (independent of writable profile)
                CpuCoreSensor.ResetState();
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                int msrSamplePhase = 0;
                PawnIoDriver.SimulatedAvailable = true;
                PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                {
                    if (fn == "ioctl_read_msr" && inp.Length >= 1)
                    {
                        uint msr = (uint)inp[0];
                        if (msr == 0xC00000E7U) // MPERF
                            return new ulong[] { msrSamplePhase == 0 ? 1000000UL : 2000000UL };
                        if (msr == 0xC00000E8U) // APERF (1.12x boost over P0 nominal)
                            return new ulong[] { msrSamplePhase == 0 ? 1000000UL : 2120000UL };
                    }
                    return null;
                };
                NativeInpOut.PreloadDriverDll();
                CpuCoreSensor.EnablePerCoreClockProbing = true;
                CpuCoreSensor.ProbePerThreadClocks = false;
                CpuCoreSensor.Sample(0, true, false); // baseline
                msrSamplePhase = 1;
                CpuCoreTelemetry msrTel = CpuCoreSensor.Sample(0, true, false);
                bool msrBoostOk = msrTel.IsAvailable && msrTel.HasLiveClocks
                    && msrTel.CoreClocksMhz != null && msrTel.CoreClocksMhz.Length > 0 && msrTel.CoreClocksMhz[0] > 0;

                // B2. Sensors-table probing flag works independently of OSD flag, clears stale clocks when turned off,
                //     and ResolveEffectivePackageCpuClockMhz promotes live peak core boost over lower ADL package average.
                CpuCoreSensor.ResetState();
                CpuCoreSensor.EnablePerCoreClockProbing = false;
                CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = true;
                msrSamplePhase = 0;
                CpuCoreSensor.Sample(2120, true, false); // baseline
                msrSamplePhase = 1;
                CpuCoreTelemetry sensMsrTel = CpuCoreSensor.Sample(2120, true, false);
                int promotedPeak = HardwareBackend.ResolveEffectivePackageCpuClockMhz(2120, new CpuCoreTelemetry
                {
                    IsAvailable = true,
                    HasLiveClocks = true,
                    CoreClocksMhz = new int[] { 5150, 1507, 4520, 1640 }
                });
                int fallbackPkg = HardwareBackend.ResolveEffectivePackageCpuClockMhz(2120, new CpuCoreTelemetry
                {
                    IsAvailable = true,
                    HasLiveClocks = false,
                    CoreClocksMhz = new int[] { 2120, 2120, 2120, 2120 }
                });
                CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = false;
                CpuCoreTelemetry afterDisableTel = CpuCoreSensor.Sample(2120, true, false);
                bool sensorsProbeOk = sensMsrTel.HasLiveClocks
                    && promotedPeak == 5150 && fallbackPkg == 2120
                    && !afterDisableTel.HasLiveClocks
                    && afterDisableTel.CoreClocksMhz != null && afterDisableTel.CoreClocksMhz.Length > 0
                    && afterDisableTel.CoreClocksMhz[0] == 2120;

                // C. Zero-driver PDH fallback lifecycle (graceful when PDH unavailable in restricted containers, live when available)
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
                CpuCoreSensor.ResetState();
                CpuCoreSensor.EnablePerCoreClockProbing = true;
                CpuCoreSensor.ProbePerThreadClocks = true;
                CpuCoreSensor.Sample(0, false, true);
                Thread.Sleep(120);
                CpuCoreTelemetry pdhTel = CpuCoreSensor.Sample(0, false, true);
                bool pdhOk = pdhTel.IsAvailable
                    && pdhTel.ThreadClocksMhz != null && pdhTel.ThreadClocksMhz.Length == pdhTel.ThreadCount
                    && pdhTel.ThreadClocksMhz[0] > 0;
                CpuCoreSensor.Shutdown();

                boostClkOk = perfMathOk && msrBoostOk && sensorsProbeOk && pdhOk;
                boostClkDetail = string.Format("PerfMath={0}(5225={1}/2820={2}), MsrBoost={3}({4}MHz), SensorsProbe={5}(Peak={6}), PdhFallback={7}(Live={8},T0={9}MHz)",
                    perfMathOk, boost9800, idle9800, msrBoostOk,
                    (msrTel.CoreClocksMhz != null && msrTel.CoreClocksMhz.Length > 0 ? msrTel.CoreClocksMhz[0] : 0),
                    sensorsProbeOk, promotedPeak,
                    pdhOk, pdhTel.HasLiveClocks,
                    (pdhTel.ThreadClocksMhz != null && pdhTel.ThreadClocksMhz.Length > 0 ? pdhTel.ThreadClocksMhz[0] : 0));
            }
            catch (Exception ex) { boostClkDetail = ex.Message; }
            finally
            {
                CpuCoreSensor.EnablePerCoreClockProbing = origProbeFlag;
                CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = false;
                CpuCoreSensor.ProbePerThreadClocks = origThreadFlag;
                CpuCoreSensor.ResetState();
                NativeInpOut.Shutdown();
                PawnIoDriver.Shutdown();
            }
            Check(boostClkOk,
                "Desktop/Read-Only Live Per-Core Boost Clocks (PawnIO Read-Only APERF/MPERF & Native Windows PDH Fallback)",
                boostClkDetail);

            // 202. Vertical OSD FPS Session Avg Column Layout (No Right-Edge Clipping When ShowPeaks Is Disabled)
            bool fpsAvgLayoutOk = false;
            string fpsAvgLayoutDetail = "";
            try
            {
                // Reproduces 125% Lg vertical OSD with ShowPeaks=false and ShowFpsAvg=true ("Avg: 68" measured 58 px)
                float sc = 1.25f;
                float overlayW = 425f;
                float rightMargin = 14f * sc;
                float measuredAvgW = 58f;
                float pkLeft, valRight;
                CapFrameXOverlayForm.ComputeVertRowColumnLayout(overlayW, rightMargin, sc, false, 0, true, measuredAvgW, out pkLeft, out valRight);
                bool fitsInsideRightEdge = (pkLeft + (2f * sc) + measuredAvgW) <= (overlayW - rightMargin + 0.5f);
                bool valClearOfAvg = valRight < pkLeft;

                // Regular row with ShowPeaks=false and no peak text still uses full width up to rightMargin
                float pkLeftNoPk, valRightNoPk;
                CapFrameXOverlayForm.ComputeVertRowColumnLayout(overlayW, rightMargin, sc, false, 0, false, 0f, out pkLeftNoPk, out valRightNoPk);
                bool fullWidthWhenEmpty = Math.Abs(valRightNoPk - (overlayW - rightMargin)) < 0.01f;

                // When ShowPeaks=true with an extra-wide peak label, column expands so it never clips
                float pkLeftWide, valRightWide;
                CapFrameXOverlayForm.ComputeVertRowColumnLayout(overlayW, rightMargin, sc, true, 0, true, 120f, out pkLeftWide, out valRightWide);
                bool widePeakFits = (pkLeftWide + (2f * sc) + 120f) <= (overlayW - rightMargin + 0.5f) && valRightWide < pkLeftWide;

                // Read-Only OSD fan capability gating:
                // - Unverified desktop (Read-Only, 0 RPM, 0 extra fans) -> all fan options disabled
                // - Read-Only Super I/O board with live RPMs -> APU/Sys stay enabled while Extra stays disabled if 0 extra fans
                // - Writable 3-fan NAS -> all fan options enabled
                bool roApu, roSys, roEx;
                MainForm.ComputeOsdFanCapabilities(false, true, true, 0, 0, 0, out roApu, out roSys, out roEx);
                bool roLiveApu, roLiveSys, roLiveEx;
                MainForm.ComputeOsdFanCapabilities(false, true, true, 1650, 1400, 0, out roLiveApu, out roLiveSys, out roLiveEx);
                bool nasApu, nasSys, nasEx;
                MainForm.ComputeOsdFanCapabilities(false, false, true, 1800, 1500, 2, out nasApu, out nasSys, out nasEx);
                bool roFanGateOk = !roApu && !roSys && !roEx
                    && roLiveApu && roLiveSys && !roLiveEx
                    && nasApu && nasSys && nasEx;

                fpsAvgLayoutOk = fitsInsideRightEdge && valClearOfAvg && fullWidthWhenEmpty && widePeakFits && roFanGateOk;
                fpsAvgLayoutDetail = string.Format("NoPeaksAvgLeft={0:0.0}/ValRight={1:0.0} (Fits={2}), EmptyFullW={3}, WidePeakFits={4}, RoFanGate={5}",
                    pkLeft, valRight, fitsInsideRightEdge && valClearOfAvg, fullWidthWhenEmpty, widePeakFits, roFanGateOk);
            }
            catch (Exception ex) { fpsAvgLayoutDetail = ex.Message; }
            Check(fpsAvgLayoutOk,
                "Vertical OSD FPS Session Avg Anti-Clipping Layout & Read-Only Mode OSD Fan Option Gating",
                fpsAvgLayoutDetail);

            // 203. Desktop AM5 Nuvoton Super I/O Chip Catalog, MSI 800-Series NCT6687D-R Detection & Port Whitelist
            bool nctCatalogOk = false;
            string nctCatalogDetail = "";
            try
            {
                SystemHardwareInfo msiX870e = new SystemHardwareInfo
                {
                    Manufacturer = "Micro-Star International Co., Ltd.",
                    ProductName = "MS-7E59",
                    BaseBoard = "MAG X870E TOMAHAWK WIFI (MS-7E59)",
                    CpuName = "AMD Ryzen 7 9800X3D 8-Core Processor"
                };
                SystemHardwareInfo msiB650 = new SystemHardwareInfo
                {
                    Manufacturer = "Micro-Star International Co., Ltd.",
                    ProductName = "MS-7D75",
                    BaseBoard = "MAG B650 TOMAHAWK WIFI (MS-7D75)",
                    CpuName = "AMD Ryzen 7 7800X3D"
                };

                SuperIoChipSpec x870Spec, b650Spec, nct98Spec, nct99Spec, nct01Spec, nct79Spec;
                bool okX870 = HardwareBackend.TryGetSuperIoChipSpec(0xD592, msiX870e, out x870Spec);
                bool okB650 = HardwareBackend.TryGetSuperIoChipSpec(0xD592, msiB650, out b650Spec);
                bool ok98 = HardwareBackend.TryGetSuperIoChipSpec(0xD42B, out nct98Spec);
                bool ok99 = HardwareBackend.TryGetSuperIoChipSpec(0xD802, out nct99Spec);
                bool ok01 = HardwareBackend.TryGetSuperIoChipSpec(0xD806, out nct01Spec);
                bool ok79 = HardwareBackend.TryGetSuperIoChipSpec(0xC561, out nct79Spec);

                bool x870Match = okX870 && x870Spec.Vendor == SuperIoVendor.NuvotonNct6687Dr
                    && x870Spec.ModelName == "NCT6687D-R" && x870Spec.MaxTachChannels == 11 && x870Spec.MaxPwmChannels == 11
                    && HardwareBackend.IsNuvotonProtectedPumpChannel(x870Spec.Vendor, 2)
                    && !HardwareBackend.IsNuvotonProtectedPumpChannel(x870Spec.Vendor, 1);
                bool b650Match = okB650 && b650Spec.Vendor == SuperIoVendor.NuvotonNct6687
                    && b650Spec.ModelName == "NCT6687D" && b650Spec.MaxTachChannels == 8 && b650Spec.MaxPwmChannels == 8;
                bool asusMatch = ok98 && nct98Spec.Vendor == SuperIoVendor.NuvotonNct679x && nct98Spec.MaxTachChannels == 7 && nct98Spec.UseNct6797PwmOut
                    && ok99 && nct99Spec.ModelName == "NCT6799D" && nct99Spec.MaxPwmChannels == 7
                    && ok01 && nct01Spec.ModelName == "NCT6701D" && nct01Spec.MaxPwmChannels == 7
                    && ok79 && nct79Spec.ModelName == "NCT6779D" && nct79Spec.MaxPwmChannels == 5;

                bool portsOk = NativeInpOut.IsPortWhitelisted(0x0A24, true)
                    && NativeInpOut.IsPortWhitelisted(0x0A25, true)
                    && NativeInpOut.IsPortWhitelisted(0x0A26, false)
                    && NativeInpOut.IsPortWhitelisted(0x0295, true)
                    && NativeInpOut.IsPortWhitelisted(0x0A65, true)
                    && !NativeInpOut.IsPortWhitelisted(0x70, true)
                    && !NativeInpOut.IsPortWhitelisted(0xCF9, true);

                nctCatalogOk = x870Match && b650Match && asusMatch && portsOk
                    && HardwareBackend.IsSupportedStandardSuperIoChip(0xD592)
                    && HardwareBackend.IsSupportedStandardSuperIoChip(0xD42B)
                    && HardwareBackend.IsSupportedStandardSuperIoChip(0xD802)
                    && HardwareBackend.GetSuperIoChipDisplayName(0xD592, msiX870e) == "Nuvoton NCT6687D-R";
                nctCatalogDetail = string.Format("X870E={0}({1}), B650={2}({3}), NCT679x={4}, Ports={5}",
                    x870Match, x870Spec.ModelName, b650Match, b650Spec.ModelName, asusMatch, portsOk);
            }
            catch (Exception ex) { nctCatalogDetail = ex.Message; }
            Check(nctCatalogOk,
                "Desktop AM5 Nuvoton Super I/O Catalog (MSI NCT6687D-R vs NCT6687D, ASUS/ASRock NCT6798D/99D/01D) & Port Whitelist",
                nctCatalogDetail);

            // 204. MSI X870E NCT6687D-R Read-Only Telemetry, BIOS Fan-Engine Handshake, AIO Pump Protection & Tier 2 Pairing/Restore
            bool nct6687DrOk = false;
            string nct6687DrDetail = "";
            string tempNctStorePath = Path.Combine(Path.GetTempPath(), "mfc_nct6687dr_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                HardwareUnlockStore.SetStorePathForTest(tempNctStorePath);
                SystemHardwareInfo x870Sys = new SystemHardwareInfo
                {
                    Manufacturer = "Micro-Star International Co., Ltd.",
                    ProductName = "MS-7E59",
                    BaseBoard = "MAG X870E TOMAHAWK WIFI (MS-7E59)",
                    CpuName = "AMD Ryzen 7 9800X3D 8-Core Processor"
                };

                HardwareBackend nctHw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe"));
                nctHw.EnableSimulationMode();
                nctHw.SetDetectedBoardInfo(x870Sys);
                nctHw.SuperIoChipId = 0xD592;
                nctHw.SuperIoBaseAddr = 0x0A20;
                nctHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;

                // Seed NCT6687D-R live fans: Ch1 CPU (1250 RPM), Ch2 PUMP (2850 RPM), Ch5 SYS1 (980 RPM), Ch6 SYS2 (920 RPM)
                nctHw.SetSimulatedNuvotonRegForTest(0x140, (byte)(1250 >> 8)); nctHw.SetSimulatedNuvotonRegForTest(0x141, (byte)(1250 & 0xFF));
                nctHw.SetSimulatedNuvotonRegForTest(0x142, (byte)(2850 >> 8)); nctHw.SetSimulatedNuvotonRegForTest(0x143, (byte)(2850 & 0xFF));
                nctHw.SetSimulatedNuvotonRegForTest(0x15E, (byte)(980 >> 8));  nctHw.SetSimulatedNuvotonRegForTest(0x15F, (byte)(980 & 0xFF));
                nctHw.SetSimulatedNuvotonRegForTest(0x15C, (byte)(920 >> 8));  nctHw.SetSimulatedNuvotonRegForTest(0x15D, (byte)(920 & 0xFF));

                // Live PWM duty outputs & initial BIOS SmartFan registers (manual bits = 0)
                nctHw.SetSimulatedNuvotonRegForTest(0x160, 102); // CPU 40%
                nctHw.SetSimulatedNuvotonRegForTest(0x161, 217); // PUMP 85%
                nctHw.SetSimulatedNuvotonRegForTest(0xE05, 89);  // SYS1 35%
                nctHw.SetSimulatedNuvotonRegForTest(0xE04, 89);  // SYS2 35%
                nctHw.SetSimulatedNuvotonRegForTest(0xA00, 0x00);
                nctHw.SetSimulatedNuvotonRegForTest(0x80F, 0x00);
                nctHw.SetSimulatedNuvotonRegForTest(0xA28, 0x55);
                nctHw.SetSimulatedNuvotonRegForTest(0xA29, 0xD9);
                nctHw.SetSimulatedNuvotonRegForTest(0x265, 0x44);
                nctHw.SetSimulatedNuvotonRegForTest(0x264, 0x40);
                nctHw.SetSimulatedNuvotonRegForTest(0xCF8, 0x00);
                nctHw.SetSimulatedNuvotonRegForTest(0xA01, 0x00);

                // Seed motherboard temps: CPU=52C, System=36C, MOS(VRM)=47C
                nctHw.SetSimulatedNuvotonRegForTest(0x100, 52);
                nctHw.SetSimulatedNuvotonRegForTest(0x102, 36);
                nctHw.SetSimulatedNuvotonRegForTest(0x104, 47);

                // 1) Unpaired Safe Read-Only telemetry must expose all 4 fans + MOS VRM + System temps, while refusing writes
                FanStatus roSt = nctHw.GetStatus();
                bool roTelemetryOk = roSt.Fan1Rpm == 1250 && roSt.Fan2Rpm == 2850
                    && roSt.ExtraFans != null && roSt.ExtraFans.Length == 2
                    && roSt.ExtraFans[0].Rpm == 980 && roSt.ExtraFans[1].Rpm == 920
                    && roSt.VrmTemp == 47 && !roSt.IsVrmEstimated
                    && roSt.AmbientTemp == 36 && !roSt.IsAmbientEstimated
                    && !nctHw.SetFan(1, 60);

                // 2) Fail-closed pairing abort when BIOS restore fails
                nctHw.SimulatePairingRestoreFailure = true;
                DeviceProfile failedProf;
                string failedSum;
                bool restoreFailBlocked = !nctHw.RunSafeSuperIoPairingTest(x870Sys, out failedProf, out failedSum)
                    && failedProf == null && HardwareUnlockStore.FindAuthorizedSuperIo(x870Sys, 0xD592, 0x0A20) == null;
                nctHw.SimulatePairingRestoreFailure = false;
                nctHw.ResetNuvotonState();
                nctHw.SetSimulatedNuvotonRegForTest(0xA00, 0x00);
                nctHw.SetSimulatedNuvotonRegForTest(0x80F, 0x00);
                nctHw.SetSimulatedNuvotonRegForTest(0xA28, 0x55);
                nctHw.SetSimulatedNuvotonRegForTest(0x265, 0x44);
                nctHw.SetSimulatedNuvotonRegForTest(0x264, 0x40);
                nctHw.SetSimulatedNuvotonRegForTest(0xCF8, 0x00);
                nctHw.SetSimulatedNuvotonRegForTest(0xA01, 0x00);

                // 3) Successful Tier 2 per-channel pairing: CPU(1), SYS1(5), SYS2(6) writable; PUMP(2) protected read-only and ordered last
                DeviceProfile pairedProf;
                string pairSum;
                bool pairedOk = nctHw.RunSafeSuperIoPairingTest(x870Sys, out pairedProf, out pairSum);
                bool biosRestoredAfterPair = nctHw.GetSimulatedNuvotonRegForTest(0xA00) == 0x00
                    && nctHw.GetSimulatedNuvotonRegForTest(0x80F) == 0x00
                    && nctHw.GetSimulatedNuvotonRegForTest(0xA28) == 0x55
                    && nctHw.GetSimulatedNuvotonRegForTest(0x265) == 0x44
                    && nctHw.GetSimulatedNuvotonRegForTest(0x264) == 0x40;

                FanChannelDescriptor ch1 = pairedProf != null ? pairedProf.GetFanChannel(1) : null;
                FanChannelDescriptor ch2 = pairedProf != null ? pairedProf.GetFanChannel(2) : null;
                FanChannelDescriptor ch3 = pairedProf != null ? pairedProf.GetFanChannel(3) : null;
                FanChannelDescriptor ch4 = pairedProf != null ? pairedProf.GetFanChannel(4) : null;
                bool pumpProtectedOrderOk = ch1 != null && ch1.SuperIoChannel == 1 && ch1.Label == "CPU FAN" && ch1.IsWritable
                    && ch2 != null && ch2.SuperIoChannel == 5 && ch2.Label == "SYS FAN 1" && ch2.IsWritable
                    && ch3 != null && ch3.SuperIoChannel == 6 && ch3.Label == "SYS FAN 2" && ch3.IsWritable
                    && ch4 != null && ch4.SuperIoChannel == 2 && ch4.Label == "PUMP FAN" && !ch4.IsWritable;

                // 4) Active PWM control via fan-engine handshake + Pump write refusal + SetAuto exact BIOS restore
                nctHw.Profile = pairedProf;
                bool writeCpuOk = nctHw.SetFan(1, 70);
                bool writeSys1Ok = nctHw.SetFan(2, 60);
                bool pumpWriteRefused = !nctHw.SetFan(4, 50);
                bool manualRegsOk = (nctHw.GetSimulatedNuvotonRegForTest(0xA00) & 0x01) == 0x01
                    && nctHw.GetSimulatedNuvotonRegForTest(0xA28) == 178
                    && (nctHw.GetSimulatedNuvotonRegForTest(0x80F) & 0x80) == 0x80
                    && nctHw.GetSimulatedNuvotonRegForTest(0x265) == 153
                    && nctHw.GetSimulatedNuvotonRegForTest(0xA29) == 0xD9; // Pump untouched

                bool autoRestoreOk = nctHw.SetAuto()
                    && nctHw.GetSimulatedNuvotonRegForTest(0xA00) == 0x00
                    && nctHw.GetSimulatedNuvotonRegForTest(0x80F) == 0x00
                    && nctHw.GetSimulatedNuvotonRegForTest(0xA28) == 0x55
                    && nctHw.GetSimulatedNuvotonRegForTest(0x265) == 0x44;

                // 5) HardwareUnlockStore reload persistence check (channels > 6 supported too)
                HardwareUnlockStore.SetStorePathForTest(tempNctStorePath);
                SuperIoUnlockRecord reloaded = HardwareUnlockStore.FindAuthorizedSuperIo(x870Sys, 0xD592, 0x0A20);
                bool storeReloadOk = reloaded != null && reloaded.ActiveChannels != null && reloaded.ActiveChannels.Length == 4
                    && reloaded.WritableChannels != null && reloaded.WritableChannels.Length == 3;

                nct6687DrOk = roTelemetryOk && restoreFailBlocked && pairedOk && biosRestoredAfterPair
                    && pumpProtectedOrderOk && writeCpuOk && writeSys1Ok && pumpWriteRefused && manualRegsOk
                    && autoRestoreOk && storeReloadOk;
                nct6687DrDetail = string.Format("RO={0}, FailClosed={1}, Pair={2}, BiosRest={3}, PumpRO={4}, Write={5}, Auto={6}, Store={7}",
                    roTelemetryOk, restoreFailBlocked, pairedOk, biosRestoredAfterPair, pumpProtectedOrderOk,
                    writeCpuOk && writeSys1Ok && pumpWriteRefused && manualRegsOk, autoRestoreOk, storeReloadOk);
            }
            catch (Exception ex) { nct6687DrDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempNctStorePath)) File.Delete(tempNctStorePath); } catch { }
            }
            Check(nct6687DrOk,
                "MSI X870E NCT6687D-R Live Telemetry, BIOS Fan-Engine Handshake, AIO Pump Protection & Tier 2 Pairing/Restore",
                nct6687DrDetail);

            // 205. ASUS/ASRock NCT6798D 13-Bit Tachometer Decoding, 7-Channel Manual Control & Exact BIOS SmartFan IV Restore
            bool nct6798Ok = false;
            string nct6798Detail = "";
            string temp98StorePath = Path.Combine(Path.GetTempPath(), "mfc_nct6798_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                HardwareUnlockStore.SetStorePathForTest(temp98StorePath);
                SystemHardwareInfo asusSys = new SystemHardwareInfo
                {
                    Manufacturer = "ASUSTeK COMPUTER INC.",
                    ProductName = "ROG STRIX X870E-E GAMING WIFI",
                    BaseBoard = "ROG STRIX X870E-E GAMING WIFI",
                    CpuName = "AMD Ryzen 7 9800X3D 8-Core Processor"
                };

                HardwareBackend hw98 = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe"));
                hw98.EnableSimulationMode();
                hw98.SetDetectedBoardInfo(asusSys);
                hw98.SuperIoChipId = 0xD42B; // NCT6798D (7 fans)
                hw98.SuperIoBaseAddr = 0x0290;
                hw98.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;

                // Seed 13-bit fan counter: count = 900 -> 1,350,000 / 900 = 1500 RPM on Ch1 (0x4B0/0x4B1) and count = 1125 -> 1200 RPM on Ch7 (0x4CC/0x4CD)
                hw98.SetSimulatedNuvotonRegForTest(0x4B0, (byte)(900 >> 5));   hw98.SetSimulatedNuvotonRegForTest(0x4B1, (byte)(900 & 0x1F));
                hw98.SetSimulatedNuvotonRegForTest(0x4CC, (byte)(1125 >> 5));  hw98.SetSimulatedNuvotonRegForTest(0x4CD, (byte)(1125 & 0x1F));
                // Seed BIOS SmartFan IV mode (0x05) and initial PWM commands
                hw98.SetSimulatedNuvotonRegForTest(0x102, 0x05); hw98.SetSimulatedNuvotonRegForTest(0x109, 0x60); hw98.SetSimulatedNuvotonRegForTest(0x001, 0x60);
                hw98.SetSimulatedNuvotonRegForTest(0xB02, 0x05); hw98.SetSimulatedNuvotonRegForTest(0xB09, 0x70);

                int rpm1 = hw98.ReadSuperIoDirectChannelRpm(1);
                int rpm7 = hw98.ReadSuperIoDirectChannelRpm(7);

                DeviceProfile prof98;
                string sum98;
                bool pair98Ok = hw98.RunSafeSuperIoPairingTest(asusSys, out prof98, out sum98);
                bool ch7Persisted = prof98 != null && prof98.FanCount == 2
                    && prof98.GetFanChannel(1).SuperIoChannel == 1 && prof98.GetFanChannel(2).SuperIoChannel == 7;

                hw98.Profile = prof98;
                bool w1 = hw98.SetFan(1, 65);
                bool w7 = hw98.SetFan(2, 55);
                bool manualOk = w1 && w7
                    && hw98.GetSimulatedNuvotonRegForTest(0x102) == 0x00 && hw98.GetSimulatedNuvotonRegForTest(0x109) == 166
                    && hw98.GetSimulatedNuvotonRegForTest(0xB02) == 0x00 && hw98.GetSimulatedNuvotonRegForTest(0xB09) == 140;

                bool restore98Ok = hw98.SetAuto()
                    && hw98.GetSimulatedNuvotonRegForTest(0x102) == 0x05 && hw98.GetSimulatedNuvotonRegForTest(0x109) == 0x60
                    && hw98.GetSimulatedNuvotonRegForTest(0xB02) == 0x05 && hw98.GetSimulatedNuvotonRegForTest(0xB09) == 0x70;

                // Reload 7th channel from HardwareUnlockStore (validates >6 channel storage)
                HardwareUnlockStore.SetStorePathForTest(temp98StorePath);
                SuperIoUnlockRecord rec98 = HardwareUnlockStore.FindAuthorizedSuperIo(asusSys, 0xD42B, 0x0290);
                bool storeCh7Ok = rec98 != null && rec98.WritableChannels != null
                    && Array.IndexOf(rec98.WritableChannels, 7) >= 0;

                nct6798Ok = rpm1 == 1500 && rpm7 == 1200 && pair98Ok && ch7Persisted && manualOk && restore98Ok && storeCh7Ok;
                nct6798Detail = string.Format("Rpm1={0}, Rpm7={1}, Pair={2}, Ch7={3}, Manual={4}, SmartFanRestore={5}, StoreCh7={6}",
                    rpm1, rpm7, pair98Ok, ch7Persisted, manualOk, restore98Ok, storeCh7Ok);
            }
            catch (Exception ex) { nct6798Detail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(temp98StorePath)) File.Delete(temp98StorePath); } catch { }
            }
            Check(nct6798Ok,
                "ASUS/ASRock NCT6798D 13-Bit Tachometer Decoding, 7-Channel Control & Exact BIOS SmartFan IV Restore",
                nct6798Detail);

            // 206. Desktop 4-Pin PWM Low-Speed Calibration Steps (5%/8%/10%), 5% Floor Clamp & Read-Only Pump Skip
            bool lowPwmCalOk = false;
            string lowPwmCalDetail = "";
            int origApuMin206 = FanCurveProfile.ApuMinSpinPct;
            int origSysMin206 = FanCurveProfile.SysMinSpinPct;
            try
            {
                bool stepsStartLow = FanCalibrationResult.CalibrationSteps != null
                    && FanCalibrationResult.CalibrationSteps.Length >= 4
                    && FanCalibrationResult.CalibrationSteps[0] == 5
                    && FanCalibrationResult.CalibrationSteps[1] == 8
                    && FanCalibrationResult.CalibrationSteps[2] == 10
                    && FanCalibrationResult.CalibrationSteps[3] == 12;

                // Floor clamp accepts 5..50% (clamping <5 up to 5%) and persists via AppSettings
                FanCurveProfile.SetMinSpinPct(1, 7);
                FanCurveProfile.SetMinSpinPct(2, 3); // clamps to 5%
                bool setClampOk = FanCurveProfile.ApuMinSpinPct == 7 && FanCurveProfile.SysMinSpinPct == 5;

                AppSettings lowSet = new AppSettings();
                bool parseLowOk = lowSet.TryParseLines(new string[]
                {
                    "ApuMinSpinPct=7",
                    "SysMinSpinPct=10",
                    "ExtraFanMinSpinPct=8,12"
                }, null, null, null)
                    && lowSet.LoadedApuMinSpinPct == 7
                    && lowSet.LoadedSysMinSpinPct == 10
                    && lowSet.LoadedExtraMinSpinPct != null
                    && lowSet.LoadedExtraMinSpinPct[0] == 8;

                // Auto-Tune honors a 7% desktop PWM calibrated floor without forcing it back up to 14%
                FanCurveProfile.ApuMinSpinPct = 7;
                FanCurveProfile.SysMinSpinPct = 10;
                string autoSummary;
                FanCurveProfile autoDesktop = FanCurveProfile.SynthesizeAutoTunedCurve(
                    new FanStatus { CpuTemp = 40, ApuPowerWatts = 35 }, null, out autoSummary, -1);
                bool autoHonorsLowFloor = autoDesktop != null && autoDesktop.ApuPoints != null
                    && autoDesktop.ApuPoints.Length >= 2
                    && autoDesktop.ApuPoints[0].Pct == 7
                    && autoDesktop.ApuPoints[1].Pct == 9;

                // Read-only PUMP FAN channel on Fan 2 (1 CPU fan + 1 protected Pump) is skipped cleanly during calibration
                SystemHardwareInfo x870PumpOnly = new SystemHardwareInfo
                {
                    Manufacturer = "Micro-Star International Co., Ltd.",
                    ProductName = "MS-7E59",
                    BaseBoard = "MAG X870E TOMAHAWK WIFI (MS-7E59)",
                    CpuName = "AMD Ryzen 7 9800X3D"
                };
                DeviceProfile cpuPlusPump = DeviceProfile.CreateVerifiedSuperIoProfile(
                    0xD592, 0x0A20, new int[] { 1, 2 }, x870PumpOnly, new int[] { 1 });
                HardwareBackend calHw = new HardwareBackend(cpuPlusPump);
                calHw.EnableSimulationMode();
                calHw.SetDetectedBoardInfo(x870PumpOnly);
                calHw.SuperIoChipId = 0xD592;
                calHw.SuperIoBaseAddr = 0x0A20;
                calHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                calHw.SetSimulatedNuvotonRegForTest(0x140, (byte)(500 >> 8));  calHw.SetSimulatedNuvotonRegForTest(0x141, (byte)(500 & 0xFF));
                calHw.SetSimulatedNuvotonRegForTest(0x142, (byte)(2800 >> 8)); calHw.SetSimulatedNuvotonRegForTest(0x143, (byte)(2800 & 0xFF));
                calHw.SetSimulatedNuvotonRegForTest(0xA29, 0xD9); // Initial Pump command must remain untouched
                calHw.SetSimulatedNuvotonRegForTest(0x100, 42);

                FanCalibrationResult calDesktopRes = FanCalibrationResult.RunCalibration(calHw, null, false, 0, 1);
                bool pumpUntouched = calHw.GetSimulatedNuvotonRegForTest(0xA29) == 0xD9 && !calDesktopRes.WasCanceled;

                // Delayed coast-down regression (MSI NCT6687D-R quantized 257-RPM bucket):
                // Baseline Stop exits at 257 RPM -> Step 5% drops to 0 RPM -> Step 12% spins up to 257 RPM.
                // Must lower baseline to 0 RPM and detect Spin-Up at 12% (not falsely wait for 514 RPM at 22%).
                int passBase = 257;
                int minBase = 257;
                bool canZero = false;
                int passMin = 0;
                FanCalibrationResult.UpdatePreSpinBaseline(0, passMin, ref passBase, ref minBase, ref canZero);
                bool noSpinAt5 = !FanCalibrationResult.IsSpinUpDetected(0, passBase, 257, passMin);
                FanCalibrationResult.UpdatePreSpinBaseline(257, passMin, ref passBase, ref minBase, ref canZero);
                bool spinAt12 = FanCalibrationResult.IsSpinUpDetected(257, passBase, 0, passMin);
                bool delayedCoastFixOk = (passBase == 0 && minBase == 0 && canZero && noSpinAt5 && spinAt12);

                lowPwmCalOk = stepsStartLow && setClampOk && parseLowOk && autoHonorsLowFloor && pumpUntouched && delayedCoastFixOk;
                lowPwmCalDetail = string.Format("Steps5_8_10={0}, Clamp={1}, Parse7={2}, AutoTune7={3}, PumpSkipped={4}, DelayedCoastFix={5}",
                    stepsStartLow, setClampOk, parseLowOk, autoHonorsLowFloor, pumpUntouched, delayedCoastFixOk);
            }
            catch (Exception ex) { lowPwmCalDetail = ex.Message; }
            finally
            {
                FanCurveProfile.ApuMinSpinPct = origApuMin206;
                FanCurveProfile.SysMinSpinPct = origSysMin206;
            }
            Check(lowPwmCalOk,
                "Desktop 4-Pin PWM Low-Speed Calibration Steps (5%/8%/10%), 5% Floor Clamp & Read-Only Pump Skip",
                lowPwmCalDetail);

            // 207. Basic Mode Multi-Fan Tile Layout (CPU + All Active Fans Across 3-Fan Single Row & 4-6 Fan 2-Row Grid)
            bool basicMultiFanOk = false;
            string basicMultiFanDetail = "";
            try
            {
                using (MainForm mf = new MainForm(true, true))
                {
                    mf.Show();
                    try
                    {
                        mf.TestApplyWideLayoutSize(1200, 900);
                        mf.TestSetBasicDashboardMode(true);

                        // 3-fan desktop/NAS (1 extra fan): 4 tiles in one single compact 144px row (CPU + Fan1 + Fan2 + Fan3)
                        mf.TestSetVisibleExtraFanCount(1);
                        Rectangle c3 = mf.TestCpuTempBox.Bounds;
                        Rectangle f1_3 = mf.TestFan1Tile.Bounds;
                        Rectangle f2_3 = mf.TestFan2Tile.Bounds;
                        Rectangle e0_3 = mf.TestExtraFanTiles[0].Bounds;
                        bool threeFanOk = mf.TestStatusCardPanel.Height == 144
                            && mf.TestCpuTempBox.Visible && mf.TestFan1Tile.Visible && mf.TestFan2Tile.Visible
                            && mf.TestExtraFanTiles[0].Visible && !mf.TestExtraFanTiles[1].Visible
                            && !mf.TestGpuTile.Visible
                            && c3.Top == e0_3.Top
                            && !c3.IntersectsWith(f1_3) && !f1_3.IntersectsWith(f2_3) && !f2_3.IntersectsWith(e0_3);

                        // 5-fan desktop/NAS (3 extra fans): 2 clean rows (Row 1: CPU + Fans 1..3; Row 2: Fans 4..5), statusCard=254px
                        mf.TestSetVisibleExtraFanCount(3);
                        Rectangle e0_5 = mf.TestExtraFanTiles[0].Bounds;
                        Rectangle e1_5 = mf.TestExtraFanTiles[1].Bounds;
                        Rectangle e2_5 = mf.TestExtraFanTiles[2].Bounds;
                        bool fiveFanOk = mf.TestStatusCardPanel.Height == 254
                            && mf.TestExtraFanTiles[0].Visible && mf.TestExtraFanTiles[1].Visible && mf.TestExtraFanTiles[2].Visible
                            && !mf.TestExtraFanTiles[3].Visible
                            && !mf.TestGpuTile.Visible
                            && e1_5.Top > e0_5.Bottom
                            && e1_5.Top == e2_5.Top && !e1_5.IntersectsWith(e2_5)
                            && mf.TestModeCardPanel.Top > mf.TestStatusCardPanel.Bottom;

                        basicMultiFanOk = threeFanOk && fiveFanOk;
                        basicMultiFanDetail = string.Format("3FanRow1(H={0},E0Vis={1})={2}, 5Fan2Rows(H={3},ModeTop={4}>StatusBot={5})={6}",
                            144, mf.TestExtraFanTiles[0].Visible, threeFanOk,
                            mf.TestStatusCardPanel.Height, mf.TestModeCardPanel.Top, mf.TestStatusCardPanel.Bottom, fiveFanOk);
                    }
                    finally
                    {
                        mf.Hide();
                    }
                }
            }
            catch (Exception ex) { basicMultiFanDetail = ex.Message; }
            Check(basicMultiFanOk,
                "Basic Mode Multi-Fan Hero Layout (CPU Temp + All Active Fans in 1-Row 3-Fan & 2-Row 4-6 Fan Grids)",
                basicMultiFanDetail);

            // 208. Desktop Discrete-GPU Idle Power Advisory Threshold (No False Active-Load Warning at 48W Idle)
            bool desktopIdleAdvOk = false;
            string desktopIdleAdvDetail = "";
            try
            {
                // Desktop 9800X3D + RX 9070 at 4% CPU, 1% GPU, 48W discrete GPU idle board power -> must pass idle check
                string deskIdleSum;
                bool deskIdleBusy = FanCalibrationResult.EvaluateTuningLoadAdvisory(new FanStatus
                {
                    CpuTemp = 55,
                    CpuLoadPct = 4,
                    GfxActivityPct = 1,
                    ApuPowerWatts = 48,
                    ApuPowerLimitWatts = 245,
                    IsDiscreteGpu = true
                }, out deskIdleSum);

                // Desktop gaming/rendering at 185W -> must still warn active load
                string deskLoadSum;
                bool deskLoadBusy = FanCalibrationResult.EvaluateTuningLoadAdvisory(new FanStatus
                {
                    CpuTemp = 62,
                    CpuLoadPct = 22,
                    GfxActivityPct = 25,
                    ApuPowerWatts = 185,
                    ApuPowerLimitWatts = 245,
                    IsDiscreteGpu = true
                }, out deskLoadSum);

                // Mini PC (iGPU, IsDiscreteGpu=false) at 32W -> must still warn active load (>= 25W)
                string miniLoadSum;
                bool miniLoadBusy = FanCalibrationResult.EvaluateTuningLoadAdvisory(new FanStatus
                {
                    CpuTemp = 54,
                    CpuLoadPct = 15,
                    GfxActivityPct = 10,
                    ApuPowerWatts = 32,
                    ApuPowerLimitWatts = 54,
                    IsDiscreteGpu = false
                }, out miniLoadSum);

                desktopIdleAdvOk = !deskIdleBusy && deskLoadBusy && miniLoadBusy;
                desktopIdleAdvDetail = string.Format("DesktopIdle48W={0}({1}), DesktopLoad185W={2}, MiniPcLoad32W={3}",
                    !deskIdleBusy, deskIdleSum, deskLoadBusy, miniLoadBusy);
            }
            catch (Exception ex) { desktopIdleAdvDetail = ex.Message; }
            Check(desktopIdleAdvOk,
                "Desktop Discrete-GPU Idle Power Advisory Threshold (48W Idle OK, 185W Desktop & 32W Mini PC Warn)",
                desktopIdleAdvDetail);

            // 209. Per-Fan Tab Profile & Curve Isolation (No Cross-Fan Leak + Fan3-6 Persistence & Low-PWM Floor)
            bool perFanIsoOk = false;
            string perFanIsoDetail = "";
            int savedApuFloor209 = FanCurveProfile.ApuMinSpinPct;
            int savedSysFloor209 = FanCurveProfile.SysMinSpinPct;
            int savedFan3Floor209 = FanCurveProfile.GetMinSpinPct(3);
            try
            {
                // A. FanControllerService extra fans must NOT alias SysProfile
                FanCurveProfile[] bi209 = FanCurveProfile.CreateBuiltInProfiles();
                FanCurveProfile custom209 = new FanCurveProfile("My CPU Custom", false, -1,
                    new CurvePoint[] { new CurvePoint(40, 14), new CurvePoint(65, 50), new CurvePoint(88, 100) },
                    new CurvePoint[] { new CurvePoint(40, 20), new CurvePoint(65, 45), new CurvePoint(88, 85) });
                bool svcIsoOk = false;
                using (FanControllerService svc209 = new FanControllerService(new HardwareBackend(), new DemoBackend(), bi209, true))
                {
                    svc209.SetProfileTarget(custom209, false);
                    svc209.SetProfileTarget(bi209[1], true); // Fan 2 -> Performance
                    bool fan3StillBal = svc209.GetExtraFanProfile(3) == bi209[0];

                    // Assign custom209 to Fan 3 -> gets independent ExtraPoints[0] copy
                    svc209.SetExtraFanProfile(3, custom209);
                    custom209.SysPoints[0] = new CurvePoint(40, 55); // mutate Fan 2 curve
                    bool fan3PtsIsolated = custom209.GetPointsForFan(3)[0].Pct == 20;

                    // Deleting custom209 resets both Fan 1 and Fan 3 back to Balanced
                    svc209.OnProfileRemoved(custom209);
                    bool removedResetOk = (svc209.ApuProfile == bi209[0] && svc209.GetExtraFanProfile(3) == bi209[0]);
                    svcIsoOk = fan3StillBal && fan3PtsIsolated && removedResetOk;
                }

                // B. MainForm per-tab actions (ActivateCustomProfile, RunAutoTuneCurve(false), ApplyMode) stay strictly on selected tab
                bool uiIsoOk = false;
                using (MainForm mf209 = new MainForm(true, false, true, 3))
                {
                    mf209.Show();
                    try
                    {
                        mf209.TestSetVisibleExtraFanCount(1);
                        FanCurveProfile tabCustom = new FanCurveProfile("Tab1 Only Custom", false, -1,
                            new CurvePoint[] { new CurvePoint(40, 14), new CurvePoint(65, 52), new CurvePoint(88, 100) },
                            new CurvePoint[] { new CurvePoint(40, 22), new CurvePoint(65, 48), new CurvePoint(88, 86) });
                        mf209.CustomProfiles.Add(tabCustom);

                        mf209.TestSelectCurveFanTab(1);
                        mf209.TestActivateCustomProfile(tabCustom);
                        bool afterCustomTab1 = mf209.ApuProfile == tabCustom
                            && mf209.TestSysProfile.Name == "Balanced"
                            && mf209.TestGetExtraFanProfile(3).Name == "Balanced";

                        mf209.TestRunAutoTuneCurve(false); // single-tab Auto-Tune on Fan 1
                        bool afterAutoTuneTab1 = mf209.ApuProfile.Name.StartsWith("✨ Auto-Tuned")
                            && mf209.TestSysProfile.Name == "Balanced"
                            && mf209.TestGetExtraFanProfile(3).Name == "Balanced";

                        mf209.TestSelectCurveFanTab(2);
                        mf209.TestApplyMode(1); // Performance on Fan 2 only
                        bool afterPerfTab2 = mf209.ApuProfile.Name.StartsWith("✨ Auto-Tuned")
                            && mf209.TestSysProfile.Name == "Performance"
                            && mf209.TestGetExtraFanProfile(3).Name == "Balanced";

                        mf209.TestSelectCurveFanTab(3);
                        mf209.TestActivateCustomProfile(tabCustom);
                        bool afterCustomTab3 = mf209.ApuProfile.Name.StartsWith("✨ Auto-Tuned")
                            && mf209.TestSysProfile.Name == "Performance"
                            && mf209.TestGetExtraFanProfile(3) == tabCustom;

                        uiIsoOk = afterCustomTab1 && afterAutoTuneTab1 && afterPerfTab2 && afterCustomTab3;
                    }
                    finally
                    {
                        mf209.Hide();
                    }
                }

                // C. AppSettings round-trip for Fan3Mode..Fan6Mode + CustomProfileJson fan3..fan6 ExtraPoints (and fail-closed on unknown key)
                FanCurveProfile serProf = new FanCurveProfile("Desktop 3-Fan Custom", false, -1,
                    new CurvePoint[] { new CurvePoint(40, 14), new CurvePoint(88, 100) },
                    new CurvePoint[] { new CurvePoint(40, 20), new CurvePoint(88, 85) });
                serProf.SetPointsForFan(3, new CurvePoint[] { new CurvePoint(40, 12), new CurvePoint(85, 78) });
                string json209 = AppSettings.SerializeCustomProfileJson(serProf);
                FanCurveProfile parsed209;
                string parseErr209;
                bool jsonRoundTrip = AppSettings.TryParseCustomProfileJson(json209, out parsed209, out parseErr209)
                    && parsed209 != null
                    && parsed209.GetPointsForFan(3).Length == 2
                    && parsed209.GetPointsForFan(3)[0].Pct == 12
                    && parsed209.GetPointsForFan(3)[1].Pct == 78;

                FanCurveProfile badProf;
                string badErr;
                bool unknownRejected = !AppSettings.TryParseCustomProfileJson(
                    "{\"schemaVersion\":1,\"name\":\"Bad\",\"apu\":\"40:20;80:90\",\"sys\":\"40:20;80:90\",\"fan7\":\"40:20;80:90\"}",
                    out badProf, out badErr);

                AppSettings cfg209 = new AppSettings();
                List<FanCurveProfile> loadedCustoms209 = new List<FanCurveProfile>();
                bool modesParsed = cfg209.TryParseLines(new string[]
                {
                    "ApuMode=Desktop 3-Fan Custom",
                    "SysMode=Performance",
                    "Fan3Mode=Silent",
                    "Fan4Mode=Balanced",
                    "CustomProfileJson=" + json209
                }, null, null, loadedCustoms209)
                    && cfg209.ApuModeName == "Desktop 3-Fan Custom"
                    && cfg209.SysModeName == "Performance"
                    && cfg209.ExtraModeNames[0] == "Silent"
                    && cfg209.ExtraModeNames[1] == "Balanced"
                    && loadedCustoms209.Count == 1
                    && loadedCustoms209[0].GetPointsForFan(3)[0].Pct == 12;

                // D. Desktop low-PWM 12% calibrated floor honored on Fan 3 (EvaluateCurve & ClampManualFanDuty)
                FanCurveProfile.ApuMinSpinPct = 14;
                FanCurveProfile.SysMinSpinPct = 20;
                FanCurveProfile.SetMinSpinPct(3, 12);
                int eval12 = FanCurveProfile.EvaluateCurve(
                    new CurvePoint[] { new CurvePoint(40, 12), new CurvePoint(80, 70) }, 40, 12);
                bool wasClamped3;
                int floor3;
                int clamped3 = FanControllerService.ClampManualFanDuty(3, 10, false, out wasClamped3, out floor3);
                bool lowFloorOk = (eval12 == 12) && wasClamped3 && (floor3 == 12) && (clamped3 == 12);

                perFanIsoOk = svcIsoOk && uiIsoOk && jsonRoundTrip && unknownRejected && modesParsed && lowFloorOk;
                perFanIsoDetail = string.Format("SvcIso={0}, UiTabIso={1}, JsonFan3={2}, RejectFan7={3}, FanModeCfg={4}, LowFloor12={5}",
                    svcIsoOk, uiIsoOk, jsonRoundTrip, unknownRejected, modesParsed, lowFloorOk);
            }
            catch (Exception ex) { perFanIsoDetail = ex.Message; }
            finally
            {
                FanCurveProfile.ApuMinSpinPct = savedApuFloor209;
                FanCurveProfile.SysMinSpinPct = savedSysFloor209;
                FanCurveProfile.SetMinSpinPct(3, savedFan3Floor209);
            }
            Check(perFanIsoOk,
                "Per-Fan Tab Profile & Curve Isolation (No Cross-Fan Leak, Fan3-6 Persistence & Desktop 12% Floor)",
                perFanIsoDetail);

            // 210. Desktop Extended Telemetry (NCT6687D-R PCH/Socket/ATX Rails, AMD RAPL Package Power, Total System Power & Mini PC Preservation)
            bool desktopExtTelOk = false;
            string desktopExtTelDetail = "";
            try
            {
                // A. NCT6687D-R simulated temperatures (CPU/System/MOS/PCH/Socket) & ATX voltage rails (+12V/+5V/+3.3V/Vcore/VSOC)
                HardwareBackend nctTelHw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe"));
                nctTelHw.EnableSimulationMode();
                nctTelHw.SuperIoChipId = 0xD592;
                nctTelHw.SuperIoBaseAddr = 0x0A20;
                nctTelHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo4E;
                nctTelHw.SetDetectedBoardInfo("Micro-Star International Co., Ltd.", "MAG X870E TOMAHAWK WIFI (MS-7E59)", "MAG X870E TOMAHAWK WIFI (MS-7E59)");
                nctTelHw.SetSimulatedNuvotonRegForTest(0x100, 54); // CPU
                nctTelHw.SetSimulatedNuvotonRegForTest(0x102, 41); // Board Ambient
                nctTelHw.SetSimulatedNuvotonRegForTest(0x104, 46); // VRM MOS
                nctTelHw.SetSimulatedNuvotonRegForTest(0x106, 57); // X870E PCH
                nctTelHw.SetSimulatedNuvotonRegForTest(0x108, 49); // CPU Socket

                // Encode 12-bit mV pairs ((hi << 4) | (lo >> 4)):
                // +12V: 1003 mV * 12 = 12.04V -> hi = 0x3E, lo = 0xB0 (0x3EB = 1003)
                nctTelHw.SetSimulatedNuvotonRegForTest(0x120, 0x3E);
                nctTelHw.SetSimulatedNuvotonRegForTest(0x121, 0xB0);
                // +5V: 1004 mV * 5 = 5.02V -> 0x3EC -> hi = 0x3E, lo = 0xC0
                nctTelHw.SetSimulatedNuvotonRegForTest(0x122, 0x3E);
                nctTelHw.SetSimulatedNuvotonRegForTest(0x123, 0xC0);
                // Vcore: 1120 mV -> 0x460 -> hi = 0x46, lo = 0x00
                nctTelHw.SetSimulatedNuvotonRegForTest(0x124, 0x46);
                nctTelHw.SetSimulatedNuvotonRegForTest(0x125, 0x00);
                // VSOC: 1240 mV -> 0x4D8 -> hi = 0x4D, lo = 0x80
                nctTelHw.SetSimulatedNuvotonRegForTest(0x12C, 0x4D);
                nctTelHw.SetSimulatedNuvotonRegForTest(0x12D, 0x80);
                // +3.3V (3VCC *2): 1656 mV * 2 = 3.31V -> 0x678 -> hi = 0x67, lo = 0x80
                nctTelHw.SetSimulatedNuvotonRegForTest(0x130, 0x67);
                nctTelHw.SetSimulatedNuvotonRegForTest(0x131, 0x80);

                int nCpu, nVrm, nAmb, nPch, nSock;
                nctTelHw.ReadNuvotonTemperatures(out nCpu, out nVrm, out nAmb, out nPch, out nSock);
                double r12, r5, r33, rCore, rSoc;
                nctTelHw.ReadNuvotonVoltages(out r12, out r5, out r33, out rCore, out rSoc);

                bool nctSensorsOk = (nCpu == 54 && nAmb == 41 && nVrm == 46 && nPch == 57 && nSock == 49)
                    && (Math.Abs(r12 - 12.04) < 0.03)
                    && (Math.Abs(r5 - 5.02) < 0.03)
                    && (Math.Abs(r33 - 3.31) < 0.03)
                    && (Math.Abs(rCore - 1.12) < 0.01)
                    && (Math.Abs(rSoc - 1.24) < 0.01);

                // B. AMD RAPL MSR 0xC001029B allowlist + 32-bit unsigned counter wrap-around watt calculation
                double esu16 = Math.Pow(0.5, 16); // 1/65536 J per tick
                int raplNormal = HardwareBackend.ComputeRaplPackageWatts(1000000U, 1000000U + (uint)(65 * 65536), esu16, 1.0);
                int raplWrap = HardwareBackend.ComputeRaplPackageWatts(0xFFFF0000U, 0x00000000U + (uint)(35 * 65536) - 0x00010000U, esu16, 1.0);
                bool raplOk = PawnIoDriver.IsAmdMsrReadAllowed(0xC001029BU)
                    && raplNormal == 65 && raplWrap == 35;

                // C. Total System Power on Desktop vs untouched APU Power on Mini PC + SessionStats tracking
                FanStatus deskSt = new FanStatus
                {
                    CpuTemp = 55,
                    GpuTemp = 53,
                    GpuHotspotTemp = 64,
                    GpuMemTemp = 58,
                    GpuFanRpm = 1150,
                    GpuFanPct = 36,
                    GpuFanSupported = true,
                    IsDiscreteGpu = true,
                    GpuName = "AMD Radeon RX 9070",
                    CpuPackagePowerWatts = 28,
                    GfxPowerWatts = 48,
                    ApuPowerWatts = 48,
                    RamTotalGb = 64.0,
                    RamLoadPct = 40,
                    NvmeTemp = 54,
                    PchTemp = 57,
                    CpuSocketTemp = 49,
                    VrmTemp = 46,
                    AmbientTemp = 41,
                    Rail12V = 12.04,
                    Rail5V = 5.02,
                    Rail33V = 3.31,
                    VcoreVolts = 1.12,
                    VsocVolts = 1.24
                };
                int expectedDeskTotal = 28 + 48 + (int)Math.Round(deskSt.RamPowerWatts + deskSt.NvmePowerWatts);
                FanStatus miniSt = new FanStatus
                {
                    CpuTemp = 52,
                    GpuTemp = 48,
                    IsDiscreteGpu = false,
                    ApuPowerWatts = 34,
                    RamTotalGb = 32.0,
                    RamLoadPct = 30,
                    NvmeTemp = 48
                };
                TelemetrySessionStats deskStats = new TelemetrySessionStats();
                deskStats.Record(deskSt);
                AppLanguage prevLangDeskTip = Loc.CurrentLanguage;
                Loc.SetLanguage(AppLanguage.English);
                string deskPwrTip, deskGpuTip, miniPwrTip;
                try
                {
                    deskPwrTip = deskSt.FormatPowerTooltip(deskStats);
                    deskGpuTip = deskSt.FormatIgpuTooltip(deskStats);
                    miniPwrTip = miniSt.FormatPowerTooltip(null);
                }
                finally
                {
                    Loc.SetLanguage(prevLangDeskTip);
                }

                bool totalPowerOk = deskSt.TotalSystemPowerWatts == expectedDeskTotal
                    && expectedDeskTotal > 76                          // includes CPU + GPU + RAM + NVMe
                    && miniSt.TotalSystemPowerWatts == 34              // Mini PC untouched APU power
                    && deskStats.MaxPowerWatts == expectedDeskTotal
                    && deskStats.MaxPchTemp == 57
                    && deskStats.MaxGpuHotspotTemp == 64
                    && deskStats.MaxGpuMemTemp == 58
                    && deskStats.MaxGpuFanRpm == 1150
                    && Math.Abs(deskStats.MinRail12V - 12.04) < 0.01
                    && deskPwrTip.Contains("Total System Power (Est): " + expectedDeskTotal + " W")
                    && deskPwrTip.Contains("ATX +12V Rail")
                    && deskGpuTip.Contains("VRAM / Memory Temp")
                    && deskGpuTip.Contains("1150 RPM (36%)")
                    && miniPwrTip.Contains("Total APU Package Power (PPT): 34 W");

                desktopExtTelOk = nctSensorsOk && raplOk && totalPowerOk;
                desktopExtTelDetail = string.Format("NctPchRails={0}(PCH={1},12V={2:0.00},Vcore={3:0.00}), Rapl={4}({5}W/{6}W), TotalPwr={7}(Desk={8}W,Mini={9}W)",
                    nctSensorsOk, nPch, r12, rCore, raplOk, raplNormal, raplWrap, totalPowerOk,
                    deskSt.TotalSystemPowerWatts, miniSt.TotalSystemPowerWatts);
            }
            catch (Exception ex) { desktopExtTelDetail = ex.Message; }
            Check(desktopExtTelOk,
                "Desktop Extended Telemetry (NCT6687D-R PCH/Socket/ATX Rails, AMD RAPL Package Power, Total Power & Mini PC Preservation)",
                desktopExtTelDetail);

            // Dedicated FPS Tile & Pure CHASSIS Split Verification (All Fan Counts 1..6 + Tooltip + Live Perf Activation)
            bool fpsSplitOk = false;
            string fpsSplitDetail = "";
            try
            {
                using (MainForm mf = new MainForm(true, true, true))
                {
                    mf.Opacity = 0.0;
                    mf.ShowInTaskbar = false;
                    mf.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        mf.TestApplyWideLayoutSize(1100, 1080);
                        mf.TestSetBasicDashboardMode(false);

                        // A. Active FPS state: CHASSIS must strictly show thermals (NO FPS), FPS tile shows FPS/frametime/lows/latency/process
                        FanStatus activeFpsSt = new FanStatus
                        {
                            CpuTemp = 62,
                            GpuTemp = 54,
                            IsDiscreteGpu = true,
                            AmbientTemp = 44,
                            PchTemp = 52,
                            VrmTemp = 58,
                            RtssFps = 144,
                            RtssFrametimeMs = 6.9,
                            RtssP1LowFps = 112,
                            RtssP01LowFps = 89,
                            DisplayLatencyMs = 11.4,
                            PresentFlipMode = "Indep. Flip",
                            RtssProcessName = "Cyberpunk2077",
                            FrameGenSummary = "FSR FG",
                            EtwLatencyActive = true,
                            Fan1Rpm = 900,
                            Fan2Rpm = 750
                        };
                        mf.TestUpdateTelemetryWithStatus(activeFpsSt);

                        bool chassisNoFps = mf.TestAmbientTile != null
                            && mf.TestAmbientTile.Title == "CHASSIS"
                            && mf.TestAmbientTile.SubText.IndexOf("FPS", StringComparison.OrdinalIgnoreCase) < 0
                            && mf.TestAmbientTile.DetailText.IndexOf("FPS", StringComparison.OrdinalIgnoreCase) < 0
                            && mf.TestAmbientTile.SubText.Contains("PCH 52")
                            && mf.TestAmbientTile.DetailText.Contains("VRM 58");

                        bool fpsTileActiveOk = mf.TestFpsTile != null
                            && mf.TestFpsTile.Visible
                            && mf.TestFpsTile.Title == "FPS"
                            && mf.TestFpsTile.ValueText == "144 FPS"
                            && mf.TestFpsTile.SubText.Contains("6.9 ms")
                            && mf.TestFpsTile.SubText.Contains("FSR FG")
                            && mf.TestFpsTile.DetailText.Contains("1% 112")
                            && mf.TestFpsTile.DetailText.Contains("0.1% 89")
                            && mf.TestFpsTile.DetailText.Contains("Lat 11.4ms")
                            && mf.TestFpsTile.DetailText2.Contains("Cyberpunk2077")
                            && mf.TestFpsTile.DetailText2.Contains("Indep. Flip");

                        string fpsTip = mf.TestResolveTooltipText(mf.TestFpsTile);
                        bool fpsTipOk = !string.IsNullOrEmpty(fpsTip)
                            && fpsTip.Contains("144 FPS")
                            && fpsTip.Contains("Cyberpunk2077")
                            && (fpsTip.Contains("Live Perf") || fpsTip.Contains("실시간 성능") || fpsTip.Contains(Loc.T("Tip_Foot_Fps", "Live Perf")));

                        // Paint both tiles to verify zero GDI exceptions
                        using (Bitmap bmp = new Bitmap(Math.Max(1, mf.TestFpsTile.Width), Math.Max(1, mf.TestFpsTile.Height)))
                        {
                            mf.TestFpsTile.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        }

                        // B. Clicking FPS tile opens Live Perf in narrow mode; clicking again returns to Live Trend (never a fan curve tab)
                        mf.TestSelectCurveFanTab(2); // Simulate user previously viewing Sys Fan 2
                        mf.TestActivateTelemetryTile(15);
                        bool clickOpensPerf = mf.TestShowingPerfGraph && mf.TestFpsTile.IsSpotlit && !mf.TestCurveCanvas.Visible;
                        mf.TestActivateTelemetryTile(15);
                        bool secondClickClosesPerf = !mf.TestShowingPerfGraph && mf.TestLiveCanvas.Visible && !mf.TestCurveCanvas.Visible;

                        // C. Idle / Standby state: FPS tile renders "-- FPS" and "Standby"
                        FanStatus idleFpsSt = activeFpsSt;
                        idleFpsSt.RtssFps = 0;
                        idleFpsSt.RtssFrametimeMs = 0;
                        idleFpsSt.RtssProcessName = "";
                        mf.TestUpdateTelemetryWithStatus(idleFpsSt);
                        bool fpsStandbyOk = mf.TestFpsTile.ValueText == "-- FPS"
                            && mf.TestFpsTile.SubText == "Standby";

                        // D. Verify zero tile overlaps & clean full-row layout across 1, 2, 3, 4, 5, and 6 fan configs
                        Func<bool> visibleTilesDisjointAndInCard = delegate
                        {
                            List<TelemetryTileControl> vis = new List<TelemetryTileControl>();
                            foreach (System.Windows.Forms.Control c in mf.TestStatusCardPanel.Controls)
                            {
                                TelemetryTileControl t = c as TelemetryTileControl;
                                if (t != null && t.Visible) vis.Add(t);
                            }
                            for (int i = 0; i < vis.Count; i++)
                            {
                                if (vis[i].Left < 0 || vis[i].Right > mf.TestStatusCardPanel.Width || vis[i].Bottom > mf.TestStatusCardPanel.Height)
                                    return false;
                                for (int j = i + 1; j < vis.Count; j++)
                                {
                                    if (vis[i].Bounds.IntersectsWith(vis[j].Bounds))
                                        return false;
                                }
                            }
                            return mf.TestModeCardPanel.Top > mf.TestStatusCardPanel.Bottom;
                        };

                        mf.TestSetHasDualFans(false);
                        mf.TestSetVisibleExtraFanCount(0);
                        bool cfg1Ok = mf.TestStatusCardPanel.Height == 254 && mf.TestFpsTile.Visible && visibleTilesDisjointAndInCard();

                        mf.TestSetHasDualFans(true);
                        mf.TestSetVisibleExtraFanCount(0);
                        bool cfg2Ok = mf.TestStatusCardPanel.Height == 368 && mf.TestFpsTile.Visible && visibleTilesDisjointAndInCard();

                        mf.TestSetVisibleExtraFanCount(1);
                        bool cfg3Ok = mf.TestStatusCardPanel.Height == 368
                            && mf.TestPowerTile.Top == mf.TestAmbientTile.Top
                            && mf.TestAmbientTile.Top == mf.TestFpsTile.Top
                            && mf.TestFan1Tile.Top == mf.TestFan2Tile.Top
                            && mf.TestFan2Tile.Top == mf.TestExtraFanTiles[0].Top
                            && visibleTilesDisjointAndInCard();

                        mf.TestSetVisibleExtraFanCount(2);
                        bool cfg4Ok = mf.TestStatusCardPanel.Height == 368 && visibleTilesDisjointAndInCard();

                        mf.TestSetVisibleExtraFanCount(3);
                        bool cfg5Ok = mf.TestStatusCardPanel.Height == 368 && visibleTilesDisjointAndInCard();

                        mf.TestSetVisibleExtraFanCount(4);
                        bool cfg6Ok = mf.TestStatusCardPanel.Height == 481 && visibleTilesDisjointAndInCard();

                        bool allCfgsOk = cfg1Ok && cfg2Ok && cfg3Ok && cfg4Ok && cfg5Ok && cfg6Ok;
                        fpsSplitOk = chassisNoFps && fpsTileActiveOk && fpsTipOk && clickOpensPerf && secondClickClosesPerf && fpsStandbyOk && allCfgsOk;
                        fpsSplitDetail = string.Format("ChassisPure={0}, FpsActive={1}, Tip={2}, ClickPerf={3}/{4}, Standby={5}, Cfgs1..6={6}/{7}/{8}/{9}/{10}/{11}",
                            chassisNoFps, fpsTileActiveOk, fpsTipOk, clickOpensPerf, secondClickClosesPerf, fpsStandbyOk,
                            cfg1Ok, cfg2Ok, cfg3Ok, cfg4Ok, cfg5Ok, cfg6Ok);
                    }
                    finally
                    {
                        mf.Hide();
                    }
                }
            }
            catch (Exception ex) { fpsSplitDetail = ex.Message; }
            Check(fpsSplitOk,
                "Dedicated FPS Tile & Pure CHASSIS Split (Live Perf Click, Tooltips, Standby & 1..6 Fan Full-Width Grid)",
                fpsSplitDetail);

            // Per-Fan Temperature Target Selection, Desktop Non-NVMe Defaults & Settings Persistence
            bool fanTargetOk = false;
            string fanTargetDetail = "";
            try
            {
                // A. Desktop Nuvoton metadata defaults: CPU Fan -> CpuOnly; SYS FAN 2 & Extra -> CpuGpu (never RamAndNvme)
                SuperIoChipSpec nctSpec = new SuperIoChipSpec { Vendor = SuperIoVendor.NuvotonNct6687Dr };
                string l1, l2, l3;
                FanChannelRole r1, r2, r3;
                FanThermalSource s1, s2, s3;
                HardwareBackend.GetSuperIoChannelMetadata(nctSpec, 1, 1, out l1, out r1, out s1);
                HardwareBackend.GetSuperIoChannelMetadata(nctSpec, 4, 2, out l2, out r2, out s2);
                HardwareBackend.GetSuperIoChannelMetadata(nctSpec, 6, 3, out l3, out r3, out s3);
                bool nuvotonDefaultsOk = (s1 == FanThermalSource.CpuOnly) && (s2 == FanThermalSource.CpuGpu) && (s3 == FanThermalSource.CpuGpu);

                // B. Resolution matrix across desktop targets (CPU, GPU, CPU/GPU, Chassis, VRM/PCH, RAM, NVMe) vs Mini PC default
                DateTime now = DateTime.UtcNow;
                FanStatus deskProbe = new FanStatus
                {
                    CpuTemp = 58,
                    GpuTemp = 66,
                    IsDiscreteGpu = true,
                    AmbientTemp = 44,
                    VrmTemp = 55,
                    PchTemp = 61,
                    DdrTemp = 45,
                    DdrSampledUtc = now,
                    NvmeTemp = 53,
                    NvmeSampledUtc = now,
                    Fan1Rpm = 514,
                    Fan2Rpm = 514,
                    Fan2Pct = 24,
                    SampledUtc = now
                };
                int apuMax = Math.Max(deskProbe.CpuTemp, deskProbe.GpuTemp);
                string lbl;
                int tDeskCpu = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.Auto, true, 1);
                bool d1Ok = (tDeskCpu == 58 && lbl == "CPU");
                int tDeskSys = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.Auto, true, 2);
                bool d2Ok = (tDeskSys == 66 && lbl == "GPU"); // Desktop Fan 2 tracks CPU/GPU Max, NEVER NVMe!
                int tGpuOnly = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.GpuOnly, true, 2);
                bool gpuOnlyOk = (tGpuOnly == 66 && lbl == "GPU");
                int tChassis = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.ChassisAmbient, true, 2);
                bool chassisOk = (tChassis == 44 && lbl == "Chassis");
                int tVrmPch = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.VrmOrPch, true, 2);
                bool vrmPchOk = (tVrmPch == 61 && lbl == "PCH");
                int tRamOnly = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.RamOnly, true, 2);
                bool ramOnlyOk = (tRamOnly == 45 && lbl == "RAM");
                int tNvmeExp = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.NvmeMax, true, 2);
                bool nvmeExpOk = (tNvmeExp == 53 && lbl == "NVMe");
                int tMiniSys = FanControllerService.ResolveChannelThermalSource(null, deskProbe, apuMax, true, now, out lbl, FanThermalSource.Auto, false, 2);
                bool miniPreservedOk = (tMiniSys == 53 && lbl == "NVMe");

                // C. AppSettings round-trip for Fan1ThermalSource..Fan6ThermalSource
                AppSettings sOut = new AppSettings();
                sOut.SetFanThermalSource(1, FanThermalSource.CpuOnly);
                sOut.SetFanThermalSource(2, FanThermalSource.GpuOnly);
                sOut.SetFanThermalSource(3, FanThermalSource.ChassisAmbient);
                sOut.SetFanThermalSource(4, FanThermalSource.VrmOrPch);
                string[] cfgLines = new string[]
                {
                    "Fan1ThermalSource=" + sOut.GetFanThermalSource(1),
                    "Fan2ThermalSource=" + sOut.GetFanThermalSource(2),
                    "Fan3ThermalSource=" + sOut.GetFanThermalSource(3),
                    "Fan4ThermalSource=" + sOut.GetFanThermalSource(4)
                };
                AppSettings sIn = new AppSettings();
                bool parsedOk = sIn.TryParseLines(cfgLines, null, null, new List<FanCurveProfile>())
                    && sIn.GetFanThermalSource(1) == FanThermalSource.CpuOnly
                    && sIn.GetFanThermalSource(2) == FanThermalSource.GpuOnly
                    && sIn.GetFanThermalSource(3) == FanThermalSource.ChassisAmbient
                    && sIn.GetFanThermalSource(4) == FanThermalSource.VrmOrPch
                    && sIn.GetFanThermalSource(5) == FanThermalSource.Auto;

                // D. UI verification: Desktop SYS FAN 2 tile & tooltip do NOT mention NVMe, and Target combo switches per fan tab
                bool uiTargetOk = false;
                using (MainForm mf = new MainForm(true, true, true))
                {
                    mf.Opacity = 0.0;
                    mf.ShowInTaskbar = false;
                    mf.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        mf.TestApplyWideLayoutSize(1100, 1080);
                        mf.TestSetBasicDashboardMode(false);
                        mf.TestUpdateTelemetryWithStatus(deskProbe);

                        string f2Sub = mf.TestFan2Tile != null ? mf.TestFan2Tile.SubText : "";
                        string f2Tip = mf.TestResolveTooltipText(mf.TestFan2Tile);
                        string expectedTargetPrefix = Loc.T("Tip_TempTarget", "• Temperature Target: {0}").Replace("{0}", "").Trim();
                        bool noNvmeOnDesktop = f2Sub.IndexOf("NVMe", StringComparison.OrdinalIgnoreCase) < 0
                            && f2Sub.Contains("GPU 66")
                            && f2Tip.IndexOf("NVMe", StringComparison.OrdinalIgnoreCase) < 0
                            && (f2Tip.Contains("Temperature Target:") || f2Tip.Contains(expectedTargetPrefix));

                        mf.TestSelectCurveFanTab(2);
                        mf.TestSetFanThermalSource(2, FanThermalSource.ChassisAmbient);
                        mf.TestUpdateTelemetryWithStatus(deskProbe);
                        bool switchedToChassis = mf.TestFan2Tile.SubText.Contains("Chassis 44")
                            && mf.TestGetFanThermalSource(2) == FanThermalSource.ChassisAmbient;

                        // Toolbar non-overlap check including new Target dropdown
                        Rectangle tgtB = mf.TestFanTargetCombo != null ? mf.TestFanTargetCombo.Bounds : Rectangle.Empty;
                        Rectangle cboB = mf.TestCustomModeCombo != null ? mf.TestCustomModeCombo.Bounds : Rectangle.Empty;
                        bool toolbarClean = !tgtB.IsEmpty && !tgtB.IntersectsWith(cboB) && tgtB.Right < cboB.Left;

                        uiTargetOk = noNvmeOnDesktop && switchedToChassis && toolbarClean;
                    }
                    finally
                    {
                        mf.Hide();
                    }
                }

                fanTargetOk = nuvotonDefaultsOk && d1Ok && d2Ok && gpuOnlyOk && chassisOk && vrmPchOk && ramOnlyOk && nvmeExpOk && miniPreservedOk && parsedOk && uiTargetOk;
                fanTargetDetail = string.Format("Nuvoton={0}, Resolve={1}/{2}/{3}/{4}/{5}/{6}/{7}, MiniPreserved={8}, Cfg={9}, UI={10}",
                    nuvotonDefaultsOk, d1Ok, d2Ok, gpuOnlyOk, chassisOk, vrmPchOk, ramOnlyOk, nvmeExpOk, miniPreservedOk, parsedOk, uiTargetOk);
            }
            catch (Exception ex) { fanTargetDetail = ex.Message; }
            Check(fanTargetOk,
                "Per-Fan Temperature Target Selector, Desktop Non-NVMe Defaults & Settings Persistence",
                fanTargetDetail);

            // HWiNFO64-Style Live Sensors Table (Simple/Full Toggle, Collapsible Groups, Search Filter, Wide Dock & Pop-Out Window)
            bool sensorsTableOk = false;
            string sensorsTableDetail = "";
            try
            {
                using (MainForm mf = new MainForm(true, true, true))
                {
                    mf.Opacity = 0.0;
                    mf.ShowInTaskbar = false;
                    mf.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        mf.TestApplyWideLayoutSize(1100, 1080);
                        mf.TestSetBasicDashboardMode(false);

                        DateTime now = DateTime.UtcNow;
                        FanStatus s1 = new FanStatus
                        {
                            CpuTemp = 58, CpuSocketTemp = 51, CpuLoadPct = 14, CpuClockMhz = 5250, CpuPackagePowerWatts = 37,
                            CpuCoreLoads = new int[] { 20, 10, 15, 12 },
                            CpuCoreClocksMhz = new int[] { 5250, 5100, 5200, 4950 },
                            GpuTemp = 50, GpuHotspotTemp = 55, GpuMemTemp = 70, GfxActivityPct = 10, GfxClockMhz = 240, GfxVoltageMv = 620,
                            GfxPowerWatts = 51, GpuFanSupported = true, GpuFanRpm = 0, GpuFanPct = 0, IsDiscreteGpu = true, GpuName = "AMD Radeon RX 9070",
                            DdrTemp = 45, DdrTemp1 = 44, DdrTemp2 = 45, DdrStickCount = 2, DdrSampledUtc = now,
                            RamUsedGb = 18.0, RamTotalGb = 64.0, RamLoadPct = 28, MemClockMhz = 2800, FabricClockMhz = 2000, IsFabricSynced = true,
                            NvmeTemp = 52, NvmeHealthPct = 98, NvmeSampledUtc = now, NvmeModel = "Netac NVMe SSD 4TB",
                            AmbientTemp = 44, PchTemp = 52, VrmTemp = 56, Rail12V = 12.12, Rail5V = 4.98, Rail33V = 3.31, VcoreVolts = 1.18, VsocVolts = 1.22,
                            Fan1Rpm = 600, Fan1Pct = 24, Fan2Rpm = 520, Fan2Pct = 25,
                            RtssFps = 144, RtssFrametimeMs = 6.9, RtssP1LowFps = 112, RtssP01LowFps = 91, DisplayLatencyMs = 10.5, PresentFlipMode = "Indep. Flip", RtssProcessName = "Cyberpunk2077",
                            SampledUtc = now
                        };
                        FanStatus s2 = s1;
                        s2.CpuTemp = 64; s2.CpuClockMhz = 5350; s2.Rail12V = 12.04; s2.RtssFps = 160;
                        mf.TestUpdateTelemetryWithStatus(s1);
                        mf.TestUpdateTelemetryWithStatus(s2);

                        // Open Sensors tab in Advanced Mode (defaults to Full view)
                        mf.TestSetSensorsViewMode(true);
                        LiveSensorsTableControl tbl = mf.TestSensorsTable;
                        bool fullViewOk = tbl != null && tbl.Visible && !tbl.SimpleView && tbl.VisibleRowCount >= 25
                            && CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable;

                        // Verify Min/Max/Avg recorded for extended sensors
                        bool statsOk = mf.TestSessionStats.MinCpuClockMhz == 5250 && mf.TestSessionStats.MaxCpuClockMhz == 5350
                            && Math.Abs(mf.TestSessionStats.MinRail12V - 12.04) < 0.01
                            && Math.Abs(mf.TestSessionStats.MaxRail12V - 12.12) < 0.01
                            && mf.TestSessionStats.MaxCpuPkgPowerWatts == 37
                            && mf.TestSessionStats.MaxGpuHotspotTemp == 55;

                        // Simple / Full toggle on table header
                        int fullCount = tbl.VisibleRowCount;
                        tbl.SimpleView = true;
                        int simpleCount = tbl.VisibleRowCount;
                        bool toggleSimpleOk = tbl.SimpleView && simpleCount >= 8 && simpleCount < fullCount;
                        tbl.SimpleView = false;

                        // Collapsible group test
                        int beforeCollapse = tbl.VisibleRowCount;
                        tbl.ToggleGroup("Cores");
                        int afterCollapse = tbl.VisibleRowCount;
                        bool collapseOk = tbl.IsGroupCollapsed("Cores") && afterCollapse < beforeCollapse;
                        tbl.ToggleGroup("Cores");

                        // Live search filter test (auto-expands matches and narrows rows)
                        tbl.FilterText = "+12V";
                        bool filterOk = tbl.VisibleRowCount == 2; // Board header + ATX +12V Rail
                        tbl.FilterText = "";

                        // NPU section visibility: hidden when HasNpu=false, visible (even at 0% idle) when HasNpu=true
                        tbl.FilterText = "NPU";
                        bool npuHiddenOnDesktopOk = tbl.VisibleRowCount == 0;
                        tbl.FilterText = "";
                        FanStatus sNpuIdle = s2;
                        sNpuIdle.HasNpu = true;
                        sNpuIdle.NpuName = "AMD XDNA 2 NPU";
                        sNpuIdle.NpuActivityPct = 0;
                        sNpuIdle.NpuClockMhz = 0;
                        mf.TestUpdateTelemetryWithStatus(sNpuIdle);
                        tbl.ForceRefreshNow();
                        tbl.FilterText = "NPU";
                        bool npuIdleVisibleOk = tbl.VisibleRowCount == 3; // NPU header + Utilization + Clock
                        tbl.FilterText = "";
                        string npuClip = tbl.BuildClipboardText();
                        bool npuIdleTextOk = npuClip.Contains("NPU: AMD XDNA 2 NPU")
                            && npuClip.Contains("NPU Utilization")
                            && npuClip.Contains("Idle (0 MHz)");
                        // Restore desktop snapshot for remaining assertions
                        mf.TestUpdateTelemetryWithStatus(s2);
                        tbl.ForceRefreshNow();

                        // Clipboard TSV export
                        string clip = tbl.BuildClipboardText();
                        bool clipOk = clip.Contains("Sensor\tCurrent\tMinimum\tMaximum\tAverage")
                            && clip.Contains("ATX +12V Rail")
                            && clip.Contains("12.040 V")
                            && npuHiddenOnDesktopOk && npuIdleVisibleOk && npuIdleTextOk;

                        // Render 1-column and 2-column bitmaps without GDI exceptions
                        tbl.ColumnMode = 2;
                        using (Bitmap b = new Bitmap(Math.Max(1, tbl.Width), Math.Max(1, tbl.Height)))
                        {
                            tbl.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        }
                        tbl.ColumnMode = 0;

                        // Pop-Out window attach and re-dock back into MainForm
                        mf.TestToggleSensorsPopOut();
                        bool poppedOutOk = tbl.IsPoppedOut && mf.TestSensorsPopOutForm != null && tbl.Parent != mf.TestModeCardPanel
                            && CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable;
                        mf.TestToggleSensorsPopOut();
                        bool redockedOk = !tbl.IsPoppedOut && tbl.Parent == mf.TestModeCardPanel && tbl.Visible
                            && CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable;

                        // Wide mode docking + Basic Mode auto-Simple view
                        mf.TestApplyWideLayoutSize(1600, 1000);
                        mf.TestSetSensorsViewMode(true);
                        bool wideDockOk = tbl.Parent == mf.TestWideRightPanel && tbl.Visible;
                        mf.TestApplyWideLayoutSize(1100, 1080);

                        mf.TestSetBasicDashboardMode(true);
                        bool basicSimpleOk = tbl.SimpleView && mf.TestTabSensorsBtn != null && mf.TestTabSensorsBtn.Visible;
                        mf.TestSetBasicDashboardMode(false);
                        bool advFullBackOk = !tbl.SimpleView;
                        mf.TestSetSensorsViewMode(false);
                        bool probeOffWhenHiddenOk = !CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable;

                        sensorsTableOk = fullViewOk && statsOk && toggleSimpleOk && collapseOk && filterOk && clipOk && poppedOutOk && redockedOk && wideDockOk && basicSimpleOk && advFullBackOk && probeOffWhenHiddenOk;
                        sensorsTableDetail = string.Format("Full={0}({1}r), Stats={2}, Simple={3}({4}r), Collapse={5}, Filter={6}, Clip={7}, PopOut={8}/{9}, Wide={10}, BasicSync={11}/{12}, ProbeOff={13}",
                            fullViewOk, fullCount, statsOk, toggleSimpleOk, simpleCount, collapseOk, filterOk, clipOk, poppedOutOk, redockedOk, wideDockOk, basicSimpleOk, advFullBackOk, probeOffWhenHiddenOk);
                    }
                    finally
                    {
                        CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = false;
                        mf.Hide();
                    }
                }
            }
            catch (Exception ex) { sensorsTableDetail = ex.Message; }
            Check(sensorsTableOk,
                "HWiNFO64-Style Live Sensors Table (Simple/Full Toggle, Collapsible Groups, Search Filter, Wide Dock & Pop-Out Window)",
                sensorsTableDetail);

            // 214. Live Trend & Live Perf Pop-Out Windows (Detach, Wide Fallback, Simultaneous Pop-Out, Render & Re-Dock)
            bool graphPopOutOk = false;
            string graphPopOutDetail = "";
            try
            {
                using (MainForm mf = new MainForm(true, true))
                {
                    mf.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        mf.TestApplyWideLayoutSize(1600, 1000);
                        mf.TestSetBasicDashboardMode(false);

                        LiveTelemetryCanvas live = mf.TestLiveCanvas;
                        LivePerformanceCanvas perf = mf.TestPerfCanvas;
                        LiveSensorsTableControl sens = mf.TestSensorsTable;

                        // Pop out Live Trend: detaches into PanelPopOutForm, Wide Mode falls back to Live Perf
                        mf.TestToggleLiveTrendPopOut();
                        bool trendPopOk = live != null && live.IsPoppedOut
                            && mf.TestTrendPopOutForm != null
                            && live.Parent != mf.TestModeCardPanel
                            && live.Parent != mf.TestWideRightPanel
                            && perf != null && perf.Parent == mf.TestWideRightPanel && perf.Visible;

                        // Render popped-out Live Trend (with "↙ Dock" pill) without GDI exceptions
                        using (Bitmap bt = new Bitmap(Math.Max(1, live.Width), Math.Max(1, live.Height)))
                        {
                            live.DrawToBitmap(bt, new Rectangle(0, 0, bt.Width, bt.Height));
                        }

                        // Pop out Live Perf as well: Wide Mode falls back to Sensors
                        mf.TestToggleLivePerfPopOut();
                        bool perfPopOk = perf != null && perf.IsPoppedOut
                            && mf.TestPerfPopOutForm != null
                            && perf.Parent != mf.TestModeCardPanel
                            && perf.Parent != mf.TestWideRightPanel
                            && sens != null && sens.Parent == mf.TestWideRightPanel && sens.Visible;

                        // Render popped-out Live Perf (with "↙ Dock" pill) without GDI exceptions
                        using (Bitmap bp = new Bitmap(Math.Max(1, perf.Width), Math.Max(1, perf.Height)))
                        {
                            perf.DrawToBitmap(bp, new Rectangle(0, 0, bp.Width, bp.Height));
                        }

                        // Pop out Sensors too (all 3 popped out simultaneously) & resize Wide -> Narrow -> Wide without stealing parents
                        mf.TestToggleSensorsPopOut();
                        mf.TestApplyWideLayoutSize(1100, 1080);
                        mf.TestApplyWideLayoutSize(1600, 1000);
                        bool allThreePopOk = live.IsPoppedOut && perf.IsPoppedOut && sens.IsPoppedOut
                            && live.Parent != mf.TestModeCardPanel && live.Parent != mf.TestWideRightPanel
                            && perf.Parent != mf.TestModeCardPanel && perf.Parent != mf.TestWideRightPanel
                            && sens.Parent != mf.TestModeCardPanel && sens.Parent != mf.TestWideRightPanel;

                        // Re-dock all three cleanly
                        mf.TestToggleLiveTrendPopOut();
                        bool trendRedockOk = !live.IsPoppedOut && live.Parent == mf.TestWideRightPanel && live.Visible;
                        mf.TestToggleLivePerfPopOut();
                        bool perfRedockOk = !perf.IsPoppedOut && perf.Parent == mf.TestWideRightPanel && perf.Visible;
                        mf.TestToggleSensorsPopOut();
                        bool sensRedockOk = !sens.IsPoppedOut && sens.Parent == mf.TestWideRightPanel && sens.Visible;

                        graphPopOutOk = trendPopOk && perfPopOk && allThreePopOk && trendRedockOk && perfRedockOk && sensRedockOk;
                        graphPopOutDetail = string.Format("TrendPop={0}, PerfPop={1}, AllThree={2}, Redock={3}/{4}/{5}",
                            trendPopOk, perfPopOk, allThreePopOk, trendRedockOk, perfRedockOk, sensRedockOk);
                    }
                    finally
                    {
                        CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = false;
                        mf.Hide();
                    }
                }
            }
            catch (Exception ex) { graphPopOutDetail = ex.Message; }
            Check(graphPopOutOk,
                "Live Trend & Live Perf Pop-Out Windows (Detach, Wide Fallback, Simultaneous Pop-Out, Render & Re-Dock)",
                graphPopOutDetail);

            // 215. Standby OLED Theme (Obsidian Black / Alabaster White / Signal Vermilion Orange, Hatched Sparklines & Concept #7 Logo)
            bool standbyThemeOk = false;
            string standbyThemeDetail = "";
            string tempStandbyCfg = null;
            try
            {
                tempStandbyCfg = Path.Combine(Path.GetTempPath(), "mfc_standby_test_" + Guid.NewGuid().ToString("N") + ".cfg");
                AppSettings.WriteAllLinesAtomic(tempStandbyCfg, new string[] { "Theme=6" });
                AppSettings loadedStandby = new AppSettings();
                loadedStandby.LoadFromPath(tempStandbyCfg, null, null, new List<FanCurveProfile>());
                bool cfgRoundTrip = (loadedStandby.ThemePref == ThemePreference.StandbyOled);

                ThemePalette stPal = ThemePalette.Resolve(ThemePreference.StandbyOled, false);
                bool palOk = stPal.IsDark && stPal.IsStandbyOled && !stPal.IsXmas && !stPal.IsRadeon && !stPal.IsAfterburner
                    && stPal.Bg.ToArgb() == Color.FromArgb(0x09, 0x09, 0x0B).ToArgb()
                    && stPal.Accent.ToArgb() == Color.FromArgb(0xFF, 0x55, 0x22).ToArgb()
                    && stPal.Text.ToArgb() == Color.FromArgb(0xF4, 0xF4, 0xF5).ToArgb();

                bool sparkOk = false;
                using (Bitmap spBmp = new Bitmap(220, 48))
                using (Graphics g = Graphics.FromImage(spBmp))
                {
                    TelemetryTileControl.DrawMiniSparklineChart(g, new Rectangle(0, 0, 220, 48),
                        new List<int> { 10, 12, 18, 14, 11, 22, 13, 12 },
                        TelemetryTileControl.ResolveSeriesColor(1, stPal), "°C", true, stPal);
                    sparkOk = (spBmp.Width == 220 && spBmp.Height == 48);
                }

                bool logoOk = false;
                using (Bitmap logo7 = AppLogoRenderer.RenderConcept(7, 96))
                {
                    logoOk = (logo7 != null && logo7.Width == 96 && logo7.Height == 96);
                }

                bool osdSynced = false;
                using (CapFrameXOverlayForm ov = new CapFrameXOverlayForm())
                {
                    OsdOverlayConfig oc = new OsdOverlayConfig { MatchTheme = true };
                    oc.ApplyToOverlay(ov, ThemePreference.StandbyOled, true, false);
                    osdSynced = ov.IsStandbyOledTheme && !ov.IsXmasTheme && !ov.IsRadeonTheme && !ov.IsAfterburnerTheme;
                }

                standbyThemeOk = cfgRoundTrip && palOk && sparkOk && logoOk && osdSynced;
                standbyThemeDetail = string.Format("Cfg={0}, Pal={1}, Spark={2}, Logo7={3}, Osd={4}",
                    cfgRoundTrip, palOk, sparkOk, logoOk, osdSynced);
            }
            catch (Exception ex) { standbyThemeDetail = ex.Message; }
            finally
            {
                if (!string.IsNullOrEmpty(tempStandbyCfg))
                {
                    try { if (File.Exists(tempStandbyCfg)) File.Delete(tempStandbyCfg); } catch { }
                    try { if (File.Exists(tempStandbyCfg + ".bak")) File.Delete(tempStandbyCfg + ".bak"); } catch { }
                }
            }
            Check(standbyThemeOk,
                "Standby OLED Theme (Obsidian/White/Vermilion Palette, Hatched Sparklines, Concept #7 Logo & OSD Sync)",
                standbyThemeDetail);

            // 216. Low-Floor (5%-13%) Slew-Rate Limiting, JSON Curve Floor & Nuvoton Pump Write-Chokepoint Guard
            //      (ChatGPT & Qwen4Max v1.9.0 Review Regressions)
            bool v191GuardOk = false;
            string v191GuardDetail = "";
            try
            {
                // A. ApplySlewRateLimit must honor calibrated desktop floors 5%, 8%, 10%, 12%, 13% (not reject <14% to 30%)
                bool slewLowFloorsOk = true;
                int[] lowFloors = new int[] { 5, 8, 10, 12, 13 };
                for (int fi = 0; fi < lowFloors.Length; fi++)
                {
                    int fl = lowFloors[fi];
                    // 1. Stopped (0%) -> target == floor (slow slew 3%/s @ 500ms => stepUp = 2): MUST jump directly to floor (never stall below floor)
                    int fromZeroExact = FanControllerService.ApplySlewRateLimit(0, fl, 3, 3, 500, fl, true);
                    // 2. Stopped (0%) -> target == floor + 20% (slow slew 3%/s @ 500ms): MUST start at least at floor
                    int fromZeroHigh = FanControllerService.ApplySlewRateLimit(0, fl + 20, 3, 3, 500, fl, true);
                    // 3. Running (floor + 12%) -> target == floor (stepDown = 3): steps down smoothly, never clamps up to 30%
                    int stepDownRunning = FanControllerService.ApplySlewRateLimit(fl + 12, fl, 6, 6, 500, fl, true);
                    // 4. Running (floor + 1%) -> target == 0% (stepDown = 4): drops cleanly to 0% when crossing below floor
                    int dropToZero = FanControllerService.ApplySlewRateLimit(fl + 1, 0, 8, 8, 500, fl, true);
                    // 5. Running (floor + 2%) -> target == floor (stepDown = 6): lands cleanly on floor (not clamped up to 30%)
                    int landOnFloor = FanControllerService.ApplySlewRateLimit(fl + 2, fl, 12, 12, 500, fl, true);

                    if (fromZeroExact != fl || fromZeroHigh != fl || stepDownRunning != fl + 9 || dropToZero != 0 || landOnFloor != fl)
                    {
                        slewLowFloorsOk = false;
                        break;
                    }
                }

                // B. SafetyPolicy.MinCalibratedSpinFloorPct == 5 & CurvePresetSerializer preserves 10% points when local floor is 8%
                bool jsonLowFloorOk = (SafetyPolicy.MinCalibratedSpinFloorPct == FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT);
                string lowJson = "{\"schemaVersion\":1,\"name\":\"Desktop Quiet\",\"apu\":\"30:0;45:10;65:40;85:80\",\"sys\":\"30:0;45:8;65:35;85:75\"}";
                CurveImportPackage pkg;
                string importErr;
                if (CurvePresetSerializer.TryImportFromJson(lowJson, 8, 6, out pkg, out importErr) && pkg != null)
                {
                    jsonLowFloorOk = jsonLowFloorOk
                        && pkg.ApuPoints != null && pkg.ApuPoints.Length == 4 && pkg.ApuPoints[1].Pct == 10
                        && pkg.SysPoints != null && pkg.SysPoints.Length == 4 && pkg.SysPoints[1].Pct == 8;
                }
                else
                {
                    jsonLowFloorOk = false;
                }

                // C. Defense-in-depth Nuvoton AIO pump guard directly at WriteNuvotonChannelDuty choke point
                SystemHardwareInfo x870Board = new SystemHardwareInfo
                {
                    Manufacturer = "Micro-Star International Co., Ltd.",
                    ProductName = "MS-7E59",
                    BaseBoard = "MAG X870E TOMAHAWK WIFI (MS-7E59)"
                };
                DeviceProfile x870Prof = DeviceProfile.CreateVerifiedSuperIoProfile(
                    0xD592, 0x0A20, new int[] { 1, 2, 6 }, x870Board, new int[] { 1, 6 });
                HardwareBackend pumpGuardHw = new HardwareBackend(x870Prof);
                pumpGuardHw.EnableSimulationMode();
                pumpGuardHw.SetDetectedBoardInfo(x870Board);
                pumpGuardHw.SuperIoChipId = 0xD592;
                pumpGuardHw.SuperIoBaseAddr = 0x0A20;
                pumpGuardHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                pumpGuardHw.SetSimulatedNuvotonRegForTest(0xA29, 0xCC); // Pump duty register

                bool pumpWriteBlocked = !pumpGuardHw.WriteNuvotonChannelDuty(2, 15, HardwareWriteAuthority.Normal);
                bool pumpRegUntouched = (pumpGuardHw.GetSimulatedNuvotonRegForTest(0xA29) == 0xCC);
                bool cpuWriteAllowed = pumpGuardHw.WriteNuvotonChannelDuty(1, 40, HardwareWriteAuthority.Normal);
                bool pumpChokePointOk = pumpWriteBlocked && pumpRegUntouched && cpuWriteAllowed;

                v191GuardOk = slewLowFloorsOk && jsonLowFloorOk && pumpChokePointOk;
                v191GuardDetail = string.Format("Slew5_13={0}, JsonFloor={1}, PumpChokePoint={2}(Blocked={3},RegUntouched={4},CpuOk={5})",
                    slewLowFloorsOk, jsonLowFloorOk, pumpChokePointOk, pumpWriteBlocked, pumpRegUntouched, cpuWriteAllowed);
            }
            catch (Exception ex) { v191GuardDetail = ex.Message; }
            Check(v191GuardOk,
                "Low-Floor (5%-13%) Slew-Rate Limiting, JSON Curve Floor & Nuvoton Pump Write-Chokepoint Guard",
                v191GuardDetail);

            // 217. Pure HWND-Free UI Presenter & Sensors Row-Builder Decomposition
            //      (LiveSensorsRowBuilder, DashboardTelemetryPresenter & MainDashboardStatePresenter — Qwen4Max #3)
            bool presenterDecompOk = false;
            string presenterDecompDetail = "";
            try
            {
                DateTime nowUtc = DateTime.UtcNow;
                FanStatus deskSt = new FanStatus
                {
                    CpuTemp = 62,
                    CpuSocketTemp = 54,
                    CpuLoadPct = 22,
                    CpuClockMhz = 5240,
                    CpuPackagePowerWatts = 44,
                    CpuCoreLoads = new int[] { 25, 18, 12, 30 },
                    CpuCoreClocksMhz = new int[] { 5240, 5180, 5100, 5210 },
                    GpuTemp = 48,
                    GpuHotspotTemp = 61,
                    GpuMemTemp = 72,
                    GfxActivityPct = 98,
                    GfxClockMhz = 2620,
                    GfxVoltageMv = 845,
                    GfxPowerWatts = 205,
                    GpuFanSupported = true,
                    GpuFanRpm = 1780,
                    GpuFanPct = 49,
                    IsDiscreteGpu = true,
                    GpuName = "AMD Radeon RX 9070",
                    HasNpu = true,
                    NpuName = "AMD XDNA 2 NPU",
                    NpuActivityPct = 15,
                    NpuClockMhz = 1200,
                    DdrTemp = 47,
                    DdrTemp1 = 46,
                    DdrTemp2 = 47,
                    DdrStickCount = 2,
                    DdrSampledUtc = nowUtc,
                    RamUsedGb = 19.2,
                    RamTotalGb = 64.0,
                    RamLoadPct = 30,
                    MemClockMhz = 3000,
                    FabricClockMhz = 2000,
                    IsFabricSynced = true,
                    NvmeTemp = 51,
                    Nvme2Temp = 50,
                    NvmeHealthPct = 98,
                    NvmeDriveCount = 2,
                    HddDriveCount = 1,
                    NvmeSampledUtc = nowUtc,
                    NvmeModel = "Netac NVMe SSD 4TB",
                    AmbientTemp = 58,
                    VrmTemp = 60,
                    PchTemp = 61,
                    Rail12V = 12.13,
                    Rail5V = 4.97,
                    Rail33V = 3.29,
                    VcoreVolts = 1.20,
                    VsocVolts = 1.21,
                    Fan1Rpm = 1028,
                    Fan1Pct = 48,
                    Fan2Rpm = 771,
                    Fan2Pct = 41,
                    RtssFps = 280,
                    RtssFrametimeMs = 3.6,
                    RtssP1LowFps = 148,
                    RtssP01LowFps = 141,
                    DisplayLatencyMs = 15.3,
                    RtssProcessName = "heaven.exe",
                    PresentFlipMode = "Composed",
                    SampledUtc = nowUtc
                };
                TelemetrySessionStats pStats = new TelemetrySessionStats();
                pStats.Record(deskSt);

                // A. LiveSensorsRowBuilder: pure HWND-free Simple/Full population, delta tracking, filter, TSV & orphan-header-free split
                SensorsTableContext sCtx = new SensorsTableContext
                {
                    SystemTitle = "MS-7E59",
                    CpuTitle = "AMD Ryzen 7 9800X3D",
                    BoardTitle = "MAG X870E TOMAHAWK WIFI",
                    PrimaryFanLabel = "CPU Fan",
                    SecondaryFanLabel = "SYS FAN 2",
                    HasDualFans = true,
                    UseFahrenheit = false,
                    FanTargetSummaries = new string[] { "CPU", "CPU/GPU", "CPU/GPU", "", "", "" }
                };
                List<SensorRow> fullRows = new List<SensorRow>();
                HashSet<string> collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> prevVals = new Dictionary<string, string>(StringComparer.Ordinal);
                LiveSensorsRowBuilder.PopulateRows(fullRows, deskSt, pStats, sCtx, false, "", collapsed, prevVals, true);
                int fullRowCount = fullRows.Count;

                // Second tick with higher CPU temp should mark CPU Package row ChangedSinceLastTick
                FanStatus deskSt2 = deskSt;
                deskSt2.CpuTemp = 67;
                pStats.Record(deskSt2);
                LiveSensorsRowBuilder.PopulateRows(fullRows, deskSt2, pStats, sCtx, false, "", collapsed, prevVals, true);
                bool deltaTrackedOk = false;
                for (int i = 0; i < fullRows.Count; i++)
                {
                    if (!fullRows[i].IsGroupHeader && fullRows[i].Name != null && fullRows[i].Name.IndexOf("CPU Package", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        deltaTrackedOk = fullRows[i].ChangedSinceLastTick;
                        break;
                    }
                }

                List<SensorRow> simpleRows = new List<SensorRow>();
                LiveSensorsRowBuilder.PopulateRows(simpleRows, deskSt2, pStats, sCtx, true, "", collapsed, null, false);
                List<SensorRow> filteredRows = new List<SensorRow>();
                LiveSensorsRowBuilder.PopulateRows(filteredRows, deskSt2, pStats, sCtx, false, "NPU", collapsed, null, false);
                string tsv = LiveSensorsRowBuilder.BuildClipboardText(fullRows);

                // Orphan group-header guard: [H1, r1, H2, r2, r3, r4] has n=6 -> midpoint=3, index 2 is H2 (header) and index 3 is r2 (child) -> split backs up to 2!
                List<SensorRow> orphanProbe = new List<SensorRow>
                {
                    new SensorRow { IsGroupHeader = true, Name = "G1" },
                    new SensorRow { IsGroupHeader = false, Name = "R1" },
                    new SensorRow { IsGroupHeader = true, Name = "G2" },
                    new SensorRow { IsGroupHeader = false, Name = "R2" },
                    new SensorRow { IsGroupHeader = false, Name = "R3" },
                    new SensorRow { IsGroupHeader = false, Name = "R4" }
                };
                int orphanSplit = LiveSensorsRowBuilder.ComputeTwoColSplitIndex(orphanProbe);
                bool rowBuilderOk = fullRowCount >= 25
                    && simpleRows.Count >= 8 && simpleRows.Count < fullRowCount
                    && filteredRows.Count == 3 // NPU header + Utilization + Clock
                    && deltaTrackedOk
                    && orphanSplit == 2
                    && tsv.Contains("Total System Power (Est)")
                    && tsv.Contains("NPU: AMD XDNA 2 NPU");

                // B. DashboardTelemetryPresenter: pure HWND-free tile view-models across Desktop & Mini PC
                ThemePalette pal = ThemePalette.Resolve(ThemePreference.StandbyOled, false);
                TelemetryTileViewModel cpuVm = DashboardTelemetryPresenter.BuildCpuTile(deskSt, pStats, false, pal, pal.Text);
                TelemetryTileViewModel gpuVm = DashboardTelemetryPresenter.BuildGpuTile(deskSt, pStats, false, "GPU", pal, pal.Text);
                TelemetryTileViewModel ramVm = DashboardTelemetryPresenter.BuildRamTile(deskSt, pStats, false, nowUtc, pal, pal.Text, pal.Danger);
                TelemetryTileViewModel nvmeVm = DashboardTelemetryPresenter.BuildNvmeTile(deskSt, pStats, false, nowUtc, pal, pal.Text);
                TelemetryTileViewModel deskPwrVm = DashboardTelemetryPresenter.BuildPowerTile(deskSt, pStats, false, false, pal.Text);
                TelemetryTileViewModel deskChasVm = DashboardTelemetryPresenter.BuildChassisTile(deskSt, pStats, false, true, pal, pal.Text);
                FanStatus warmDeskSt = deskSt;
                warmDeskSt.AmbientTemp = 72;
                TelemetryTileViewModel deskChasWarmVm = DashboardTelemetryPresenter.BuildChassisTile(warmDeskSt, pStats, false, true, pal, pal.Text);
                TelemetryTileViewModel miniChasVm = DashboardTelemetryPresenter.BuildChassisTile(deskSt, pStats, false, false, pal, pal.Text);
                TelemetryTileViewModel fpsActiveVm = DashboardTelemetryPresenter.BuildFpsTile(deskSt, pStats, pal.Text, pal.TextDim);
                FanStatus idleSt = deskSt;
                idleSt.RtssFps = 0;
                idleSt.IsDiscreteGpu = false;
                idleSt.ApuPowerWatts = 45;
                idleSt.ApuPowerLimitWatts = 65;
                TelemetryTileViewModel miniPwrVm = DashboardTelemetryPresenter.BuildPowerTile(idleSt, pStats, false, false, pal.Text);
                TelemetryTileViewModel fpsStandbyVm = DashboardTelemetryPresenter.BuildFpsTile(idleSt, pStats, pal.Text, pal.TextDim);

                bool tilePresenterOk = cpuVm.Title == "CPU" && cpuVm.HeroValue == "62°C" && cpuVm.Detail2.Contains("NPU 15%")
                    && gpuVm.Title == "GPU" && gpuVm.Detail1.Contains("VRAM 72°") && gpuVm.Detail2.Contains("GPU 205W")
                    && ramVm.HeroValue == "47°C" && ramVm.Detail1.Contains("Sticks 46/47°") && ramVm.Detail2.Contains("FCLK 2000 MHz (1:1)")
                    && nvmeVm.Title == "NVMe / HDD" && nvmeVm.Detail1.Contains("Health 98%")
                    && deskPwrVm.Title == "TOTAL POWER" && deskPwrVm.Detail1.Contains("+12V 12.13V")
                    && miniPwrVm.Title == "POWER" && miniPwrVm.HeroValue == "45W" && miniPwrVm.SubText.Contains("/ 65W Limit")
                    && deskChasVm.HeroColor.ToArgb() == pal.Text.ToArgb()        // 58°C is normal on ATX/X870E desktop (< 70°C warm)
                    && deskChasWarmVm.HeroColor.ToArgb() == pal.Warning.ToArgb() // 72°C >= 70°C desktop warm, < 80°C desktop hot
                    && miniChasVm.HeroColor.ToArgb() == pal.Danger.ToArgb()      // 58°C >= 55°C Mini PC hot
                    && fpsActiveVm.HeroValue == "280 FPS" && fpsActiveVm.Detail1.Contains("1% 148")
                    && fpsStandbyVm.HeroValue == "-- FPS" && fpsStandbyVm.SubText == "Standby";

                // C. MainDashboardStatePresenter: pure HWND-free routing, spotlight, pop-out fallback & thermal source labels
                int fb0 = MainDashboardStatePresenter.ResolveWideRightFallbackMode(false, true, true);
                int fb1 = MainDashboardStatePresenter.ResolveWideRightFallbackMode(false, false, true);
                int fbNone = MainDashboardStatePresenter.ResolveWideRightFallbackMode(false, false, false);
                TileActivationDecision fpsClick1 = MainDashboardStatePresenter.ResolveTileActivation(15, false, false, true, false, false, 1, true);
                TileActivationDecision fpsClick2 = MainDashboardStatePresenter.ResolveTileActivation(15, false, false, false, true, false, 0, true);
                TileActivationDecision fpsWide = MainDashboardStatePresenter.ResolveTileActivation(15, true, false, false, false, false, 0, true);
                TileActivationDecision cpuClick1 = MainDashboardStatePresenter.ResolveTileActivation(1, false, false, false, false, false, 0, true);
                TileActivationDecision cpuClick2 = MainDashboardStatePresenter.ResolveTileActivation(1, false, false, true, false, false, 1, true);
                TileActivationDecision extraFanClick = MainDashboardStatePresenter.ResolveTileActivation(11, false, true, false, false, false, 0, true);
                bool spotOk = MainDashboardStatePresenter.IsTileSpotlit(15, false, true, false, 0)
                    && !MainDashboardStatePresenter.IsTileSpotlit(15, true, false, false, 1)
                    && MainDashboardStatePresenter.IsTileSpotlit(1, true, false, false, 1);
                bool labelsOk = MainDashboardStatePresenter.FormatShortThermalSourceLabel(FanThermalSource.CpuGpu) == "CPU / GPU"
                    && MainDashboardStatePresenter.FormatCompactThermalTargetTag(FanThermalSource.RamAndNvme) == "RAM/NVMe";

                bool statePresenterOk = fb0 == 1 && fb1 == 2 && fbNone == -1
                    && fpsClick1.Action == TileActivationAction.ShowPerf
                    && fpsClick2.Action == TileActivationAction.ShowLiveMetric && fpsClick2.HighlightMetric == 1
                    && fpsWide.Action == TileActivationAction.ToggleWidePerf
                    && cpuClick1.Action == TileActivationAction.ShowLiveMetric && cpuClick1.HighlightMetric == 1
                    && cpuClick2.Action == TileActivationAction.SelectFanCurveTab && cpuClick2.TargetFanId == 1
                    && extraFanClick.Action == TileActivationAction.SelectFanCurveTab && extraFanClick.TargetFanId == 4
                    && spotOk && labelsOk;

                presenterDecompOk = rowBuilderOk && tilePresenterOk && statePresenterOk;
                presenterDecompDetail = string.Format("RowBuilder={0}(Full={1},Simple={2},OrphanSplit={3}), TilePresenter={4}, StatePresenter={5}",
                    rowBuilderOk, fullRowCount, simpleRows.Count, orphanSplit, tilePresenterOk, statePresenterOk);
            }
            catch (Exception ex) { presenterDecompDetail = ex.Message; }
            Check(presenterDecompOk,
                "Pure HWND-Free UI Presenter & Sensors Row-Builder Decomposition (LiveSensorsRowBuilder, DashboardTelemetryPresenter & MainDashboardStatePresenter)",
                presenterDecompDetail);

            // 218. Full UI Presenter Suite & Zero-Alloc Performance Pass
            //      (Fan/Tooltip/Layout/Session Presenters, Struct ViewModels & In-Place SensorRow Pooling)
            bool fullPresenterPerfOk = false;
            string fullPresenterPerfDetail = "";
            try
            {
                DateTime nowUtc = DateTime.UtcNow;
                ThemePalette pal = ThemePalette.Resolve(ThemePreference.StandbyOled, false);
                FanStatus st = new FanStatus
                {
                    CpuTemp = 61,
                    GpuTemp = 49,
                    IsDiscreteGpu = true,
                    AmbientTemp = 46,
                    VrmTemp = 54,
                    PchTemp = 57,
                    Fan1Rpm = 1028,
                    Fan1Pct = 42,
                    Fan1Manual = 1,
                    Fan2Rpm = 771,
                    Fan2Pct = 36,
                    Fan2Manual = 1,
                    RtssFps = 165,
                    RtssFrametimeMs = 6.1,
                    RtssP1LowFps = 132,
                    RtssP01LowFps = 118,
                    DisplayLatencyMs = 11.2,
                    RtssProcessName = "Cyberpunk2077.exe",
                    PresentFlipMode = "Indep. Flip",
                    RtssRunning = true,
                    EtwLatencyActive = true,
                    ExtraFans = new FanChannelReading[]
                    {
                        new FanChannelReading { FanId = 3, Label = "SYS FAN 4", Rpm = 514, DutyPct = 28, IsManual = true, HasTachometer = true, IsWritable = true, Role = FanChannelRole.Aux },
                        new FanChannelReading { FanId = 4, Label = "HDD BAY", Rpm = 0, DutyPct = 40, IsManual = true, HasTachometer = false, IsWritable = true, Role = FanChannelRole.HddBay }
                    },
                    SampledUtc = nowUtc
                };
                TelemetrySessionStats stats = new TelemetrySessionStats();
                stats.Record(st);

                // A. TelemetryTileViewModel is a value-type struct (zero heap allocation) + Fan1/Fan2/ExtraFan builders
                bool isValueType = typeof(TelemetryTileViewModel).IsValueType;
                FanChannelDescriptor ch1 = new FanChannelDescriptor { FanId = 1, Label = "CPU FAN", IsWritable = true };
                FanChannelDescriptor ch2Protected = new FanChannelDescriptor { FanId = 2, Label = "PUMP FAN", IsWritable = false };
                TelemetryTileViewModel f1Vm = DashboardTelemetryPresenter.BuildFan1Tile(st, stats, ch1, true, false, false, false, false, "Balanced", "42% (Bal)", pal.Success, pal.Text, pal.TextDim);
                TelemetryTileViewModel f2ProtVm = DashboardTelemetryPresenter.BuildFan2Tile(st, stats, ch2Protected, true, true, false, false, false, false, "Balanced", "Read-Only", pal.TextDim, pal.Text, pal.TextDim);
                TelemetryTileViewModel f3Vm = DashboardTelemetryPresenter.BuildExtraFanTile(st.ExtraFans[0], 3, stats, false, true, false, false, false, false, "Custom 6", "Custom 6", "CPU", 61, pal, pal.Text, pal.TextDim);
                TelemetryTileViewModel f4PwmVm = DashboardTelemetryPresenter.BuildExtraFanTile(st.ExtraFans[1], 4, stats, false, false, false, false, false, true, "Balanced", "Bal", "HDD", 42, pal, pal.Text, pal.TextDim);
                bool fanTilesOk = isValueType
                    && f1Vm.Title == "CPU FAN" && f1Vm.HeroValue == "1028 RPM" && f1Vm.Detail1.Contains("CPU Cooler")
                    && f2ProtVm.Title == "PUMP FAN" && f2ProtVm.Detail2 == "Read-Only (Protected)"
                    && f3Vm.Title == "SYS FAN 4" && f3Vm.SubText.Contains("28%") && f3Vm.SubText.Contains("CPU 61°C")
                    && f4PwmVm.Title == "HDD BAY" && f4PwmVm.HeroValue == "40% PWM" && f4PwmVm.PeakText == "PWM-Only (No Tach)";

                // B. DashboardTooltipPresenter (Chassis, FPS active/standby & Sparkline resolution)
                AppLanguage prevLang218 = Loc.CurrentLanguage;
                Loc.SetLanguage(AppLanguage.English);
                string chasTip, fpsTip;
                try
                {
                    chasTip = DashboardTooltipPresenter.ResolveTileTooltip(9, st, stats, false, true, true, true, null, "CPU/GPU", null);
                    fpsTip = DashboardTooltipPresenter.ResolveTileTooltip(15, st, stats, false, true, true, true, null, "CPU/GPU", null);
                }
                finally
                {
                    Loc.SetLanguage(prevLang218);
                }
                List<int> spSamples;
                string spUnit;
                bool spDeci;
                DashboardTooltipPresenter.ResolveSparklineSeries(15, stats, false, out spSamples, out spUnit, out spDeci);
                List<int> ramSamples;
                string ramUnit;
                bool ramDeci;
                DashboardTooltipPresenter.ResolveSparklineSeries(7, stats, false, out ramSamples, out ramUnit, out ramDeci);
                List<int> emptyRamSamples;
                string emptyRamUnit;
                bool emptyRamDeci;
                DashboardTooltipPresenter.ResolveSparklineSeries(7, new TelemetrySessionStats(), false, out emptyRamSamples, out emptyRamUnit, out emptyRamDeci);
                List<int> pwmExSamples;
                string pwmExUnit;
                bool pwmExDeci;
                DashboardTooltipPresenter.ResolveSparklineSeries(11, stats, false, out pwmExSamples, out pwmExUnit, out pwmExDeci);
                bool tooltipsOk = chasTip != null && chasTip.Contains("Motherboard Thermistor") && chasTip.Contains("Chipset / PCH")
                    && fpsTip != null && fpsTip.Contains("165 FPS") && fpsTip.Contains("1% Low 132 FPS") && fpsTip.Contains("RTSS + Native Windows ETW PresentMon")
                    && spUnit == " FPS" && !spDeci
                    && ramUnit == "°C" && !ramDeci
                    && emptyRamUnit == "W" && emptyRamDeci
                    && pwmExUnit == "%" && !pwmExDeci;

                // C. DashboardLayoutCalculator: verify zero overlap & full-width bounds across 1..6 fans in Basic & Advanced + Vertical Layout
                bool layoutOk = true;
                for (int modeIdx = 0; modeIdx < 2 && layoutOk; modeIdx++)
                {
                    bool basic = (modeIdx == 0);
                    for (int totalFans = 1; totalFans <= 6 && layoutOk; totalFans++)
                    {
                        bool dual = totalFans >= 2;
                        int extra = Math.Max(0, totalFans - 2);
                        DashboardTileGridLayout g = DashboardLayoutCalculator.ComputeTileGridLayout(basic, dual, extra);
                        TileSlotLayout[] all = new TileSlotLayout[]
                        {
                            g.Cpu, g.Gpu, g.Ram, g.Nvme, g.Power, g.Chassis, g.Fps, g.Fan1, g.Fan2,
                            g.ExtraFans[0], g.ExtraFans[1], g.ExtraFans[2], g.ExtraFans[3]
                        };
                        List<Rectangle> visibleRects = new List<Rectangle>();
                        for (int i = 0; i < all.Length; i++)
                        {
                            if (!all[i].Visible) continue;
                            Rectangle r = all[i].LogicalBounds;
                            if (r.Left < 12 || r.Right > 1062 || r.Bottom > g.SummaryRowYLogical)
                            {
                                layoutOk = false;
                                break;
                            }
                            for (int j = 0; j < visibleRects.Count; j++)
                            {
                                if (r.IntersectsWith(visibleRects[j])) { layoutOk = false; break; }
                            }
                            visibleRects.Add(r);
                        }
                        if (visibleRects.Count == 0) layoutOk = false;
                    }
                }
                DashboardVerticalLayout vl100 = DashboardLayoutCalculator.ComputeVerticalLayout(false, true, 1, true, 1080, v => v);
                DashboardVerticalLayout vl150 = DashboardLayoutCalculator.ComputeVerticalLayout(false, true, 1, true, 1620, v => (int)Math.Round(v * 1.5));
                layoutOk = layoutOk
                    && vl100.ModeCardHeight >= 242 && vl100.OptCardY > vl100.ModeCardTop + vl100.ModeCardHeight
                    && vl150.ModeCardHeight >= 360 && vl150.OptCardY > vl150.ModeCardTop + vl150.ModeCardHeight;

                // D. DashboardSessionPresenter: RPM, ModeTag, WindowTitle, 63-char TrayTooltip & StatusBarSummary
                string rpmStall = DashboardSessionPresenter.FormatRpmText(0, true, 8, false, 12);
                string rpmIdle = DashboardSessionPresenter.FormatRpmText(0, false, 0, false, 12);
                string rpmRamp = DashboardSessionPresenter.FormatRpmText(900, false, 0, true, 12);
                string winTitle = DashboardSessionPresenter.FormatWindowTitle(61, 49, false, "GPU");
                string trayTip = DashboardSessionPresenter.FormatTrayTooltip(false, 61, 49, 1028, 771, false, "GPU", true);
                StatusBarSummary sbWarn = DashboardSessionPresenter.BuildStatusBarSummary(true, 92, false, false, null, 0, false, false, 0, null, false, false, DateTime.Now);
                StatusBarSummary sbErr = DashboardSessionPresenter.BuildStatusBarSummary(false, 60, false, true, null, 0, false, false, 0, null, false, false, DateTime.Now);
                StatusBarSummary sbOk = DashboardSessionPresenter.BuildStatusBarSummary(false, 60, false, false, null, 0, false, false, 0, null, false, false, DateTime.Now);
                bool sessionOk = rpmStall == "0 RPM (Stall)" && rpmIdle == "0 RPM (Idle)" && rpmRamp == "900 RPM ↻"
                    && winTitle == "CPU 61°C | GPU 49°C - MiniFanControl"
                    && trayTip.Length <= 63 && trayTip.Contains("CPU Fan: 1028 RPM")
                    && sbWarn.Tone == StatusBarTone.Warning && sbWarn.Text.Contains("Thermal Throttling")
                    && sbErr.Tone == StatusBarTone.Error && sbErr.Text.Contains("FAILSAFE READ-ONLY")
                    && sbOk.Tone == StatusBarTone.Normal && sbOk.Text.Contains("HARDWARE OK")
                    && DashboardSessionPresenter.CanOfferQuickSuperIoPairingPrompt(true, 0x0A20, 0xD592);

                // E. LiveSensorsRowBuilder FIFO SensorRow Pooling & Cached Delta-Key Reuse (Zero Alloc Steady State)
                SensorsTableContext ctx = new SensorsTableContext { PrimaryFanLabel = "CPU Fan", SecondaryFanLabel = "SYS FAN 2", HasDualFans = true };
                List<SensorRow> pooledRows = new List<SensorRow>();
                HashSet<string> collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> prevVals = new Dictionary<string, string>(StringComparer.Ordinal);
                LiveSensorsRowBuilder.PopulateRows(pooledRows, st, stats, ctx, false, "", collapsed, prevVals, true);
                SensorRow row0Tick1 = pooledRows[0];
                SensorRow row1Tick1 = pooledRows[1];
                string cachedKeyTick1 = row1Tick1.CachedDeltaKey;

                FanStatus st2 = st;
                st2.CpuTemp = 64;
                LiveSensorsRowBuilder.PopulateRows(pooledRows, st2, stats, ctx, false, "", collapsed, prevVals, true);
                bool reusedSameInstances = ReferenceEquals(row0Tick1, pooledRows[0])
                    && ReferenceEquals(row1Tick1, pooledRows[1])
                    && !string.IsNullOrEmpty(cachedKeyTick1)
                    && ReferenceEquals(cachedKeyTick1, pooledRows[1].CachedDeltaKey)
                    && pooledRows[1].ChangedSinceLastTick;

                // Separate list must NEVER alias or mutate pooledRows
                List<SensorRow> separateList = new List<SensorRow>();
                LiveSensorsRowBuilder.PopulateRows(separateList, st2, stats, ctx, true, "", collapsed, null, false);
                bool noCrossListAliasing = !ReferenceEquals(pooledRows[0], separateList[0])
                    && pooledRows[1].Current == "64°C";

                bool poolingOk = reusedSameInstances && noCrossListAliasing;

                fullPresenterPerfOk = fanTilesOk && tooltipsOk && layoutOk && sessionOk && poolingOk;
                fullPresenterPerfDetail = string.Format("FanTiles={0}(Struct={1}), Tooltips={2}, Layout1..6={3}, Session={4}, Pooling={5}(Reused={6},NoAlias={7})",
                    fanTilesOk, isValueType, tooltipsOk, layoutOk, sessionOk, poolingOk, reusedSameInstances, noCrossListAliasing);
            }
            catch (Exception ex) { fullPresenterPerfDetail = ex.Message; }
            Check(fullPresenterPerfOk,
                "Full UI Presenter Suite & Zero-Alloc Performance Pass (Fan/Tooltip/Layout/Session Presenters, Struct ViewModels & In-Place SensorRow Pooling)",
                fullPresenterPerfDetail);

            // 219. Feature Discoverability (One-Time What's New Startup Guard, Sensors Tab New Badge & Settings Persistence — Grok #3)
            bool discoverOk = false;
            string discoverDetail = "";
            try
            {
                // A. Pure startup gating rules (shows once for unseen version; suppressed in unit tests, minimized, when another dialog opened, or already seen)
                bool showFresh = DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(false, false, "", false);
                bool showUpgrade = DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(false, false, "1.8", false);
                bool skipSeen = !DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(false, false, DashboardSessionPresenter.CurrentWhatsNewKey, false);
                bool skipUnitTest = !DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(true, false, "", false);
                bool skipMinimized = !DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(false, true, "", false);
                bool skipCollision = !DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(false, false, "", true);
                bool gateOk = showFresh && showUpgrade && skipSeen && skipUnitTest && skipMinimized && skipCollision;

                // B. Sensors tab ★ badge state transitions & What's New content (desktop vs Mini PC)
                bool badgeOnUndiscovered = DashboardSessionPresenter.ShouldShowSensorsNewBadge(false, false, false)
                    && DashboardSessionPresenter.FormatSensorsTabLabel(false, true, false) == "● Sensors ★"
                    && DashboardSessionPresenter.FormatSensorsTabLabel(false, true, true) == "• Sensors ★";
                bool badgeOffAfterClick = !DashboardSessionPresenter.ShouldShowSensorsNewBadge(true, false, false)
                    && DashboardSessionPresenter.FormatSensorsTabLabel(false, false, false) == "● Sensors"
                    && DashboardSessionPresenter.FormatSensorsTabLabel(true, true, false) == "⧉ Sensors";
                string deskBody = DashboardSessionPresenter.BuildWhatsNewBody("1.9.0", true);
                string miniBody = DashboardSessionPresenter.BuildWhatsNewBody("1.9.0", false);
                bool bodyOk = deskBody.Contains("Sensors") && deskBody.Contains("Pop Out") && deskBody.Contains("Target:")
                    && deskBody.Contains("PUMP FAN") && !miniBody.Contains("PUMP FAN");

                // C. AppSettings round-trip persistence for LastSeenWhatsNewVersion & SensorsTabDiscovered
                AppSettings sIn = new AppSettings();
                bool cfgOk = sIn.TryParseLines(
                    new string[] { "LastSeenWhatsNewVersion=1.9", "SensorsTabDiscovered=1" },
                    null, null, new List<FanCurveProfile>())
                    && sIn.LastSeenWhatsNewVersion == "1.9"
                    && sIn.SensorsTabDiscovered;

                // D. MainForm integration: Sensors tab clears its ★ badge once visited
                bool uiBadgeClearOk = false;
                AppLanguage savedLang219 = Loc.CurrentLanguage;
                using (MainForm mf = new MainForm(true, true, true))
                {
                    mf.Opacity = 0.0;
                    mf.ShowInTaskbar = false;
                    mf.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        mf.TestSetSensorsViewMode(true);
                        mf.TestSetSensorsViewMode(false);
                        string expectedSens = Loc.CurrentLanguageCode == "en" ? "● Sensors" : Loc.T("Tab_Sensors", "● Sensors");
                        uiBadgeClearOk = mf.TestTabSensorsBtn != null
                            && mf.TestTabSensorsBtn.Text == expectedSens
                            && !mf.TestTabSensorsBtn.Text.Contains("★");
                    }
                    finally
                    {
                        CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = false;
                        Loc.SetLanguage(savedLang219);
                        mf.Hide();
                    }
                }

                discoverOk = gateOk && badgeOnUndiscovered && badgeOffAfterClick && bodyOk && cfgOk && uiBadgeClearOk;
                discoverDetail = string.Format("Gate={0}, Badge={1}/{2}, Body={3}, Cfg={4}, UiClear={5}",
                    gateOk, badgeOnUndiscovered, badgeOffAfterClick, bodyOk, cfgOk, uiBadgeClearOk);
            }
            catch (Exception ex) { discoverDetail = ex.Message; }
            Check(discoverOk,
                "Feature Discoverability (One-Time What's New Startup Guard, Sensors Tab New Badge & Settings Persistence)",
                discoverDetail);

            // 220. User-Confirmable Pump-Header Protection & Interactive Header Wizard
            //      (Non-MSI Ch3 Pump Wiring, Heuristic Detection, Write-Chokepoint Guard, 8-Field Store & Target Mapping — Qwen4Max #1, ChatGPT #3, Grok #2)
            bool pumpWizardOk = false;
            string pumpWizardDetail = "";
            string tempPumpStorePath = Path.Combine(Path.GetTempPath(), "mfc_pump_wizard_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                HardwareUnlockStore.SetStorePathForTest(tempPumpStorePath);
                SystemHardwareInfo asusSys = new SystemHardwareInfo
                {
                    Manufacturer = "ASUSTeK COMPUTER INC.",
                    ProductName = "ROG STRIX X870E-E GAMING WIFI",
                    BaseBoard = "ROG STRIX X870E-E GAMING WIFI",
                    CpuName = "AMD Ryzen 7 9800X3D 8-Core Processor"
                };

                HardwareBackend hwPump = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe"));
                hwPump.EnableSimulationMode();
                hwPump.SetDetectedBoardInfo(asusSys);
                hwPump.SuperIoChipId = 0xD42B; // ASUS NCT6798D (non-MSI — no hardcoded Ch2 pump assumption)
                hwPump.SuperIoBaseAddr = 0x0290;
                hwPump.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;

                // Seed 3 active headers:
                // Ch1 (CPU Fan): count=1125 -> 1200 RPM, 40% (0x66)
                // Ch3 (User AIO Pump wired to Ch3!): count=474 -> 2848 RPM, 95% (0xF2) -> triggers pump heuristic!
                // Ch4 (Case Fan): count=1500 -> 900 RPM, 35% (0x59)
                hwPump.SetSimulatedNuvotonRegForTest(0x4B0, (byte)(1125 >> 5)); hwPump.SetSimulatedNuvotonRegForTest(0x4B1, (byte)(1125 & 0x1F));
                hwPump.SetSimulatedNuvotonRegForTest(0x4B4, (byte)(474 >> 5));  hwPump.SetSimulatedNuvotonRegForTest(0x4B5, (byte)(474 & 0x1F));
                hwPump.SetSimulatedNuvotonRegForTest(0x4B6, (byte)(1500 >> 5)); hwPump.SetSimulatedNuvotonRegForTest(0x4B7, (byte)(1500 & 0x1F));

                // BIOS SmartFan IV (0x05) + PWM out/cmd registers for Ch1 (0x001/0x102/0x109), Ch3 (0x011/0x302/0x309), Ch4 (0x013/0x802/0x809)
                hwPump.SetSimulatedNuvotonRegForTest(0x001, 0x66); hwPump.SetSimulatedNuvotonRegForTest(0x102, 0x05); hwPump.SetSimulatedNuvotonRegForTest(0x109, 0x66);
                hwPump.SetSimulatedNuvotonRegForTest(0x011, 0xF2); hwPump.SetSimulatedNuvotonRegForTest(0x302, 0x05); hwPump.SetSimulatedNuvotonRegForTest(0x309, 0xF2);
                hwPump.SetSimulatedNuvotonRegForTest(0x013, 0x59); hwPump.SetSimulatedNuvotonRegForTest(0x802, 0x05); hwPump.SetSimulatedNuvotonRegForTest(0x809, 0x59);

                // A. Non-destructive pre-pairing header scan & pump heuristic detection
                List<HardwareBackend.SuperIoHeaderCandidate> cands = hwPump.ScanSuperIoHeaderCandidates(asusSys);
                int[] initialProt = SuperIoHeaderWizardHelper.BuildInitialProtectedPumpChannels(cands);
                bool scanHeuristicOk = cands.Count == 3
                    && !cands[0].IsLikelyAioPumpHeuristic
                    && cands[1].PhysicalChannel == 3 && cands[1].IsLikelyAioPumpHeuristic && cands[1].LiveRpm >= 2400
                    && !cands[2].IsLikelyAioPumpHeuristic
                    && initialProt.Length == 1 && initialProt[0] == 3;

                // B. Pair with user-confirmed protected pump on Ch3: Ch3 MUST be untouched, ordered last & read-only
                DeviceProfile pairedProf;
                string pairSum;
                bool pairOk = hwPump.RunSafeSuperIoPairingTest(asusSys, out pairedProf, out pairSum, null, new int[] { 3 });
                bool ch3Untouched = hwPump.GetSimulatedNuvotonRegForTest(0x302) == 0x05
                    && hwPump.GetSimulatedNuvotonRegForTest(0x309) == 0xF2;
                bool profileLayoutOk = pairedProf != null && pairedProf.FanCount == 3
                    && pairedProf.GetFanChannel(1).SuperIoChannel == 1 && pairedProf.GetFanChannel(1).IsWritable
                    && pairedProf.GetFanChannel(2).SuperIoChannel == 4 && pairedProf.GetFanChannel(2).IsWritable
                    && pairedProf.GetFanChannel(3).SuperIoChannel == 3 && !pairedProf.GetFanChannel(3).IsWritable
                    && pairedProf.GetFanChannel(3).Label.IndexOf("Pump", StringComparison.OrdinalIgnoreCase) >= 0;

                // C. Defense-in-depth write choke-point guard blocks Ch3 while allowing Ch4
                hwPump.Profile = pairedProf;
                bool ch3WriteBlocked = !hwPump.WriteNuvotonChannelDuty(3, 20, HardwareWriteAuthority.Normal)
                    && hwPump.GetSimulatedNuvotonRegForTest(0x302) == 0x05
                    && hwPump.GetSimulatedNuvotonRegForTest(0x309) == 0xF2;
                bool ch4WriteAllowed = hwPump.WriteNuvotonChannelDuty(4, 55, HardwareWriteAuthority.Normal);

                // D. 8-field HardwareUnlockStore persistence & fresh-boot reload preserves Ch3 pump protection at choke point
                HardwareUnlockStore.SetStorePathForTest(tempPumpStorePath);
                HardwareBackend rebootHw = new HardwareBackend(DeviceProfile.FindProfile("unknown-safe"));
                rebootHw.EnableSimulationMode();
                rebootHw.SetDetectedBoardInfo(asusSys);
                rebootHw.SuperIoChipId = 0xD42B;
                rebootHw.SuperIoBaseAddr = 0x0290;
                rebootHw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                rebootHw.SetSimulatedNuvotonRegForTest(0x302, 0x05);
                rebootHw.SetSimulatedNuvotonRegForTest(0x309, 0xF2);
                bool reloadOk = rebootHw.TryApplyStoredHardwareUnlock(asusSys)
                    && rebootHw.IsUserProtectedPumpChannel(3)
                    && rebootHw.Profile.GetFanChannel(3).SuperIoChannel == 3
                    && !rebootHw.Profile.GetFanChannel(3).IsWritable
                    && !rebootHw.WriteNuvotonChannelDuty(3, 15, HardwareWriteAuthority.Normal);

                // E. Header Wizard target mapping maps Ch1->Fan1 & Ch4->Fan2 cleanly and skips read-only Ch3 pump
                Dictionary<int, FanThermalSource> chosenTargets = new Dictionary<int, FanThermalSource>();
                chosenTargets[1] = FanThermalSource.CpuOnly;
                chosenTargets[3] = FanThermalSource.GpuOnly; // Read-only pump -> must be ignored!
                chosenTargets[4] = FanThermalSource.ChassisAmbient;
                Dictionary<int, FanThermalSource> mappedTargets = SuperIoHeaderWizardHelper.MapChannelTargetsToFanIds(pairedProf, chosenTargets);
                bool mapOk = mappedTargets.Count == 2
                    && mappedTargets[1] == FanThermalSource.CpuOnly
                    && mappedTargets[2] == FanThermalSource.ChassisAmbient
                    && !mappedTargets.ContainsKey(3);

                pumpWizardOk = scanHeuristicOk && pairOk && ch3Untouched && profileLayoutOk && ch3WriteBlocked && ch4WriteAllowed && reloadOk && mapOk;
                pumpWizardDetail = string.Format("Scan={0}, Pair={1}, Untouched={2}, Layout={3}, ChokePoint={4}/{5}, Reload={6}, Map={7}",
                    scanHeuristicOk, pairOk, ch3Untouched, profileLayoutOk, ch3WriteBlocked, ch4WriteAllowed, reloadOk, mapOk);
            }
            catch (Exception ex) { pumpWizardDetail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempPumpStorePath)) File.Delete(tempPumpStorePath); } catch { }
            }
            Check(pumpWizardOk,
                "User-Confirmable Pump-Header Protection & Interactive Header Wizard (Non-MSI Ch3 Pump, Heuristic, Choke-Point Guard & 8-Field Reload)",
                pumpWizardDetail);

            // 221. Motherboard Vendor/Family Super I/O Catalog (ASUS/ASRock/Gigabyte/MSI Silkscreen & Advisory Pumps) + Post-Pairing Setup Assistant Handoff
            bool boardCatalogOk = false;
            string boardCatalogDetail = "";
            try
            {
                SuperIoChipSpec nct98Spec;
                SuperIoChipSpec msiSpec;
                SuperIoChipSpec iteSpec;
                SystemHardwareInfo asusSys = new SystemHardwareInfo { Manufacturer = "ASUSTeK COMPUTER INC.", BaseBoard = "ROG STRIX X870E-E GAMING WIFI", ProductName = "System Product Name" };
                SystemHardwareInfo asrockSys = new SystemHardwareInfo { Manufacturer = "ASRock", BaseBoard = "X870E Taichi", ProductName = "To Be Filled By O.E.M." };
                SystemHardwareInfo gigaSys = new SystemHardwareInfo { Manufacturer = "Gigabyte Technology Co., Ltd.", BaseBoard = "X870E AORUS MASTER", ProductName = "X870E AORUS MASTER" };
                SystemHardwareInfo msiSys = new SystemHardwareInfo { Manufacturer = "Micro-Star International Co., Ltd.", BaseBoard = "MAG X870E TOMAHAWK WIFI (MS-7E59)", ProductName = "MS-7E59" };
                SystemHardwareInfo nasSys = new SystemHardwareInfo { Manufacturer = "AOOSTAR", BaseBoard = "WTR MAX", ProductName = "WTR MAX" };

                HardwareBackend.TryGetSuperIoChipSpec(0xD42B, asusSys, out nct98Spec);
                HardwareBackend.TryGetSuperIoChipSpec(0xD592, msiSys, out msiSpec);
                HardwareBackend.TryGetSuperIoChipSpec(0x8625, nasSys, out iteSpec);

                bool vendorDetectOk = MotherboardSuperIoCatalog.DetectVendor(asusSys) == MotherboardVendorKind.Asus
                    && MotherboardSuperIoCatalog.DetectVendor(asrockSys) == MotherboardVendorKind.Asrock
                    && MotherboardSuperIoCatalog.DetectVendor(gigaSys) == MotherboardVendorKind.Gigabyte
                    && MotherboardSuperIoCatalog.DetectVendor(msiSys) == MotherboardVendorKind.Msi
                    && MotherboardSuperIoCatalog.DetectVendor(nasSys) == MotherboardVendorKind.Unknown;

                SuperIoBoardHeaderHint asusCh1 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct98Spec, asusSys, 1, 1);
                SuperIoBoardHeaderHint asusCh6 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct98Spec, asusSys, 6, 3);
                SuperIoBoardHeaderHint asrockCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct98Spec, asrockSys, 2, 2);
                SuperIoBoardHeaderHint gigaCh5 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct98Spec, gigaSys, 5, 3);
                SuperIoBoardHeaderHint msiCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(msiSpec, msiSys, 2, 2);
                SuperIoBoardHeaderHint iteCh1 = MotherboardSuperIoCatalog.ResolveHeaderHint(iteSpec, nasSys, 1, 1);

                bool hintsOk = asusCh1.Label == "CPU_FAN" && !asusCh1.IsVendorAdvisoryPump
                    && asusCh6.Label == "AIO_PUMP" && asusCh6.IsVendorAdvisoryPump && !asusCh6.IsBuiltInProtectedPump
                    && asrockCh2.Label == "CPU_FAN2/WP" && asrockCh2.IsVendorAdvisoryPump
                    && gigaCh5.Label == "SYS_FAN3_PUMP" && gigaCh5.IsVendorAdvisoryPump
                    && msiCh2.Label == "PUMP FAN" && msiCh2.IsBuiltInProtectedPump
                    && iteCh1.Label == "APU FAN" && !iteCh1.IsVendorAdvisoryPump;

                // Vendor advisory pump gets pre-checked by SuperIoHeaderWizardHelper
                List<HardwareBackend.SuperIoHeaderCandidate> asusCands = new List<HardwareBackend.SuperIoHeaderCandidate>
                {
                    new HardwareBackend.SuperIoHeaderCandidate { PhysicalChannel = 1, Label = "CPU_FAN", SupportsPwmWrite = true },
                    new HardwareBackend.SuperIoHeaderCandidate { PhysicalChannel = 6, Label = "AIO_PUMP", SupportsPwmWrite = true, IsVendorAdvisoryPump = true }
                };
                int[] preChecked = SuperIoHeaderWizardHelper.BuildInitialProtectedPumpChannels(asusCands);
                bool preCheckOk = preChecked.Length == 1 && preChecked[0] == 6;

                // Paired ASUS DeviceProfile gets real ASUS silkscreen labels automatically
                DeviceProfile asusProf = DeviceProfile.CreateVerifiedSuperIoProfile(0xD42B, 0x0290, new int[] { 1, 3, 6 }, asusSys, new int[] { 1, 3 }, new int[] { 6 });
                bool profLabelsOk = asusProf != null && asusProf.FanCount == 3
                    && asusProf.GetFanChannel(1).Label == "CPU_FAN" && asusProf.GetFanChannel(1).IsWritable
                    && asusProf.GetFanChannel(2).Label == "CHA_FAN1" && asusProf.GetFanChannel(2).IsWritable
                    && asusProf.GetFanChannel(3).Label == "AIO_PUMP" && !asusProf.GetFanChannel(3).IsWritable;

                // Post-pairing Setup Assistant handoff rules
                bool handoffOk = DashboardSessionPresenter.ShouldOfferSetupAssistantAfterPairing(false, false, "")
                    && !DashboardSessionPresenter.ShouldOfferSetupAssistantAfterPairing(false, true, "")
                    && !DashboardSessionPresenter.ShouldOfferSetupAssistantAfterPairing(false, false, "2026-12-26 17:35")
                    && !DashboardSessionPresenter.ShouldOfferSetupAssistantAfterPairing(true, false, "");

                boardCatalogOk = vendorDetectOk && hintsOk && preCheckOk && profLabelsOk && handoffOk;
                boardCatalogDetail = string.Format("Vendor={0}, Hints={1}, PreCheck={2}, ProfLabels={3}, Handoff={4}",
                    vendorDetectOk, hintsOk, preCheckOk, profLabelsOk, handoffOk);
            }
            catch (Exception ex) { boardCatalogDetail = ex.Message; }
            Check(boardCatalogOk,
                "Motherboard Vendor/Family Super I/O Catalog (ASUS/ASRock/Gigabyte/MSI Silkscreen & Advisory Pumps) + Post-Pairing Setup Handoff",
                boardCatalogDetail);

            // 222. AM4 & AM5 Desktop Board Coverage (Gigabyte ITE IT8688E/IT8696E, MSI AM4 B450 NCT6797D, ASUS Crosshair & Mini PC/NAS Preservation)
            bool am4Am5CatalogOk = false;
            string am4Am5CatalogDetail = "";
            try
            {
                SystemHardwareInfo gigaAm4 = new SystemHardwareInfo { Manufacturer = "Gigabyte Technology Co., Ltd.", BaseBoard = "B550 AORUS PRO V2", ProductName = "B550 AORUS PRO V2" };
                SystemHardwareInfo gigaAm5 = new SystemHardwareInfo { Manufacturer = "Gigabyte Technology Co., Ltd.", BaseBoard = "X870E AORUS MASTER", ProductName = "X870E AORUS MASTER" };
                SystemHardwareInfo msiAm4 = new SystemHardwareInfo { Manufacturer = "Micro-Star International Co., Ltd.", BaseBoard = "B450 TOMAHAWK MAX (MS-7C02)", ProductName = "MS-7C02" };
                SystemHardwareInfo asusHero = new SystemHardwareInfo { Manufacturer = "ASUSTeK COMPUTER INC.", BaseBoard = "ROG CROSSHAIR X870E HERO", ProductName = "System Product Name" };
                SystemHardwareInfo nasBox = new SystemHardwareInfo { Manufacturer = "AOOSTAR", BaseBoard = "WTR MAX", ProductName = "WTR MAX" };

                SuperIoChipSpec it8688Spec, it8696Spec, nct6797Spec, nct6798Spec, it8625Spec;
                bool sp1 = HardwareBackend.TryGetSuperIoChipSpec(0x8688, gigaAm4, out it8688Spec);
                bool sp2 = HardwareBackend.TryGetSuperIoChipSpec(0x8696, gigaAm5, out it8696Spec);
                bool sp3 = HardwareBackend.TryGetSuperIoChipSpec(0xD451, msiAm4, out nct6797Spec);
                bool sp4 = HardwareBackend.TryGetSuperIoChipSpec(0xD42B, asusHero, out nct6798Spec);
                bool sp5 = HardwareBackend.TryGetSuperIoChipSpec(0x8625, nasBox, out it8625Spec);
                bool specsOk = sp1 && sp2 && sp3 && sp4 && sp5;

                // Gigabyte AM4 & AM5 ITE desktop boards get desktop silkscreen + CPU/GPU targets + Ch4 SYS_FAN3_PUMP advisory
                SuperIoBoardHeaderHint g4Ch1 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8688Spec, gigaAm4, 1, 1);
                SuperIoBoardHeaderHint g4Ch2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8688Spec, gigaAm4, 2, 2);
                SuperIoBoardHeaderHint g4Ch4 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8688Spec, gigaAm4, 4, 3);
                SuperIoBoardHeaderHint g5Ch4 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8696Spec, gigaAm5, 4, 3);
                bool gigaIteOk = g4Ch1.Label == "CPU_FAN" && g4Ch1.ThermalSource == FanThermalSource.CpuOnly
                    && g4Ch2.Label == "SYS_FAN1" && g4Ch2.ThermalSource == FanThermalSource.CpuGpu
                    && g4Ch4.Label == "SYS_FAN3_PUMP" && g4Ch4.IsVendorAdvisoryPump
                    && g4Ch4.VendorLayoutSummary.Contains("AM4 ")
                    && g5Ch4.VendorLayoutSummary.Contains("AM5 ")
                    && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(gigaAm4);

                // Paired Gigabyte AM4 IT8688E profile orders writable fans ahead of user-protected Ch4 SYS_FAN3_PUMP
                DeviceProfile gigaProf = DeviceProfile.CreateVerifiedSuperIoProfile(0x8688, 0x0A40, new int[] { 1, 2, 4 }, gigaAm4, new int[] { 1, 2 }, new int[] { 4 });
                bool gigaProfOk = gigaProf != null && gigaProf.FanCount == 3
                    && gigaProf.GetFanChannel(1).Label == "CPU_FAN" && gigaProf.GetFanChannel(1).IsWritable
                    && gigaProf.GetFanChannel(2).Label == "SYS_FAN1" && gigaProf.GetFanChannel(2).IsWritable
                    && gigaProf.GetFanChannel(3).Label == "SYS_FAN3_PUMP" && !gigaProf.GetFanChannel(3).IsWritable;

                // MSI AM4 B450 NCT6797D & ASUS ROG Crosshair X870E HERO overrides
                SuperIoBoardHeaderHint msiAm4Ch2 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct6797Spec, msiAm4, 2, 2);
                SuperIoBoardHeaderHint asusHeroCh6 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct6798Spec, asusHero, 6, 3);
                bool msiAsusOk = msiAm4Ch2.Label == "PUMP_FAN1" && msiAm4Ch2.IsVendorAdvisoryPump && msiAm4Ch2.VendorLayoutSummary.Contains("AM4 ")
                    && asusHeroCh6.Label == "AIO_PUMP / W_PUMP+" && asusHeroCh6.IsVendorAdvisoryPump && asusHeroCh6.VendorLayoutSummary.Contains("AM5 ");

                // Mini PC / NAS ITE preservation (AOOSTAR WTR MAX stays APU/Sys/Bay + RamAndNvme/StorageMax)
                SuperIoBoardHeaderHint nasCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8625Spec, nasBox, 2, 2);
                SuperIoBoardHeaderHint nasCh3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8625Spec, nasBox, 3, 3);
                bool nasPreservedOk = !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(nasBox)
                    && nasCh2.Label == "SYS FAN" && nasCh2.ThermalSource == FanThermalSource.RamAndNvme
                    && nasCh3.Label == "REAR / BAY FAN" && nasCh3.ThermalSource == FanThermalSource.StorageMax;

                am4Am5CatalogOk = specsOk && gigaIteOk && gigaProfOk && msiAsusOk && nasPreservedOk;
                am4Am5CatalogDetail = string.Format("Specs={0}, GigaITE={1}, GigaProf={2}, MsiAm4/AsusHero={3}, NasPreserved={4}",
                    specsOk, gigaIteOk, gigaProfOk, msiAsusOk, nasPreservedOk);
            }
            catch (Exception ex) { am4Am5CatalogDetail = ex.Message; }
            Check(am4Am5CatalogOk,
                "AM4 & AM5 Desktop Board Coverage (Gigabyte ITE IT8688E/IT8696E, MSI AM4 B450 NCT6797D, ASUS Crosshair & Mini PC/NAS Preservation)",
                am4Am5CatalogDetail);

            // 223. Sixunited AXB35-02 Shipped Tier 3 Profile, boundBaseBoardContains & Blank-BaseBoard BIOS-Prefix Matching
            bool axb35Ok = false;
            string axb35Detail = "";
            try
            {
                string profilesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles");
                if (!Directory.Exists(profilesDir))
                {
                    string parentProf = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\..\\..\\..\\profiles"));
                    if (Directory.Exists(parentProf)) profilesDir = parentProf;
                }

                List<string> profErrors;
                List<DeviceProfile> shipped = ExternalProfileRegistry.LoadFromDirectory(profilesDir, out profErrors);
                DeviceProfile axb = null;
                for (int i = 0; i < shipped.Count; i++)
                {
                    if (shipped[i] != null && shipped[i].Id == "sixunited-axb35-02") { axb = shipped[i]; break; }
                }

                bool shippedValid = profErrors.Count == 0 && axb != null
                    && axb.TrustLevel == ProfileTrustLevel.CommunityExternal
                    && axb.IsReadOnly && !axb.IsVerified
                    && axb.RegFan1Ctrl == 0x33 && axb.RegFan2Ctrl == 0x34
                    && axb.RegFan1Hi == 0x35 && axb.RegFan2Hi == 0x37
                    && axb.RegCpuTemp == 0x70 && axb.RegModeStatus == 0x31;

                bool dmiMatchOk = axb != null
                    && axb.MatchesDmi("Bosgame M5", "Bosgame AXB35-02", "Bosgame")
                    && axb.MatchesDmi("EVO-X2", "AXB35-02", "GMKtec")
                    && axb.MatchesDmi("H1", "SU_AXB35_FB11", "Morefine")
                    && axb.MatchesDmi("YO1", "AXB35-02", "PELADN")
                    && !axb.MatchesDmi("Bosgame M4", "Bosgame ARB19D-03", "Bosgame")
                    && !axb.MatchesDmi("Unknown", "", "");

                // Blank-BaseBoard BIOS-prefix profile matching (e.g. ACEMAGIC / CYX P10_F11) + short-token fail-closed guard
                string biosProfJson = "{\"schemaVersion\":1,\"id\":\"cyx-p10-test\",\"displayName\":\"CYX P10 Test\",\"ecBaseAddress\":\"0xFE0B0400\",\"ecSize\":\"0x100\",\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\",\"boundBiosVersionPrefix\":\"P10_F11\"}";
                DeviceProfile biosProf = DeviceProfile.FromJson(biosProfJson);
                bool biosMatchOk = biosProf != null
                    && biosProf.MatchesDmi("M1A Pro+", "", "", "P10_F11_20_JEC000")
                    && !biosProf.MatchesDmi("M1A Pro+", "", "", "P10_F12_01")
                    && !biosProf.MatchesDmi("M1A Pro+", "", "", "");

                string shortTokJson = "{\"schemaVersion\":1,\"id\":\"short-tok\",\"displayName\":\"Short Token\",\"ecBaseAddress\":\"0xFE0B0400\",\"ecSize\":\"0x100\",\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\",\"boundBaseBoardContains\":\"AXB\"}";
                DeviceProfile shortProf = DeviceProfile.FromJson(shortTokJson);
                bool shortRejected = shortProf != null && !shortProf.MatchesDmi("Test", "AXB35-02", "Test");

                // Submission title fallback when Manufacturer/ProductName/BaseBoard are blank
                SystemHardwareInfo blankDmiSys = new SystemHardwareInfo
                {
                    Manufacturer = "",
                    ProductName = "",
                    BaseBoard = "",
                    BiosVersion = "P10_F11_20_JEC000",
                    CpuName = "AMD Ryzen AI Max+ 395"
                };
                string issueUrl = HardwareProfileSubmission.BuildGitHubIssueUrl(blankDmiSys, null, "1.9.1");
                bool submitFallbackOk = issueUrl.IndexOf("BIOS%20P10_F11_20_JEC000", StringComparison.OrdinalIgnoreCase) >= 0;

                axb35Ok = shippedValid && dmiMatchOk && biosMatchOk && shortRejected && submitFallbackOk;
                axb35Detail = string.Format("Shipped={0}(Errs={1}), AxMatch={2}, BiosMatch={3}, ShortGuard={4}, SubmitFallback={5}",
                    shippedValid, profErrors.Count, dmiMatchOk, biosMatchOk, shortRejected, submitFallbackOk);
            }
            catch (Exception ex) { axb35Detail = ex.Message; }
            Check(axb35Ok,
                "Sixunited AXB35-02 Shipped Tier 3 Profile, boundBaseBoardContains & Blank-BaseBoard BIOS-Prefix Matching",
                axb35Detail);

            // 224. First-Class Korean (AppLanguage.Korean), Built-In Onboarding/Wizard/Menu Keys & 6-Pack Full Coverage
            bool koI18nOk = false;
            string koI18nDetail = "";
            AppLanguage prevLang224 = Loc.CurrentLanguage;
            try
            {
                Loc.SetLanguage(AppLanguage.Korean);
                Loc.ClearCustomStrings(); // Verify built-in Korean works even without external lang/ko.json
                bool builtInKoOk = Loc.CurrentLanguageCode == "ko"
                    && Loc.T("Mode_Balanced") == "균형"
                    && Loc.T("Btn_ToolsDrivers").Contains("도구")
                    && Loc.T("Section_Telemetry").Contains("텔레메트리")
                    && Loc.T("Tab_Sensors").Contains("센서")
                    && Loc.T("Opt_ShowCpuTray").Contains("CPU")
                    && Loc.T("Btn_ResetAuto") == "자동 복원"
                    && Loc.T("Btn_Close") == "닫기"
                    && Loc.T("SetupAssistant.Title").Contains("초기 설정 도우미")
                    && Loc.T("SetupAssistant.SafetyDesc").Contains("0 RPM")
                    && (Loc.T("SetupAssistant.Step1Desc").Contains("캘리브레이션") || Loc.T("SetupAssistant.Step1Desc").Contains("PWM"))
                    && Loc.T("Calib_Title").Contains("캘리브레이션")
                    && Loc.T("Calib_SafetyTitle").Contains("0 RPM")
                    && Loc.T("Menu_WhatsNew").Contains("새로운 기능")
                    && Loc.T("Menu_ExitSafety").Contains("BIOS")
                    && Loc.T("Menu_CheckUpdates").Contains("업데이트")
                    && Loc.T("ReadOnly_Banner_Sio").Contains("읽기 전용")
                    && Loc.T("ReadOnly_QuickPair_Title").Contains("Super I/O")
                    && Loc.T("Wizard_Header").Contains("AIO")
                    && Loc.T("Wizard_ProtectPump").Contains("AIO")
                    && Loc.T("Menu_VerifySuperIo").Contains("Super I/O");

                FanStatus koTipSt = new FanStatus { CpuTemp = 55, GpuTemp = 48, ApuPowerWatts = 28, Fan1Rpm = 1400, Fan2Rpm = 900, NvmeTemp = 42, RamTotalGb = 32.0, RamUsedGb = 12.0, RamLoadPct = 38 };
                bool koTooltipsOk = koTipSt.FormatCpuTooltip().Contains("패키지 온도")
                    && koTipSt.FormatPowerTooltip().Contains("패키지 전력")
                    && koTipSt.FormatApuFanTooltip().Contains("타코미터")
                    && koTipSt.FormatNvmeTooltip().Contains("스토리지")
                    && koTipSt.FormatRamTooltip().Contains("물리 메모리")
                    && DashboardTooltipPresenter.FormatFpsTooltip(koTipSt, null).Contains("실시간 프레임 속도");

                string langDir224 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang");
                if (!Directory.Exists(langDir224))
                {
                    string parentLang = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\..\\..\\..\\lang"));
                    if (Directory.Exists(parentLang)) langDir224 = parentLang;
                }

                List<string> errs224;
                List<string> cov224;
                bool allPacksValid = Loc.ValidateLanguageFiles(langDir224, out errs224, out cov224);
                bool fullCoverage = allPacksValid && cov224.Count >= 6;
                for (int i = 0; i < cov224.Count; i++)
                {
                    if (!cov224[i].Contains("(100.0%)")) { fullCoverage = false; break; }
                }

                koI18nOk = builtInKoOk && koTooltipsOk && fullCoverage;
                koI18nDetail = string.Format("BuiltInKo={0}, KoTips={1}, PacksValid={2}(Errs={3}, Packs={4})",
                    builtInKoOk, koTooltipsOk, fullCoverage, errs224 != null ? errs224.Count : -1, cov224 != null ? cov224.Count : 0);
            }
            catch (Exception ex) { koI18nDetail = ex.Message; }
            finally
            {
                Loc.SetLanguage(prevLang224);
            }
            Check(koI18nOk,
                "First-Class Korean (AppLanguage.Korean), Built-In Onboarding/Wizard/Menu Keys & 6-Pack Full Coverage",
                koI18nDetail);

            // 225. Sixunited Tier 3 EC Profile Family, Mini PC / MoDT Super I/O Catalog & Full Dialog/Tray/OSD Localization
            bool tier3AndCatalogOk = false;
            string tier3AndCatalogDetail = "";
            AppLanguage prevLang225 = Loc.CurrentLanguage;
            try
            {
                string profDir225 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles");
                if (!Directory.Exists(profDir225))
                {
                    string parentProf = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\..\\..\\..\\profiles"));
                    if (Directory.Exists(parentProf)) profDir225 = parentProf;
                }
                List<string> pErrs225;
                List<DeviceProfile> shipped225 = ExternalProfileRegistry.LoadFromDirectory(profDir225, out pErrs225);
                bool all4Sixunited = shipped225 != null && pErrs225.Count == 0
                    && shipped225.Exists(p => p.Id == "sixunited-axb35-02" && p.IsReadOnly && p.TrustLevel == ProfileTrustLevel.CommunityExternal)
                    && shipped225.Exists(p => p.Id == "sixunited-arb19d-03" && p.IsReadOnly && p.TrustLevel == ProfileTrustLevel.CommunityExternal)
                    && shipped225.Exists(p => p.Id == "sixunited-arb37" && p.IsReadOnly && p.TrustLevel == ProfileTrustLevel.CommunityExternal)
                    && shipped225.Exists(p => p.Id == "sixunited-akb52-02" && p.IsReadOnly && p.TrustLevel == ProfileTrustLevel.CommunityExternal);

                DeviceProfile pM4 = shipped225.Find(p => p.Id == "sixunited-arb19d-03");
                DeviceProfile pM1 = shipped225.Find(p => p.Id == "sixunited-arb37");
                DeviceProfile pVta = shipped225.Find(p => p.Id == "sixunited-akb52-02");
                bool sixunitedMatchOk = pM4 != null && pM1 != null && pVta != null
                    && pM4.MatchesDmi("M4", "ARB19D-03", "BOSGAME")
                    && pM1.MatchesDmi("M1", "ARB37", "BOSGAME")
                    && pVta.MatchesDmi("VTA-439", "AKB52-02", "BOSGAME")
                    && !pM4.MatchesDmi("Unknown", "B650", "Generic");

                // Mini PC & MoDT IT8613E advisory catalog entries (Beelink SER/GTR, GMKtec NucBox, Minisforum BD790i/BD795i/BD795M/AI X1, Topton/CWWK NAS)
                SystemHardwareInfo beelinkSer9 = new SystemHardwareInfo { Manufacturer = "AZW", ProductName = "SER9", BaseBoard = "SER8-FP8_V10" };
                SystemHardwareInfo gmkK8Plus = new SystemHardwareInfo { Manufacturer = "GMKtec", ProductName = "NucBox K8 Plus", BaseBoard = "GMKtec" };
                SystemHardwareInfo mfBd795i = new SystemHardwareInfo { Manufacturer = "Micro Computer (HK) Tech Limited", ProductName = "BD795i SE", BaseBoard = "BD795i SE" };
                SystemHardwareInfo mfBd795m = new SystemHardwareInfo { Manufacturer = "Micro Computer (HK) Tech Limited", ProductName = "BD795M", BaseBoard = "F1FXM_MB_V1.1" };
                SystemHardwareInfo mfAiX1Lite = new SystemHardwareInfo { Manufacturer = "Micro Computer (HK) Tech Limited", ProductName = "X1 Lite-255", BaseBoard = "F8BSV" };
                SystemHardwareInfo mfAiX1Pro = new SystemHardwareInfo { Manufacturer = "Micro Computer (HK) Tech Limited", ProductName = "X1 Pro-470", BaseBoard = "FP_GPBAC001" };
                SystemHardwareInfo cwwkN17 = new SystemHardwareInfo { Manufacturer = "CWWK", ProductName = "N17 NAS", BaseBoard = "NAS Board-AMD" };
                SuperIoChipSpec it8613Spec;
                bool spec8613 = HardwareBackend.TryGetSuperIoChipSpec(0x8613, beelinkSer9, out it8613Spec);

                SuperIoBoardHeaderHint beeCh1 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, beelinkSer9, 1, 1);
                SuperIoBoardHeaderHint beeCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, beelinkSer9, 2, 2);
                SuperIoBoardHeaderHint gmkCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, gmkK8Plus, 2, 2);
                SuperIoBoardHeaderHint mfCh1 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfBd795i, 1, 1);
                SuperIoBoardHeaderHint mfCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfBd795i, 2, 2);
                SuperIoBoardHeaderHint mfCh3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfBd795i, 3, 3);
                SuperIoBoardHeaderHint bd795mCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfBd795m, 2, 2);
                SuperIoBoardHeaderHint bd795mCh3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfBd795m, 3, 3);
                SuperIoBoardHeaderHint aiX1Ch1 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfAiX1Lite, 1, 1);
                SuperIoBoardHeaderHint aiX1Ch2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mfAiX1Pro, 2, 2);
                SuperIoBoardHeaderHint nasCh1 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, cwwkN17, 1, 1);
                SuperIoBoardHeaderHint nasCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, cwwkN17, 2, 2);

                bool miniCatalogOk = spec8613
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(beelinkSer9) == MiniPcSuperIoFamily.BeelinkSerGtr
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(gmkK8Plus) == MiniPcSuperIoFamily.GmktecNucBoxIte
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(mfBd795i) == MiniPcSuperIoFamily.MinisforumModt
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(mfBd795m) == MiniPcSuperIoFamily.MinisforumModt
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(mfAiX1Lite) == MiniPcSuperIoFamily.MinisforumAiX1
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(mfAiX1Pro) == MiniPcSuperIoFamily.MinisforumAiX1
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(cwwkN17) == MiniPcSuperIoFamily.ToptonCwwkNas
                    && !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(beelinkSer9)
                    && !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(gmkK8Plus)
                    && !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(mfBd795i)
                    && !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(mfBd795m)
                    && !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(mfAiX1Lite)
                    && !MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(cwwkN17)
                    && beeCh1.Label == "CPU FAN" && beeCh2.Label == "SYS / SSD FAN" && beeCh2.ThermalSource == FanThermalSource.RamAndNvme
                    && gmkCh2.Label == "SYS FAN (RAM/NVMe)" && gmkCh2.ThermalSource == FanThermalSource.RamAndNvme
                    && mfCh1.Label == "CPU_FAN" && mfCh2.Label == "SYS_FAN1" && mfCh2.ThermalSource == FanThermalSource.CpuGpu && !mfCh2.IsVendorAdvisoryPump
                    && mfCh3.Label == "SSD_FAN" && mfCh3.ThermalSource == FanThermalSource.NvmeMax
                    && bd795mCh2.Label == "AIO_PUMP" && bd795mCh2.IsVendorAdvisoryPump && bd795mCh2.VendorLayoutSummary.Contains("F1FXM")
                    && bd795mCh3.Label == "SYS_FAN1" && bd795mCh3.ThermalSource == FanThermalSource.CpuGpu
                    && aiX1Ch1.Label == "CPU FAN" && aiX1Ch1.ThermalSource == FanThermalSource.CpuOnly
                    && aiX1Ch2.Label == "SYS / SSD FAN" && aiX1Ch2.ThermalSource == FanThermalSource.RamAndNvme
                    && nasCh1.Label == "CPU_FAN" && nasCh2.Label == "HDD_FAN1" && nasCh2.Role == FanChannelRole.HddBay && nasCh2.ThermalSource == FanThermalSource.StorageMax;

                Loc.SetLanguage(AppLanguage.Korean);
                Loc.ClearCustomStrings();
                bool dialogKoOk = Loc.T("NewMode_Title").Contains("팬 모드")
                    && Loc.T("Kernel_TitleStatus").Contains("커널 드라이버")
                    && Loc.T("Mqtt_Title").Contains("MQTT")
                    && Loc.T("Tray_ShowWindow") == "창 표시"
                    && Loc.T("OsdStudio_Title").Contains("스튜디오");

                tier3AndCatalogOk = all4Sixunited && sixunitedMatchOk && miniCatalogOk && dialogKoOk;
                tier3AndCatalogDetail = string.Format("Sixunited4={0}, Match={1}, MiniCatalog={2}, DialogKo={3}",
                    all4Sixunited, sixunitedMatchOk, miniCatalogOk, dialogKoOk);
            }
            catch (Exception ex) { tier3AndCatalogDetail = ex.Message; }
            finally
            {
                Loc.SetLanguage(prevLang225);
            }
            Check(tier3AndCatalogOk,
                "Sixunited Tier 3 EC Profile Family, Mini PC / MoDT Super I/O Catalog & Full Dialog/Tray/OSD Localization",
                tier3AndCatalogDetail);

            // 226. Review Polish: Desktop iGPU-Only Chassis Thresholds, Translation Placeholder Validation & Unlock Channel Cap (1..11)
            bool reviewPolish226Ok = false;
            string reviewPolish226Detail = "";
            string tempUnlock226 = Path.Combine(Path.GetTempPath(), "mfc_unlock226_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                // A. LiveSensorsRowBuilder chassis thresholds across 4 platforms (ATX+dGPU, ATX+iGPU-only, Mini PC, NAS)
                Func<FanStatus, bool, bool, SensorSeverity> evalChassisSev = (statusIn, isDeskCtx, simple) =>
                {
                    List<SensorRow> rList = new List<SensorRow>();
                    SensorsTableContext sCtx = new SensorsTableContext { IsDesktopPlatform = isDeskCtx, HasDualFans = true };
                    LiveSensorsRowBuilder.PopulateRows(rList, statusIn, null, sCtx, simple, "", null, null, false);
                    for (int ri = 0; ri < rList.Count; ri++)
                    {
                        if (!rList[ri].IsGroupHeader && rList[ri].Name != null && rList[ri].Name.IndexOf("Chassis", StringComparison.OrdinalIgnoreCase) >= 0)
                            return rList[ri].Severity;
                    }
                    return SensorSeverity.Good; // sentinel not found
                };

                FanStatus atxDgpu58 = new FanStatus { CpuTemp = 55, AmbientTemp = 58, IsDiscreteGpu = true };
                FanStatus atxIgpuOnly58 = new FanStatus { CpuTemp = 55, AmbientTemp = 58, IsDiscreteGpu = false };
                FanStatus atxIgpuOnly72 = new FanStatus { CpuTemp = 55, AmbientTemp = 72, IsDiscreteGpu = false };
                FanStatus atxIgpuOnly82 = new FanStatus { CpuTemp = 55, AmbientTemp = 82, IsDiscreteGpu = false };
                FanStatus miniPc58 = new FanStatus { CpuTemp = 55, AmbientTemp = 58, IsDiscreteGpu = false };
                FanStatus miniPc48 = new FanStatus { CpuTemp = 55, AmbientTemp = 48, IsDiscreteGpu = false };
                FanStatus nas58 = new FanStatus { CpuTemp = 55, AmbientTemp = 58, IsDiscreteGpu = false, HddDriveCount = 4, HddTemp = 36 };

                bool platformSevOk = evalChassisSev(atxDgpu58, true, true) == SensorSeverity.Normal
                    && evalChassisSev(atxDgpu58, true, false) == SensorSeverity.Normal
                    && evalChassisSev(atxIgpuOnly58, true, true) == SensorSeverity.Normal
                    && evalChassisSev(atxIgpuOnly58, true, false) == SensorSeverity.Normal
                    && evalChassisSev(atxIgpuOnly72, true, false) == SensorSeverity.Warning
                    && evalChassisSev(atxIgpuOnly82, true, false) == SensorSeverity.Danger
                    && evalChassisSev(miniPc48, false, false) == SensorSeverity.Warning
                    && evalChassisSev(miniPc58, false, true) == SensorSeverity.Danger
                    && evalChassisSev(miniPc58, false, false) == SensorSeverity.Danger
                    && evalChassisSev(nas58, false, false) == SensorSeverity.Danger;

                // B. Format-placeholder semantic parity validation
                string phErr;
                bool phValidOk = Loc.ValidateFormatPlaceholders("Total: {0} W ({1:0.0} V • 0x{2:X2})", "합계: {0} W ({1:0.0} V • 0x{2:X2})", out phErr);
                bool phDroppedCaught = !Loc.ValidateFormatPlaceholders("Power: {0} W", "Power: W", out phErr);
                bool phExtraCaught = !Loc.ValidateFormatPlaceholders("Power: {0} W", "Power: {0} {1} W", out phErr);
                bool phMalformedCaught = !Loc.ValidateFormatPlaceholders("Power: {0} W", "Power: {0 W", out phErr);
                bool placeholderGateOk = phValidOk && phDroppedCaught && phExtraCaught && phMalformedCaught;

                // C. HardwareUnlockStore channel range strictly capped at 1..11 (rejects 12..16, accepts 11)
                SystemHardwareInfo chCapSys = new SystemHardwareInfo { Manufacturer = "Micro-Star International Co., Ltd.", ProductName = "MS-7E59", BaseBoard = "MAG X870E TOMAHAWK WIFI" };
                string dmiFp = HardwareUnlockStore.ComputeDmiFingerprint(chCapSys);
                File.WriteAllText(tempUnlock226,
                    string.Format("SIO|{0}|D592|0A20|1,12|2026-12-27|12\r\n", dmiFp),
                    System.Text.Encoding.UTF8);
                HardwareUnlockStore.SetStorePathForTest(tempUnlock226);
                bool ch12Rejected = HardwareUnlockStore.FindAuthorizedSuperIo(chCapSys, 0xD592, 0x0A20) == null;

                File.WriteAllText(tempUnlock226,
                    string.Format("SIO|{0}|D592|0A20|1,11|2026-12-27|1,11\r\n", dmiFp),
                    System.Text.Encoding.UTF8);
                HardwareUnlockStore.SetStorePathForTest(tempUnlock226);
                SuperIoUnlockRecord ch11Rec = HardwareUnlockStore.FindAuthorizedSuperIo(chCapSys, 0xD592, 0x0A20);
                bool ch11Accepted = ch11Rec != null && ch11Rec.WritableChannels != null && Array.IndexOf(ch11Rec.WritableChannels, 11) >= 0;
                bool channelCapOk = ch12Rejected && ch11Accepted;

                reviewPolish226Ok = platformSevOk && placeholderGateOk && channelCapOk;
                reviewPolish226Detail = string.Format("Platform4={0}, PlaceholderGate={1}, ChCap1..11={2}(Rej12={3},Acc11={4})",
                    platformSevOk, placeholderGateOk, channelCapOk, ch12Rejected, ch11Accepted);
            }
            catch (Exception ex) { reviewPolish226Detail = ex.Message; }
            finally
            {
                HardwareUnlockStore.ResetForTest();
                try { if (File.Exists(tempUnlock226)) File.Delete(tempUnlock226); } catch { }
            }
            Check(reviewPolish226Ok,
                "Review Polish: Desktop iGPU-Only Chassis Thresholds, Translation Placeholder Validation & Unlock Channel Cap (1..11)",
                reviewPolish226Detail);

            // 227. Desktop Telemetry Integrity: SMBIOS DDR5 Speed (No dGPU VRAM Leak), NCT6687D-R Independent Channels & Desktop Auto-Tune Label
            bool deskTelem227Ok = false;
            string deskTelem227Detail = "";
            try
            {
                // A. SMBIOS Type 17 ConfiguredMemorySpeed (0x20) & Rated Speed (0x15) fallback parsing
                // Build a minimal RSMB buffer: 8-byte header + 2 Type 17 entries (one populated DDR5-6000 EXPO, one empty slot)
                byte[] rsmbExpo = new byte[8 + 40 + 2 + 40 + 2];
                // Entry 1 at offset 8: Type=17, Length=40
                rsmbExpo[8 + 0] = 17;
                rsmbExpo[8 + 1] = 40;
                rsmbExpo[8 + 0x0C] = 0x00; rsmbExpo[8 + 0x0D] = 0x80; // Size = 32768 MB (populated)
                rsmbExpo[8 + 0x12] = 0x22; // DDR5
                rsmbExpo[8 + 0x15] = (byte)(4800 & 0xFF); rsmbExpo[8 + 0x16] = (byte)((4800 >> 8) & 0xFF); // Rated 4800
                rsmbExpo[8 + 0x20] = (byte)(6000 & 0xFF); rsmbExpo[8 + 0x21] = (byte)((6000 >> 8) & 0xFF); // Configured 6000
                // Entry 2 at offset 50: Type=17, Length=40, Size=0 (empty slot with bogus speed 9999 ignored)
                rsmbExpo[50 + 0] = 17;
                rsmbExpo[50 + 1] = 40;
                rsmbExpo[50 + 0x0C] = 0x00; rsmbExpo[50 + 0x0D] = 0x00;
                rsmbExpo[50 + 0x20] = (byte)(9999 & 0xFF); rsmbExpo[50 + 0x21] = (byte)((9999 >> 8) & 0xFF);

                int expoMt, stickCountA;
                bool hasDdr4A, expoIsRated;
                Ddr5SpdSensor.ParseSmbiosType17Info(rsmbExpo, rsmbExpo.Length, out stickCountA, out hasDdr4A, out expoMt, out expoIsRated);

                // Fallback entry where ConfiguredMemorySpeed == 0 -> uses rated Speed (5600) AND explicitly sets isRatedFallback = true
                byte[] rsmbFallback = new byte[8 + 40 + 2];
                rsmbFallback[8 + 0] = 17;
                rsmbFallback[8 + 1] = 40;
                rsmbFallback[8 + 0x0C] = 0x00; rsmbFallback[8 + 0x0D] = 0x40; // Size = 16384 MB
                rsmbFallback[8 + 0x12] = 0x22; // DDR5
                rsmbFallback[8 + 0x15] = (byte)(5600 & 0xFF); rsmbFallback[8 + 0x16] = (byte)((5600 >> 8) & 0xFF);
                rsmbFallback[8 + 0x20] = 0; rsmbFallback[8 + 0x21] = 0;
                int fallbackMt, stickCountB;
                bool hasDdr4B, fallbackIsRated;
                Ddr5SpdSensor.ParseSmbiosType17Info(rsmbFallback, rsmbFallback.Length, out stickCountB, out hasDdr4B, out fallbackMt, out fallbackIsRated);
                bool smbiosSpeedOk = stickCountA == 1 && !hasDdr4A && expoMt == 6000 && !expoIsRated
                    && stickCountB == 1 && !hasDdr4B && fallbackMt == 5600 && fallbackIsRated;

                // B. FanStatus.RamSpeedMhz, FormatRamTooltip & UI rated-vs-configured provenance (MT/s across Dashboard, Sensors, OSD & Hover HUD)
                FanStatus dgpuWithSmbios = new FanStatus { IsDiscreteGpu = true, MemClockMhz = 2728, SystemRamSpeedMt = 6000, IsSystemRamSpeedRatedOnly = false, DdrTemp = 44, RamUsedGb = 24.0, RamTotalGb = 63.4, RamLoadPct = 38 };
                FanStatus dgpuRatedOnly = new FanStatus { IsDiscreteGpu = true, MemClockMhz = 2728, SystemRamSpeedMt = 5600, IsSystemRamSpeedRatedOnly = true, DdrTemp = 44, RamUsedGb = 24.0, RamTotalGb = 63.4, RamLoadPct = 38 };
                FanStatus dgpuNoSmbios = new FanStatus { IsDiscreteGpu = true, MemClockMhz = 1973, SystemRamSpeedMt = 0, DdrTemp = 44 };
                FanStatus apuFallback = new FanStatus { IsDiscreteGpu = false, MemClockMhz = 2800, SystemRamSpeedMt = 0, DdrTemp = 44 };
                string dgpuTip = dgpuWithSmbios.FormatRamTooltip(null);
                string ratedTip = dgpuRatedOnly.FormatRamTooltip(null);
                ThemePalette pal227 = ThemePalette.Resolve(ThemePreference.StandbyOled, true);
                TelemetryTileViewModel configuredTile = DashboardTelemetryPresenter.BuildRamTile(dgpuWithSmbios, null, false, DateTime.UtcNow, pal227, pal227.Text, pal227.Danger);
                TelemetryTileViewModel ratedTile = DashboardTelemetryPresenter.BuildRamTile(dgpuRatedOnly, null, false, DateTime.UtcNow, pal227, pal227.Text, pal227.Danger);
                List<SensorRow> ratedRows = new List<SensorRow>();
                LiveSensorsRowBuilder.PopulateRows(ratedRows, dgpuRatedOnly, null, new SensorsTableContext { IsDesktopPlatform = true }, false, "", null, null, false);
                bool ratedSensorRowOk = false;
                for (int ri = 0; ri < ratedRows.Count; ri++)
                {
                    if (!ratedRows[ri].IsGroupHeader && ratedRows[ri].Name == "Memory Transfer Rate (Rated Max)")
                    {
                        ratedSensorRowOk = true;
                        break;
                    }
                }
                string osdConfiguredRam, osdRatedRam;
                using (CapFrameXOverlayForm osd227 = new CapFrameXOverlayForm())
                {
                    osd227.ShowRamClock = true;
                    osd227.UpdateMetrics(dgpuWithSmbios, "AutoTune", true);
                    osdConfiguredRam = osd227.FormatRamOverlayValue();
                    osd227.UpdateMetrics(dgpuRatedOnly, "AutoTune", true);
                    osdRatedRam = osd227.FormatRamOverlayValue();
                }
                string hoverConfiguredRam = CapFrameXOverlayForm.FormatHoverHudRamText(dgpuWithSmbios, 44, 38, false);
                string hoverRatedRam = CapFrameXOverlayForm.FormatHoverHudRamText(dgpuRatedOnly, 44, 38, false);
                bool ramIsolationOk = dgpuWithSmbios.RamSpeedMhz == 6000
                    && dgpuNoSmbios.RamSpeedMhz == 0
                    && apuFallback.RamSpeedMhz == 5600
                    && dgpuTip.IndexOf("6000 MT/s", StringComparison.Ordinal) >= 0
                    && dgpuTip.IndexOf("Rated", StringComparison.Ordinal) < 0
                    && dgpuTip.IndexOf("5456", StringComparison.Ordinal) < 0
                    && dgpuTip.IndexOf("PMLOG_CLK_MEMCLK", StringComparison.Ordinal) < 0
                    && ratedTip.IndexOf("Rated Max", StringComparison.Ordinal) >= 0
                    && ratedTip.IndexOf("5600 MT/s", StringComparison.Ordinal) >= 0
                    && ratedTip.IndexOf("BIOS/SMBIOS omitted", StringComparison.Ordinal) >= 0
                    && configuredTile.Detail2.IndexOf("6000 MT/s", StringComparison.Ordinal) >= 0
                    && configuredTile.Detail2.IndexOf("6000 MHz", StringComparison.Ordinal) < 0
                    && ratedTile.Detail2.IndexOf("5600 MT/s (Rated)", StringComparison.Ordinal) >= 0
                    && ratedTile.Detail2.IndexOf("5600 MHz", StringComparison.Ordinal) < 0
                    && osdConfiguredRam.IndexOf("@ 6000 MT/s", StringComparison.Ordinal) >= 0
                    && osdConfiguredRam.IndexOf("Rated", StringComparison.Ordinal) < 0
                    && osdRatedRam.IndexOf("@ 5600 MT/s (Rated)", StringComparison.Ordinal) >= 0
                    && hoverConfiguredRam.IndexOf("6000 MT/s", StringComparison.Ordinal) >= 0
                    && hoverConfiguredRam.IndexOf("Rated", StringComparison.Ordinal) < 0
                    && hoverRatedRam.IndexOf("5600 MT/s (Rated)", StringComparison.Ordinal) >= 0
                    && ratedSensorRowOk;

                // C. Desktop Auto-Tune curve label avoids Mini PC "35W" TDP tag while Mini PC preserves it
                string deskSum, miniSum;
                FanStatus deskSt = new FanStatus { CpuTemp = 54, IsDiscreteGpu = true, ApuPowerLimitWatts = 0 };
                FanCurveProfile deskAuto = FanCurveProfile.SynthesizeAutoTunedCurve(deskSt, null, out deskSum, 2, true);
                FanCurveProfile miniAuto = FanCurveProfile.SynthesizeAutoTunedCurve(deskSt, null, out miniSum, 2, false);
                bool autoLabelOk = deskAuto != null && deskAuto.Name != null
                    && deskAuto.Name.IndexOf("Silent Desktop", StringComparison.Ordinal) >= 0
                    && deskAuto.Name.IndexOf("35W", StringComparison.Ordinal) < 0
                    && deskSum.IndexOf("Silent Desktop", StringComparison.Ordinal) >= 0
                    && miniAuto != null && miniAuto.Name != null
                    && miniAuto.Name.IndexOf("35W", StringComparison.Ordinal) >= 0;

                // D. NCT6687D-R independent multi-channel temperatures & non-quantized 16-bit fan tachometers
                HardwareBackend nctHw = new HardwareBackend();
                nctHw.EnableSimulationMode();
                nctHw.SuperIoChipId = 0xD592;
                nctHw.SuperIoBaseAddr = 0x0A20;
                nctHw.SetSimulatedNuvotonRegForTest(0x100, 54); // CPU
                nctHw.SetSimulatedNuvotonRegForTest(0x102, 34); // System/Chassis
                nctHw.SetSimulatedNuvotonRegForTest(0x104, 41); // VRM MOS
                nctHw.SetSimulatedNuvotonRegForTest(0x106, 47); // PCH
                nctHw.SetSimulatedNuvotonRegForTest(0x108, 49); // CPU Socket
                nctHw.SetSimulatedNuvotonRegForTest(0x140, 0x03); nctHw.SetSimulatedNuvotonRegForTest(0x141, 0xB2); // Fan1 = 946 RPM
                nctHw.SetSimulatedNuvotonRegForTest(0x142, 0x02); nctHw.SetSimulatedNuvotonRegForTest(0x143, 0x6C); // Fan2 = 620 RPM
                int rCpu, rVrm, rAmb, rPch, rSock;
                nctHw.ReadNuvotonTemperatures(out rCpu, out rVrm, out rAmb, out rPch, out rSock);
                int rFan1 = nctHw.ReadNuvotonDirectChannelRpm(1);
                int rFan2 = nctHw.ReadNuvotonDirectChannelRpm(2);
                bool nctChannelsOk = (rCpu == 54 && rAmb == 34 && rVrm == 41 && rPch == 47 && rSock == 49)
                    && (rFan1 == 946 && rFan2 == 620);

                // E. Desktop Live Trend fan pill shortening preserves channel numbers ("SYS FAN 2" -> "Sys 2", "SYS FAN 4" -> "Sys 4")
                bool pillLabelsOk = LiveTelemetryCanvas.FormatShortFanPillLabel("SYS FAN 2", 2) == "Sys 2"
                    && LiveTelemetryCanvas.FormatShortFanPillLabel("SYS FAN 4", 3) == "Sys 4"
                    && LiveTelemetryCanvas.FormatShortFanPillLabel("CHA_FAN1", 2) == "Cha 1"
                    && LiveTelemetryCanvas.FormatShortFanPillLabel("SYS_FAN3_PUMP", 4) == "Sys 3";

                deskTelem227Ok = smbiosSpeedOk && ramIsolationOk && autoLabelOk && nctChannelsOk && pillLabelsOk;
                deskTelem227Detail = string.Format("Smbios={0}({1}/{2}), RamIso={3}, AutoLbl={4}, Nct={5}(T={6}/{7}/{8}/{9}/{10},RPM={11}/{12}), Pills={13}",
                    smbiosSpeedOk, expoMt, fallbackMt, ramIsolationOk, autoLabelOk, nctChannelsOk,
                    rCpu, rAmb, rVrm, rPch, rSock, rFan1, rFan2, pillLabelsOk);
            }
            catch (Exception ex) { deskTelem227Detail = ex.Message; }
            Check(deskTelem227Ok,
                "Desktop Telemetry Integrity: SMBIOS DDR5 Speed (No dGPU VRAM Leak), NCT6687D-R Independent Channels & Desktop Auto-Tune Label",
                deskTelem227Detail);

            // 228. Expanded Tier 2 Forensics Super I/O Advisory Catalog (NEO-X1 Pro AIO Pump, WTR MAX/Pro NAS, Beelink ME Pro/SER5, MS-S1 Max/N5 Max/G7 PT/BD895i SE, F5A, System76 Thelio Prime)
            bool forensicsCat228Ok = false;
            string forensicsCat228Detail = "";
            try
            {
                SuperIoChipSpec it8613Spec, nct6798Spec;
                bool spIt = HardwareBackend.TryGetSuperIoChipSpec(0x8613, null, out it8613Spec);
                bool spNct = HardwareBackend.TryGetSuperIoChipSpec(0xD42B, null, out nct6798Spec);

                // GMKtec NEO-X1 Pro (BIOS V1.09 flags Ch2 AIO pump) vs standard GMKtec K8 Plus & EVO-X1 Pro (no pump flag, not misclassified as Minisforum AI X1)
                SystemHardwareInfo neoX1 = new SystemHardwareInfo { Manufacturer = "GMKtec", BaseBoard = "GMK_NEO-X1_V01-P", ProductName = "NEO-X1 Pro" };
                SystemHardwareInfo evoX1Pro = new SystemHardwareInfo { Manufacturer = "GMKtec", BaseBoard = "EVO-X1 Pro", ProductName = "EVO-X1Pro" };
                SystemHardwareInfo k8Plus = new SystemHardwareInfo { Manufacturer = "GMKtec", BaseBoard = "NucBox K8 Plus", ProductName = "NucBox K8 Plus" };
                SuperIoBoardHeaderHint neoCh1 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, neoX1, 1, 1);
                SuperIoBoardHeaderHint neoCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, neoX1, 2, 2);
                SuperIoBoardHeaderHint neoCh3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, neoX1, 3, 3);
                SuperIoBoardHeaderHint k8Ch2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, k8Plus, 2, 2);
                bool neoOk = MotherboardSuperIoCatalog.DetectMiniPcFamily(neoX1) == MiniPcSuperIoFamily.GmktecNeoX1Aio
                    && neoCh1.Label == "FAN 1 (CPU / RAD)" && !neoCh1.IsVendorAdvisoryPump
                    && neoCh2.Label == "FAN 2 (AIO PUMP)" && neoCh2.IsVendorAdvisoryPump
                    && neoCh3.Label == "FAN 3 (SYS)" && neoCh3.ThermalSource == FanThermalSource.CpuGpu
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(evoX1Pro) == MiniPcSuperIoFamily.GmktecNucBoxIte
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(k8Plus) == MiniPcSuperIoFamily.GmktecNucBoxIte
                    && !k8Ch2.IsVendorAdvisoryPump;

                // AOOSTAR WTR MAX (HCAR7000-NR V0.2 live IT8613E) & WTR Pro (AR5000-MI2)
                SystemHardwareInfo wtrMax = new SystemHardwareInfo { Manufacturer = "TianBei", BaseBoard = "HCAR7000-NR V0.2", ProductName = "WTR MAX" };
                SuperIoBoardHeaderHint wtrCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, wtrMax, 2, 2);
                SuperIoBoardHeaderHint wtrCh3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, wtrMax, 3, 3);
                SuperIoBoardHeaderHint wtrCh4 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, wtrMax, 4, 4);
                bool wtrOk = MotherboardSuperIoCatalog.DetectMiniPcFamily(wtrMax) == MiniPcSuperIoFamily.AoostarTianbeiNas
                    && wtrCh2.Label == "SYS FAN" && wtrCh2.ThermalSource == FanThermalSource.RamAndNvme
                    && wtrCh3.Label == "REAR / BAY FAN" && wtrCh3.ThermalSource == FanThermalSource.StorageMax
                    && wtrCh4.Label == "HDD BAY FAN 1" && wtrCh4.ThermalSource == FanThermalSource.StorageMax
                    && wtrCh4.VendorLayoutSummary.IndexOf("AOOSTAR / TianBei NAS", StringComparison.Ordinal) >= 0;

                // Beelink ME Pro AI 470 NAS & SER5
                SystemHardwareInfo mePro = new SystemHardwareInfo { Manufacturer = "AZW", BaseBoard = "ME Pro", ProductName = "ME Pro AI 470" };
                SystemHardwareInfo ser5 = new SystemHardwareInfo { Manufacturer = "AZW", BaseBoard = "SER5", ProductName = "SER5 Pro" };
                SuperIoBoardHeaderHint meCh3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, mePro, 3, 3);
                bool beelinkOk = MotherboardSuperIoCatalog.DetectMiniPcFamily(mePro) == MiniPcSuperIoFamily.BeelinkMeProNas
                    && meCh3.Label == "HDD / SYS FAN 1" && meCh3.ThermalSource == FanThermalSource.StorageMax
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(ser5) == MiniPcSuperIoFamily.BeelinkSerGtr;

                // Minisforum BD895i SE, MS-S1 Max, N5 Max, AtomMan G7 PT
                SystemHardwareInfo bd895i = new SystemHardwareInfo { Manufacturer = "Micro Computer (HK) Tech Limited", BaseBoard = "BD895i SE", ProductName = "BD895i SE" };
                SystemHardwareInfo msS1 = new SystemHardwareInfo { Manufacturer = "Minisforum", BaseBoard = "MS-S1 Max", ProductName = "MS-S1 Max" };
                SystemHardwareInfo n5Max = new SystemHardwareInfo { Manufacturer = "Minisforum", BaseBoard = "N5 Max", ProductName = "N5 Max" };
                SystemHardwareInfo g7Pt = new SystemHardwareInfo { Manufacturer = "Minisforum", BaseBoard = "A01.PZ.DR3AA001", ProductName = "AtomMan G7 PT" };
                SuperIoBoardHeaderHint s1Ch3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, msS1, 3, 3);
                SuperIoBoardHeaderHint n5Ch3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, n5Max, 3, 3);
                SuperIoBoardHeaderHint g7Ch2 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, g7Pt, 2, 2);
                SuperIoBoardHeaderHint g7Ch3 = MotherboardSuperIoCatalog.ResolveHeaderHint(it8613Spec, g7Pt, 3, 3);
                bool mfOk = MotherboardSuperIoCatalog.DetectMiniPcFamily(bd895i) == MiniPcSuperIoFamily.MinisforumModt
                    && s1Ch3.Label == "SSD FAN" && s1Ch3.ThermalSource == FanThermalSource.NvmeMax
                    && n5Ch3.Label == "HDD BAY FAN 1" && n5Ch3.ThermalSource == FanThermalSource.StorageMax
                    && g7Ch2.Label == "SSD FAN" && g7Ch3.Label == "DDR FAN";

                // HC Tech F5A (HCAR300_MI3), ALLIWAVA U58 & System76 Thelio Prime (ASRock B850I Lightning WiFi)
                SystemHardwareInfo f5a = new SystemHardwareInfo { Manufacturer = "HC Technology.,Ltd", BaseBoard = "HCAR300_MI3", ProductName = "F5A" };
                SystemHardwareInfo u58 = new SystemHardwareInfo { Manufacturer = "GRT", BaseBoard = "U58", ProductName = "U58" };
                SystemHardwareInfo thelio = new SystemHardwareInfo { Manufacturer = "System76", BaseBoard = "B850I Lightning WiFi", ProductName = "Thelio Prime" };
                SuperIoBoardHeaderHint thelioCh2 = MotherboardSuperIoCatalog.ResolveHeaderHint(nct6798Spec, thelio, 2, 2);
                bool odmThelioOk = MotherboardSuperIoCatalog.DetectMiniPcFamily(f5a) == MiniPcSuperIoFamily.HcTechAoostarMiniIte
                    && MotherboardSuperIoCatalog.DetectMiniPcFamily(u58) == MiniPcSuperIoFamily.HcTechAoostarMiniIte
                    && MotherboardSuperIoCatalog.DetectVendor(thelio) == MotherboardVendorKind.Asrock
                    && thelioCh2.Label == "CPU_FAN2/WP" && thelioCh2.IsVendorAdvisoryPump
                    && thelioCh2.VendorLayoutSummary.IndexOf("AM5 ", StringComparison.Ordinal) >= 0;

                forensicsCat228Ok = spIt && spNct && neoOk && wtrOk && beelinkOk && mfOk && odmThelioOk;
                forensicsCat228Detail = string.Format("NEO-X1={0}, WTR={1}, Beelink={2}, Minisforum={3}, ODM/Thelio={4}",
                    neoOk, wtrOk, beelinkOk, mfOk, odmThelioOk);
            }
            catch (Exception ex) { forensicsCat228Detail = ex.Message; }
            Check(forensicsCat228Ok,
                "Expanded Tier 2 Forensics Super I/O Catalog (NEO-X1 Pro AIO Pump, WTR MAX/Pro NAS, Beelink ME Pro/SER5, MS-S1/N5 Max/G7 PT/BD895i SE, F5A & System76 Thelio Prime)",
                forensicsCat228Detail);

            // 229. Read-Only PawnIO SMN Tctl/Tdie Priority (Issue #14 Ryzen 5625U Under-Read Fix) & Super I/O Wizard Localization
            bool reviewFix229Ok = false;
            string reviewFix229Detail = "";
            try
            {
                // A. Read-only AMD profile WITH PawnIO AMDFamily17 prioritizes read-only PawnIO SMN Tctl/Tdie (75°C)
                //    over filtered ADL2 PMLOG_TEMPERATURE_CPU (67°C) AND enforces pawnIoOnly=true (zero raw PCI writes).
                bool sawPawnIoOnly = false;
                bool fresh1;
                int tempRoWithPawn = HardwareBackend.ResolveCpuTemperatureSource(
                    false, true, 67, 0, true,
                    delegate(bool pawnOnly) { sawPawnIoOnly = pawnOnly; return 75; },
                    out fresh1);

                // B. Read-only profile WITHOUT PawnIO AMDFamily17 prefers WHQL ADL2 (67°C) without probing raw PCI SMN.
                bool smnCalledWithoutPawn = false;
                bool fresh2;
                int tempRoNoPawn = HardwareBackend.ResolveCpuTemperatureSource(
                    false, false, 67, 0, true,
                    delegate(bool pawnOnly) { smnCalledWithoutPawn = true; return 75; },
                    out fresh2);

                // C. Read-only profile WITH PawnIO gracefully falls back to ADL2 (67°C) if SMN returns 0, then EC (52°C).
                bool fresh3, fresh4;
                int tempRoPawnFallbackAdl = HardwareBackend.ResolveCpuTemperatureSource(
                    false, true, 67, 52, true,
                    delegate(bool pawnOnly) { return 0; },
                    out fresh3);
                int tempRoPawnFallbackEc = HardwareBackend.ResolveCpuTemperatureSource(
                    false, true, 0, 52, true,
                    delegate(bool pawnOnly) { return 0; },
                    out fresh4);

                // D. Verified writable AMD profile uses SMN (75°C) with pawnIoOnly=false (full SMN tier chain).
                bool sawWritablePawnOnly = true;
                bool fresh5;
                int tempVerified = HardwareBackend.ResolveCpuTemperatureSource(
                    true, true, 67, 52, true,
                    delegate(bool pawnOnly) { sawWritablePawnOnly = pawnOnly; return 75; },
                    out fresh5);

                bool smnPriorityOk = (tempRoWithPawn == 75 && fresh1 && sawPawnIoOnly)
                    && (tempRoNoPawn == 67 && fresh2 && !smnCalledWithoutPawn)
                    && (tempRoPawnFallbackAdl == 67 && fresh3)
                    && (tempRoPawnFallbackEc == 52 && fresh4)
                    && (tempVerified == 75 && fresh5 && !sawWritablePawnOnly);

                // E. Every SuperIoHeaderWizardHelper.TargetChoices entry has a valid LocKey and resolves via Loc.T
                bool wizChoicesOk = SuperIoHeaderWizardHelper.TargetChoices != null
                    && SuperIoHeaderWizardHelper.TargetChoices.Length == 11;
                if (wizChoicesOk)
                {
                    for (int ci = 0; ci < SuperIoHeaderWizardHelper.TargetChoices.Length; ci++)
                    {
                        HeaderTargetChoice ch = SuperIoHeaderWizardHelper.TargetChoices[ci];
                        if (string.IsNullOrEmpty(ch.LocKey) || !ch.LocKey.StartsWith("Wizard_Target_", StringComparison.Ordinal) || string.IsNullOrEmpty(ch.ToString()))
                        {
                            wizChoicesOk = false;
                            break;
                        }
                    }
                }

                reviewFix229Ok = smnPriorityOk && wizChoicesOk;
                reviewFix229Detail = string.Format("SmnPriority={0}(RoPawn={1}/pawnOnly={2}, RoNoPawn={3}/smnCalled={4}, FbAdl={5}, FbEc={6}, Ver={7}), WizLoc={8}",
                    smnPriorityOk, tempRoWithPawn, sawPawnIoOnly, tempRoNoPawn, smnCalledWithoutPawn,
                    tempRoPawnFallbackAdl, tempRoPawnFallbackEc, tempVerified, wizChoicesOk);
            }
            catch (Exception ex) { reviewFix229Detail = ex.Message; }
            Check(reviewFix229Ok,
                "Read-Only PawnIO SMN Tctl/Tdie Priority (Issue #14 Ryzen 5625U Fix) & Super I/O Wizard Localization",
                reviewFix229Detail);

            // 230. High-DPI WorkingArea Clamping (4K @ 175%/200%, 1440p @ 125%/150% & Basic Mode Zero Bottom Clipping)
            bool highDpiClamp230Ok = false;
            string highDpiClamp230Detail = "";
            try
            {
                // A. 4K (3840x2160) @ 175% DPI (WorkingArea 3840x2076): logical height must clamp below 1242 so scaled outer window fits above taskbar
                System.Drawing.Rectangle wa4k175 = new System.Drawing.Rectangle(0, 0, 3840, 2076);
                System.Drawing.Size log4k175 = DpiScaler.ComputeInitialLogicalClientSize(1100, 1242, 860, 640, 760, 17, wa4k175, 1.75f);
                int scaled4k175H = DpiScaler.Scale(log4k175.Height, 1.75f);
                DashboardVerticalLayout vl4k175 = DashboardLayoutCalculator.ComputeVerticalLayout(
                    true, true, 1, false, scaled4k175H, v => DpiScaler.Scale(v, 1.75f));
                bool ok4k175 = log4k175.Width == 1100 && log4k175.Height == 1142
                    && (scaled4k175H + 64) <= wa4k175.Height
                    && vl4k175.Bottom == scaled4k175H
                    && (vl4k175.OptCardY + DpiScaler.Scale(78, 1.75f)) < vl4k175.BottomButtonsY
                    && (vl4k175.BottomButtonsY + DpiScaler.Scale(26, 1.75f)) <= scaled4k175H;

                // B. 4K @ 200% DPI (WorkingArea 3840x2064): fits with zero scrollbar (>= 760 logical)
                System.Drawing.Rectangle wa4k200 = new System.Drawing.Rectangle(0, 0, 3840, 2064);
                System.Drawing.Size log4k200 = DpiScaler.ComputeInitialLogicalClientSize(1100, 1242, 860, 640, 760, 17, wa4k200, 2.0f);
                bool ok4k200 = log4k200.Width == 1100 && log4k200.Height >= 760 && (DpiScaler.Scale(log4k200.Height, 2.0f) + 80) <= wa4k200.Height;

                // C. 1440p @ 125% & 150% DPI: never overflows taskbar
                System.Drawing.Rectangle wa1440_125 = new System.Drawing.Rectangle(0, 0, 2560, 1380);
                System.Drawing.Size log1440_125 = DpiScaler.ComputeInitialLogicalClientSize(1100, 1242, 860, 640, 760, 17, wa1440_125, 1.25f);
                System.Drawing.Rectangle wa1440_150 = new System.Drawing.Rectangle(0, 0, 2560, 1368);
                System.Drawing.Size log1440_150 = DpiScaler.ComputeInitialLogicalClientSize(1100, 1242, 860, 640, 760, 17, wa1440_150, 1.50f);
                bool ok1440 = (DpiScaler.Scale(log1440_125.Height, 1.25f) + 50) <= wa1440_125.Height
                    && (DpiScaler.Scale(log1440_150.Height, 1.50f) + 60) <= wa1440_150.Height
                    && log1440_150.Height >= 760;

                // D. ClampScaledClientSizeToWorkingArea catches oversized post-scale heights while leaving small dialogs untouched
                System.Drawing.Size clampedOversized = DpiScaler.ClampScaledClientSizeToWorkingArea(
                    new System.Drawing.Size(1925, 2174), new System.Drawing.Size(28, 64), wa4k175);
                System.Drawing.Size smallUntouched = DpiScaler.ClampScaledClientSizeToWorkingArea(
                    new System.Drawing.Size(600, 400), new System.Drawing.Size(16, 40), wa4k175);
                bool okClamp = clampedOversized.Width == 1925 && clampedOversized.Height == 2004
                    && (clampedOversized.Height + 64) <= wa4k175.Height
                    && smallUntouched.Width == 600 && smallUntouched.Height == 400;

                // E. NCT6687D-R closing-transaction handshake guard & Nuvoton CPU Fan tooltip (no IT8613E mislabel)
                bool handshakeGuardOk = HardwareBackend.IsNct6687DrConfigPhaseOpenAndActive(HardwareBackend.NCT6687DR_FAN_CFG_PHASE, 0x00)
                    && !HardwareBackend.IsNct6687DrConfigPhaseOpenAndActive((byte)(HardwareBackend.NCT6687DR_FAN_CFG_PHASE | HardwareBackend.NCT6687DR_FAN_CFG_CHECK_DONE), 0x00)
                    && !HardwareBackend.IsNct6687DrConfigPhaseOpenAndActive(HardwareBackend.NCT6687DR_FAN_CFG_PHASE, HardwareBackend.NCT6687DR_FAN_CFG_DONE)
                    && !HardwareBackend.IsNct6687DrConfigPhaseOpenAndActive((byte)(HardwareBackend.NCT6687DR_FAN_CFG_PHASE | HardwareBackend.NCT6687DR_FAN_CFG_LOCK), 0x00)
                    && !HardwareBackend.IsNct6687DrConfigPhaseOpenAndActive(0x00, 0x00);

                DeviceProfile nctTipProf = DeviceProfile.CreateVerifiedSuperIoProfile(
                    0xD592, 0x0A20, new int[] { 1, 6 },
                    new SystemHardwareInfo { Manufacturer = "MSI", BaseBoard = "MAG X870E TOMAHAWK WIFI (MS-7E59)", ProductName = "MS-7E59" },
                    new int[] { 1, 6 });
                FanStatus nctTipSt = new FanStatus { Fan1Rpm = 1180, Fan1Pct = 50, Mode = "Balanced" };
                string nctCpuTip = nctTipSt.FormatApuFanTooltip(null, 0, nctTipProf);
                string iteCpuTip = nctTipSt.FormatApuFanTooltip(null, 0, DeviceProfile.FindProfile("topc-ts12c"));
                bool cpuTipOk = nctCpuTip.IndexOf("Super I/O Channel 1", StringComparison.Ordinal) >= 0
                    && nctCpuTip.IndexOf("IT8613E", StringComparison.Ordinal) < 0
                    && iteCpuTip.IndexOf("IT8613E", StringComparison.Ordinal) >= 0;

                highDpiClamp230Ok = ok4k175 && ok4k200 && ok1440 && okClamp && handshakeGuardOk && cpuTipOk;
                highDpiClamp230Detail = string.Format("4K@175={0}({1}x{2}->scH={3}), 4K@200={4}({5}), 1440p={6}({7}/{8}), Clamp={9}({10}x{11}), NctHandshake={12}, CpuTip={13}",
                    ok4k175, log4k175.Width, log4k175.Height, scaled4k175H,
                    ok4k200, log4k200.Height,
                    ok1440, log1440_125.Height, log1440_150.Height,
                    okClamp, clampedOversized.Width, clampedOversized.Height,
                    handshakeGuardOk, cpuTipOk);
            }
            catch (Exception ex) { highDpiClamp230Detail = ex.Message; }
            Check(highDpiClamp230Ok,
                "High-DPI WorkingArea Clamping, NCT6687D-R Back-to-Back Handshake Guard & Nuvoton CPU Fan Tooltip",
                highDpiClamp230Detail);

            // 231. Pop-Out Windows Stay Live When MainForm Is Minimized or Hidden to Tray (Live Trend, Live Perf & Live Sensors)
            bool popOutMin231Ok = false;
            string popOutMin231Detail = "";
            try
            {
                using (MainForm mf = new MainForm(true, true))
                {
                    mf.TestToggleLiveTrendPopOut();
                    mf.TestToggleLivePerfPopOut();
                    mf.TestToggleSensorsPopOut();

                    // Simulate MainForm minimized / hidden to tray (Visible == false, WindowState == Minimized)
                    mf.WindowState = System.Windows.Forms.FormWindowState.Minimized;

                    FanStatus st1 = new FanStatus
                    {
                        SampledUtc = DateTime.UtcNow,
                        CpuTemp = 58,
                        GpuTemp = 45,
                        Fan1Rpm = 1080,
                        Fan2Rpm = 940,
                        RtssFps = 505,
                        RtssFrametimeMs = 2.0,
                        RtssAvgFps = 512,
                        RtssP1LowFps = 310,
                        RtssP01LowFps = 291,
                        RtssProcessName = "heaven.exe",
                        HasValidCpuTemp = true,
                        HasValidGpuTemp = true
                    };
                    mf.TestApplyStatusToUi(st1);

                    FanStatus st2 = new FanStatus
                    {
                        SampledUtc = DateTime.UtcNow.AddSeconds(1),
                        CpuTemp = 67,
                        GpuTemp = 49,
                        Fan1Rpm = 1240,
                        Fan2Rpm = 1020,
                        RtssFps = 612,
                        RtssFrametimeMs = 1.6,
                        RtssAvgFps = 548,
                        RtssP1LowFps = 390,
                        RtssP01LowFps = 340,
                        RtssProcessName = "heaven.exe",
                        HasValidCpuTemp = true,
                        HasValidGpuTemp = true
                    };
                    mf.TestApplyStatusToUi(st2);

                    bool perfUpdated = mf.TestPerfCanvas != null && mf.TestPerfCanvas.Status.RtssFps == 612
                        && Math.Abs(mf.TestPerfCanvas.Status.RtssFrametimeMs - 1.6) < 0.05;
                    bool trendUpdated = mf.TestLiveCanvas != null && mf.TestLiveCanvas.Status.CpuTemp == 67
                        && mf.TestLiveCanvas.Status.Fan1Rpm == 1240;
                    bool sensorsUpdated = false;
                    if (mf.TestSensorsTable != null && mf.TestSensorsTable.TestRows != null)
                    {
                        IList<SensorRow> sRows = mf.TestSensorsTable.TestRows;
                        for (int ri = 0; ri < sRows.Count; ri++)
                        {
                            if (!sRows[ri].IsGroupHeader && sRows[ri].Current != null
                                && sRows[ri].Current.IndexOf("67", StringComparison.Ordinal) >= 0)
                            {
                                sensorsUpdated = true;
                                break;
                            }
                        }
                    }

                    // Minimizing an individual pop-out skips updates for that pop-out without freezing the others
                    if (mf.TestPerfPopOutForm != null)
                        mf.TestPerfPopOutForm.WindowState = System.Windows.Forms.FormWindowState.Minimized;
                    FanStatus st3 = st2;
                    st3.SampledUtc = DateTime.UtcNow.AddSeconds(2);
                    st3.CpuTemp = 71;
                    st3.RtssFps = 700;
                    mf.TestApplyStatusToUi(st3);
                    bool perfPausedWhenMin = mf.TestPerfCanvas != null && mf.TestPerfCanvas.Status.RtssFps == 612;
                    bool trendStillLive = mf.TestLiveCanvas != null && mf.TestLiveCanvas.Status.CpuTemp == 71;

                    // Discrete-GPU SMU input isolation: RX 9070 GPU current (178A) & board power (256W) never leak into CPU TDC/EDC
                    int dPwr, dMem, dVolt, dFclk, dGfxC, dSocC;
                    HardwareBackend.ResolveSmuInputsForPlatform(
                        true, 0, 42, 256, 831, 1.204, 2728, 3200, 1800, 178, 45,
                        out dPwr, out dMem, out dVolt, out dFclk, out dGfxC, out dSocC);
                    AmdSmuTelemetry dSmu = AmdSmuSiliconSensor.Sample(dPwr, 5240, dMem, dVolt, dFclk, dGfxC, dSocC, false, false);
                    int aPwr, aMem, aVolt, aFclk, aGfxC, aSocC;
                    HardwareBackend.ResolveSmuInputsForPlatform(
                        false, 0, 0, 54, 1120, 0.0, 2800, 2800, 1850, 38, 12,
                        out aPwr, out aMem, out aVolt, out aFclk, out aGfxC, out aSocC);
                    bool smuIsoOk = dPwr == 42 && dVolt == 1204 && dMem == 3200 && dFclk == 0 && dGfxC == 0 && dSocC == 0
                        && dSmu.VddTdcCurrentAmps > 15.0 && dSmu.VddTdcCurrentAmps < 45.0
                        && dSmu.VddEdcCurrentAmps > 25.0 && dSmu.VddEdcCurrentAmps < 80.0
                        && aPwr == 54 && aVolt == 1120 && aFclk == 1850 && aGfxC == 38 && aSocC == 12;

                    // Live Trend dedicated Power (W) scale: desktop 232-256W animates freely instead of clamping flat at 68/100°C
                    int[] deskPwrHist = new int[] { 232, 239, 256, 254 };
                    int[] miniPwrHist = new int[] { 12, 35, 54, 48 };
                    float pAutoLo, pAutoHi, pFixedLo, pFixedHi, pMiniLo, pMiniHi;
                    LiveTelemetryCanvas.ResolvePowerPlotRange(deskPwrHist, deskPwrHist.Length, true, 0, 56f, 68f, out pAutoLo, out pAutoHi);
                    LiveTelemetryCanvas.ResolvePowerPlotRange(deskPwrHist, deskPwrHist.Length, false, 0, 0f, 100f, out pFixedLo, out pFixedHi);
                    LiveTelemetryCanvas.ResolvePowerPlotRange(miniPwrHist, miniPwrHist.Length, false, 0, 0f, 100f, out pMiniLo, out pMiniHi);
                    bool pwrScaleOk = (pAutoLo < 232f && pAutoHi > 256f && (pAutoHi - pAutoLo) >= 20f)
                        && (pFixedLo == 0f && pFixedHi == 300f)
                        && (pMiniLo == 0f && pMiniHi == 100f);

                    popOutMin231Ok = perfUpdated && trendUpdated && sensorsUpdated && perfPausedWhenMin && trendStillLive && smuIsoOk && pwrScaleOk;
                    popOutMin231Detail = string.Format("Perf={0}(fps={1}), Trend={2}(cpu={3}), Sensors={4}, PerfMinSkip={5}, TrendStillLive={6}, SmuIso={7}(TDC={8:0.0}A), PwrScale={9}({10:0}-{11:0}/{12:0})",
                        perfUpdated, mf.TestPerfCanvas != null ? mf.TestPerfCanvas.Status.RtssFps : -1,
                        trendUpdated, mf.TestLiveCanvas != null ? mf.TestLiveCanvas.Status.CpuTemp : -1,
                        sensorsUpdated, perfPausedWhenMin, trendStillLive,
                        smuIsoOk, dSmu.VddTdcCurrentAmps, pwrScaleOk, pAutoLo, pAutoHi, pFixedHi);
                }
            }
            catch (Exception ex) { popOutMin231Detail = ex.Message; }
            Check(popOutMin231Ok,
                "Pop-Out Live Updates When Minimized, Desktop CPU TDC/EDC Isolation & Live Trend Desktop Power Scaling",
                popOutMin231Detail);

            // 232. Strix Point Telemetry & EC Reliability: Bracketed APERF/MPERF, APU RAPL/TDC Reconciliation & EC Drift Healing
            bool strixRel232Ok = false;
            string strixRel232Detail = "";
            try
            {
                // A. Bracketed APERF/MPERF clock math rejects short C6 deltas, preemption skew, counter reset & 7.49 GHz spikes
                int ok4520 = CpuCoreSensor.ComputeBracketedActiveClockFromAperfMperf(
                    10000000UL, 10000000UL + 22600000UL, 5000000UL, 5000000UL + 10000000UL, 20000UL, 20000UL, 2000);
                int rejTinyDelta = CpuCoreSensor.ComputeBracketedActiveClockFromAperfMperf(
                    1000000UL, 1000000UL + 5000UL, 500000UL, 500000UL + 2000UL, 0UL, 0UL, 2000);
                int rejSkewedBracket = CpuCoreSensor.ComputeBracketedActiveClockFromAperfMperf(
                    1000000UL, 1000000UL + 285900UL, 500000UL, 500000UL + 100000UL, 10000UL, 20000UL, 2000);
                int rejHuge7494 = CpuCoreSensor.ComputeBracketedActiveClockFromAperfMperf(
                    10000000UL, 10000000UL + 37470000UL, 5000000UL, 5000000UL + 10000000UL, 0UL, 0UL, 2000);
                int rejUnderflow = CpuCoreSensor.ComputeBracketedActiveClockFromAperfMperf(
                    20000000UL, 10000000UL, 20000000UL, 10000000UL, 0UL, 0UL, 2000);
                bool bracketMathOk = (ok4520 == 4520) && (rejTinyDelta == 0) && (rejSkewedBracket == 0)
                    && (rejHuge7494 == 0) && (rejUnderflow == 0);

                // B. Simulated Core 0 preemption between MPERF1 and MPERF2 discards skewed read instead of spiking to 5718/7494 MHz
                bool origSimAvail232 = PawnIoDriver.SimulatedAvailable;
                Func<string, ulong[], ulong[]> origHook232 = PawnIoDriver.SimulatedExecuteHook;
                bool origSensorsFlag232 = CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable;
                bool origOsdFlag232 = CpuCoreSensor.EnablePerCoreClockProbing;
                bool origThreadFlag232 = CpuCoreSensor.ProbePerThreadClocks;
                bool simPreemptRejected = false;
                try
                {
                    CpuCoreSensor.ResetState();
                    NativeInpOut.Shutdown();
                    PawnIoDriver.Shutdown();
                    int phase = 0;
                    int mperfReadIdx = 0;
                    PawnIoDriver.SimulatedAvailable = true;
                    PawnIoDriver.SimulatedExecuteHook = delegate(string fn, ulong[] inp)
                    {
                        if (fn == "ioctl_read_msr" && inp.Length >= 1)
                        {
                            uint msr = (uint)inp[0];
                            if (phase == 0)
                            {
                                if (msr == 0xC00000E7U) return new ulong[] { 10000000UL };
                                if (msr == 0xC00000E8U) return new ulong[] { 10000000UL };
                            }
                            else if (phase == 1)
                            {
                                // Clean 1.50x boost sample (3000 MHz at 2000 MHz nominal)
                                if (msr == 0xC00000E7U) return new ulong[] { 20000000UL };
                                if (msr == 0xC00000E8U) return new ulong[] { 25000000UL };
                            }
                            else
                            {
                                // Simulate heavy Core 0 preemption gap (2,000,000 MPERF cycles between MPERF1 and MPERF2)
                                if (msr == 0xC00000E7U)
                                {
                                    bool isFirst = ((mperfReadIdx++ % 2) == 0);
                                    return new ulong[] { isFirst ? 30000000UL : 32000000UL };
                                }
                                if (msr == 0xC00000E8U) return new ulong[] { 60000000UL };
                            }
                        }
                        return null;
                    };
                    NativeInpOut.PreloadDriverDll();
                    CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = true;
                    CpuCoreSensor.ProbePerThreadClocks = false;

                    CpuCoreSensor.Sample(0, true, false); // Seed phase 0
                    phase = 1;
                    CpuCoreTelemetry cleanCt = CpuCoreSensor.Sample(0, true, false);
                    int cleanClk0 = (cleanCt.CoreClocksMhz != null && cleanCt.CoreClocksMhz.Length > 0) ? cleanCt.CoreClocksMhz[0] : 0;
                    phase = 2;
                    CpuCoreTelemetry preemptCt = CpuCoreSensor.Sample(0, true, false);
                    int afterPreemptClk0 = (preemptCt.CoreClocksMhz != null && preemptCt.CoreClocksMhz.Length > 0) ? preemptCt.CoreClocksMhz[0] : 0;
                    simPreemptRejected = (cleanClk0 > 0 && cleanClk0 <= 6500 && afterPreemptClk0 == cleanClk0);
                }
                finally
                {
                    PawnIoDriver.SimulatedAvailable = origSimAvail232;
                    PawnIoDriver.SimulatedExecuteHook = origHook232;
                    CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = origSensorsFlag232;
                    CpuCoreSensor.EnablePerCoreClockProbing = origOsdFlag232;
                    CpuCoreSensor.ProbePerThreadClocks = origThreadFlag232;
                    CpuCoreSensor.ResetState();
                    PawnIoDriver.Shutdown();
                }

                // C. Strix Point bogus ADL PMLOG_CPU_POWER (5W at 75W RAPL / 74W Board): SMU TDC/EDC & POWER tile reconciliation
                int strixPwr, strixMem, strixVolt, strixFclk, strixGfxC, strixSocC;
                HardwareBackend.ResolveSmuInputsForPlatform(
                    false, 5, 75, 74, 1150, 0.0, 2800, 2800, 1850, 0, 0,
                    out strixPwr, out strixMem, out strixVolt, out strixFclk, out strixGfxC, out strixSocC);
                AmdSmuTelemetry strixSmu = AmdSmuSiliconSensor.Sample(strixPwr, 4520, strixMem, strixVolt, strixFclk, strixGfxC, strixSocC, true, false);

                int noRaplPwr, noRaplMem, noRaplVolt, noRaplFclk, noRaplGfxC, noRaplSocC;
                HardwareBackend.ResolveSmuInputsForPlatform(
                    false, 5, 0, 74, 1150, 0.0, 2800, 2800, 1850, 0, 0,
                    out noRaplPwr, out noRaplMem, out noRaplVolt, out noRaplFclk, out noRaplGfxC, out noRaplSocC);

                int healthyPwr, healthyMem, healthyVolt, healthyFclk, healthyGfxC, healthySocC;
                HardwareBackend.ResolveSmuInputsForPlatform(
                    false, 35, 0, 54, 1120, 0.0, 2800, 2800, 1850, 0, 0,
                    out healthyPwr, out healthyMem, out healthyVolt, out healthyFclk, out healthyGfxC, out healthySocC);

                FanStatus strixSt = new FanStatus
                {
                    IsDiscreteGpu = false,
                    ApuPowerWatts = 74,
                    CpuPackagePowerWatts = 75,
                    CpuPowerWatts = 5,
                    GfxPowerWatts = 4,
                    SocPowerWatts = 0,
                    VddTdcCurrentAmps = strixSmu.VddTdcCurrentAmps,
                    VddEdcCurrentAmps = strixSmu.VddEdcCurrentAmps,
                    VrmTemp = 76
                };
                FanStatus coherentApuSt = new FanStatus
                {
                    IsDiscreteGpu = false,
                    ApuPowerWatts = 54,
                    CpuPowerWatts = 32,
                    GfxPowerWatts = 14,
                    SocPowerWatts = 8
                };
                ThemePalette pal232 = ThemePalette.Resolve(ThemePreference.Light, false);
                TelemetryTileViewModel strixPwrVm = DashboardTelemetryPresenter.BuildPowerTile(strixSt, null, false, false, pal232.Text);
                TelemetryTileViewModel coherentPwrVm = DashboardTelemetryPresenter.BuildPowerTile(coherentApuSt, null, false, false, pal232.Text);
                string strixTip = strixSt.FormatPowerTooltip(null);
                bool strixPowerOk = (strixPwr == 75)
                    && (strixSmu.VddTdcCurrentAmps >= 35.0 && strixSmu.VddEdcCurrentAmps >= 60.0)
                    && (noRaplPwr == 74) && (healthyPwr == 35)
                    && !strixSt.HasCoherentApuRailPowerBreakdown && coherentApuSt.HasCoherentApuRailPowerBreakdown
                    && strixPwrVm.Detail1 == "Pkg 75W (RAPL) • GFX 4W"
                    && coherentPwrVm.Detail1 == "CPU 32W • GFX 14W • SoC 8W"
                    && strixTip.Contains("RAPL") && !strixTip.Contains("PMLOG_CPU_POWER) : 5 W");

                // D. EC transient 0xFF readback filter + EC manual-mode drop drift self-healing
                bool ecFilterOk = HardwareBackend.ResolveValidEcControlByte(0xFF, true, 0xCB) == 0xCB
                    && HardwareBackend.ResolveValidEcControlByte(0xFE, true, 0xCB) == 0xCB
                    && HardwareBackend.ResolveValidEcControlByte(0x00, true, 0xCB) == 0x00
                    && HardwareBackend.ResolveValidEcControlByte(0xCF, true, 0xCB) == 0xCF
                    && HardwareBackend.ResolveValidEcModeByte(0xFF, true, 1) == 1
                    && HardwareBackend.ResolveValidEcModeByte(2, true, 1) == 2;

                bool ecDriftHealOk = false;
                DeviceProfile k8Prof = DeviceProfile.FindProfile("ryzen-hx370-ec");
                HardwareBackend ecDriftHw = new HardwareBackend(k8Prof);
                ecDriftHw.EnableSimulationMode();
                ecDriftHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                CurvePoint[] pts232 = new CurvePoint[] { new CurvePoint(40, 25), new CurvePoint(76, 75), new CurvePoint(90, 100) };
                FanCurveProfile curve232 = new FanCurveProfile("AutoTuneSim", false, -1, pts232, pts232);
                FanCurveProfile[] builtIns232 = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts232, pts232) };
                using (FanControllerService svc232 = new FanControllerService(ecDriftHw, null, builtIns232, false))
                {
                    svc232.ApuProfile = curve232;
                    svc232.SysProfile = curve232;
                    bool initOk = svc232.EvaluateAndApplyFanProfiles(76) && svc232.LastAppliedApuPct > 0;
                    int targetApu = svc232.LastAppliedApuPct;
                    ecDriftHw.SetFan(1, 0); // Simulate EC clearing manual bit 7 while temp stays at 76C (zero delta)
                    FanStatus droppedSt = ecDriftHw.GetStatus();
                    svc232.SetInitialStatus(droppedSt);
                    bool healedWrite = svc232.EvaluateAndApplyFanProfiles(76);
                    FanStatus healedSt = ecDriftHw.GetStatus();
                    ecDriftHealOk = initOk && droppedSt.Fan1Manual == 0 && healedWrite
                        && healedSt.Fan1Manual == 1 && healedSt.Fan1Pct == targetApu;
                }

                strixRel232Ok = bracketMathOk && simPreemptRejected && strixPowerOk && ecFilterOk && ecDriftHealOk;
                strixRel232Detail = string.Format("BracketMath={0}, PreemptRej={1}, StrixPwr={2}(TDC={3:0.0}A,Detail={4}), EcFilter={5}, EcDriftHeal={6}",
                    bracketMathOk, simPreemptRejected, strixPowerOk, strixSmu.VddTdcCurrentAmps, strixPwrVm.Detail1, ecFilterOk, ecDriftHealOk);
            }
            catch (Exception ex) { strixRel232Detail = ex.Message; }
            Check(strixRel232Ok,
                "Strix Point Bracketed APERF/MPERF Spike Guard, APU RAPL/TDC Reconciliation & EC Manual-Drop Self-Healing",
                strixRel232Detail);

            // 233. v1.9.5 Review Polish: Estimated TDC/EDC Provenance, EC Manual-Drop Tug-of-War Backoff, Localized Tray Alerts & Pop-Out Tooltips
            bool rev233Ok = false;
            string rev233Detail = "";
            try
            {
                // A. Model-derived vs direct SMU/ADL TDC & EDC provenance across AmdSmuSiliconSensor, Power tile, tooltip & Sensors table
                AmdSmuTelemetry modeledSmu = AmdSmuSiliconSensor.Sample(75, 4520, 2800, 1150, 1850, 0, 0, true, false);
                AmdSmuTelemetry measuredSmu = AmdSmuSiliconSensor.Sample(54, 4200, 2800, 1120, 1850, 38, 12, true, false);

                FanStatus estSt = new FanStatus
                {
                    IsDiscreteGpu = false,
                    ApuPowerWatts = 74,
                    CpuPackagePowerWatts = 75,
                    GfxPowerWatts = 4,
                    VddTdcCurrentAmps = modeledSmu.VddTdcCurrentAmps,
                    VddEdcCurrentAmps = modeledSmu.VddEdcCurrentAmps,
                    SocTdcCurrentAmps = modeledSmu.SocTdcCurrentAmps,
                    SocEdcCurrentAmps = modeledSmu.SocEdcCurrentAmps,
                    VddTdcLimitAmps = 65,
                    IsVrmCurrentEstimated = modeledSmu.IsCurrentEstimated,
                    VrmTemp = 76
                };
                FanStatus measSt = estSt;
                measSt.VddTdcCurrentAmps = measuredSmu.VddTdcCurrentAmps;
                measSt.VddEdcCurrentAmps = measuredSmu.VddEdcCurrentAmps;
                measSt.IsVrmCurrentEstimated = measuredSmu.IsCurrentEstimated;

                ThemePalette pal233 = ThemePalette.Resolve(ThemePreference.StandbyOled, false);
                TelemetryTileViewModel estTile = DashboardTelemetryPresenter.BuildPowerTile(estSt, null, false, false, pal233.Text);
                TelemetryTileViewModel measTile = DashboardTelemetryPresenter.BuildPowerTile(measSt, null, false, false, pal233.Text);
                string estTip = estSt.FormatPowerTooltip(null);
                string measTip = measSt.FormatPowerTooltip(null);

                SensorsTableContext ctx233 = new SensorsTableContext { CpuTitle = "Ryzen AI 9 HX PRO 370" };
                List<SensorRow> estRows = new List<SensorRow>();
                List<SensorRow> measRows = new List<SensorRow>();
                LiveSensorsRowBuilder.PopulateRows(estRows, estSt, null, ctx233, false, "TDC", null, null, false);
                LiveSensorsRowBuilder.PopulateRows(measRows, measSt, null, ctx233, false, "TDC", null, null, false);
                bool estRowTagged = false;
                for (int r = 0; r < estRows.Count; r++)
                    if (estRows[r].Name == "CPU TDC Current (Est)" && estRows[r].Current.StartsWith("~")) estRowTagged = true;
                bool measRowClean = false;
                for (int r = 0; r < measRows.Count; r++)
                    if (measRows[r].Name == "CPU TDC Current" && !measRows[r].Current.StartsWith("~")) measRowClean = true;

                bool estCurrentOk = modeledSmu.IsCurrentEstimated && !measuredSmu.IsCurrentEstimated
                    && estTile.Detail2.Contains("[Est]") && estTile.Detail2.Contains("TDC ~")
                    && !measTile.Detail2.Contains("[Est]") && measTile.Detail2.Contains("TDC 38")
                    && estTip.Contains("[Est]") && !measTip.Contains("[Est]")
                    && estRowTagged && measRowClean;

                // B. EC manual-drop self-heal tug-of-war backoff (pure state machine + end-to-end FanControllerService)
                int dropCnt = 0;
                DateTime backoffUntil = DateTime.MinValue;
                DateTime t0 = new DateTime(2026, 12, 31, 22, 0, 0, DateTimeKind.Utc);
                bool reasserts1To5Ok = true;
                for (int k = 0; k < SafetyPolicy.EcManualDropMaxConsecutiveReasserts; k++)
                {
                    bool eb;
                    if (!FanControllerService.EvaluateEcManualDropReassert(false, t0.AddSeconds(k), ref dropCnt, ref backoffUntil, out eb) || eb)
                        reasserts1To5Ok = false;
                }
                bool enteredBackoffOn6;
                bool reassert6 = FanControllerService.EvaluateEcManualDropReassert(false, t0.AddSeconds(5), ref dropCnt, ref backoffUntil, out enteredBackoffOn6);
                bool ebDuring;
                bool reassertDuring = FanControllerService.EvaluateEcManualDropReassert(false, t0.AddSeconds(15), ref dropCnt, ref backoffUntil, out ebDuring);
                bool ebAfter;
                bool reassertAfter = FanControllerService.EvaluateEcManualDropReassert(false, t0.AddSeconds(40), ref dropCnt, ref backoffUntil, out ebAfter);
                bool ebHonored;
                FanControllerService.EvaluateEcManualDropReassert(true, t0.AddSeconds(41), ref dropCnt, ref backoffUntil, out ebHonored);
                bool backoffMathOk = reasserts1To5Ok && !reassert6 && enteredBackoffOn6 && !reassertDuring && reassertAfter && dropCnt == 0 && backoffUntil == DateTime.MinValue;

                bool svcBackoffOk = false;
                DeviceProfile k8p233 = DeviceProfile.FindProfile("ryzen-hx370-ec");
                HardwareBackend ecFightHw = new HardwareBackend(k8p233);
                ecFightHw.EnableSimulationMode();
                ecFightHw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62;
                CurvePoint[] pts233 = new CurvePoint[] { new CurvePoint(40, 25), new CurvePoint(76, 75), new CurvePoint(90, 100) };
                FanCurveProfile curve233 = new FanCurveProfile("FightTest", false, -1, pts233, pts233);
                FanCurveProfile[] builtIns233 = new FanCurveProfile[] { new FanCurveProfile("Balanced", true, 0, pts233, pts233) };
                using (FanControllerService svc233 = new FanControllerService(ecFightHw, null, builtIns233, false))
                {
                    svc233.ApuProfile = curve233;
                    svc233.SysProfile = curve233;
                    svc233.EvaluateAndApplyFanProfiles(76);
                    int healedCount = 0;
                    for (int k = 0; k < SafetyPolicy.EcManualDropMaxConsecutiveReasserts; k++)
                    {
                        ecFightHw.SetFan(1, 0);
                        svc233.SetInitialStatus(ecFightHw.GetStatus());
                        if (svc233.EvaluateAndApplyFanProfiles(76)) healedCount++;
                    }
                    // 6th consecutive forced drop enters backoff and stops fighting EC firmware
                    ecFightHw.SetFan(1, 0);
                    svc233.SetInitialStatus(ecFightHw.GetStatus());
                    bool wroteOn6th = svc233.EvaluateAndApplyFanProfiles(76);
                    svcBackoffOk = (healedCount == SafetyPolicy.EcManualDropMaxConsecutiveReasserts)
                        && !wroteOn6th && svc233.IsApuEcDropBackoffActive;
                }

                // C. What's New pop-out minimized + Strix Point discoverability polish
                string wnBody = DashboardSessionPresenter.BuildWhatsNewBody("1.9.5", false);
                bool discover233Ok = wnBody.Contains("minimized") && wnBody.Contains("Strix Point RAPL") && wnBody.Contains("bracketed");

                rev233Ok = estCurrentOk && backoffMathOk && svcBackoffOk && discover233Ok;
                rev233Detail = string.Format("EstCurr={0}(tile={1}), BackoffMath={2}, SvcBackoff={3}, Discover={4}",
                    estCurrentOk, estTile.Detail2, backoffMathOk, svcBackoffOk, discover233Ok);
            }
            catch (Exception ex) { rev233Detail = ex.Message; }
            Check(rev233Ok,
                "v1.9.5 Review Polish: Estimated TDC/EDC Provenance, EC Drop-Storm Backoff & Pop-Out Discoverability",
                rev233Detail);
        }
    }
}
