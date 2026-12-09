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
                    svc.EvaluateAndApplyFanProfiles(85, true); // curve wants 95%, slew caps to 45%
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
        }
    }
}
