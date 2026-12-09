#if !SDK_BUILD
using System.Reflection;
using System.Runtime.InteropServices;

#if INCLUDE_SELF_TESTS
[assembly: AssemblyTitle("MiniFanControl CLI & Service Helper")]
[assembly: AssemblyDescription("MiniFanControl Hardware Diagnostic CLI, Background Service & Watchdog Helper")]
#else
[assembly: AssemblyTitle("MiniFanControl")]
[assembly: AssemblyDescription("MiniFanControl - Native EC & Super I/O Fan Control Utility for AMD Ryzen Mini PCs")]
#endif
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("Christian Kaiser")]
[assembly: AssemblyProduct("MiniFanControl")]
[assembly: AssemblyCopyright("Copyright (c) Christian Kaiser. MIT License.")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("1.6.1.0")]
[assembly: AssemblyFileVersion("1.6.1.0")]
[assembly: AssemblyInformationalVersion("1.6.1")]
#endif
