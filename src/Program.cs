using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Microsoft Teams Rooms — Bootable USB OS & Recovery Media Studio v2.0")]
[assembly: AssemblyDescription("Standalone x64 Windows Studio to build Direct Bootable MTR OS USB Keys (Live Portable Appliance) and Official CreateSrsMedia Unattended Installer USB Keys using SRSDeploymentKit 5.7.112.0.")]
[assembly: AssemblyCompany("TeamsRoomsUsbStudio")]
[assembly: AssemblyProduct("TeamsRoomsUsbStudio")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace TeamsRoomsUsbStudio
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (args.Any(a =>
                    a.Equals("--cli", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--status", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--prereqs", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--list-usb", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--list-drivers", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--self-test", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--test-m365", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--verify-usb", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--verify-iso", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--inspect-iso", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--export-scripts", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--build-live-usb", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--build-installer-usb", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--build-iso", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--help", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("-h", StringComparison.OrdinalIgnoreCase)))
                {
                    return RunCli(args);
                }
            }

            try { FreeConsole(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            DiagnosticsAndResilience.RegisterGlobalExceptionHandlers(null);

            try
            {
                Application.Run(new StudioMainForm());
                return 0;
            }
            catch (Exception ex)
            {
                DiagnosticsAndResilience.LogExceptionToDisk("MainStartup", ex);
                var friendly = DiagnosticsAndResilience.TranslateException(ex);
                try
                {
                    MessageBox.Show(
                        friendly.Summary + "\r\n\r\n" + friendly.Remediation + "\r\n\r\nLog: " + DiagnosticsAndResilience.CurrentLogFilePath,
                        friendly.Title,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                catch { }
                return 1;
            }
        }

        private static int RunCli(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }

            if (args.Any(a => a.Equals("--help", StringComparison.OrdinalIgnoreCase) || a.Equals("-h", StringComparison.OrdinalIgnoreCase)))
            {
                PrintHelp();
                return 0;
            }

            bool doStatus = args.Any(a => a.Equals("--status", StringComparison.OrdinalIgnoreCase));
            bool doPrereqs = args.Any(a => a.Equals("--prereqs", StringComparison.OrdinalIgnoreCase));
            bool doListUsb = args.Any(a => a.Equals("--list-usb", StringComparison.OrdinalIgnoreCase));
            bool doListDrivers = args.Any(a => a.Equals("--list-drivers", StringComparison.OrdinalIgnoreCase));
            bool doSelfTest = args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase));
            bool doTestM365 = args.Any(a => a.Equals("--test-m365", StringComparison.OrdinalIgnoreCase));
            bool doBuildLiveUsb = args.Any(a => a.Equals("--build-live-usb", StringComparison.OrdinalIgnoreCase));
            bool doBuildInstUsb = args.Any(a => a.Equals("--build-installer-usb", StringComparison.OrdinalIgnoreCase));
            bool doBuildIso = args.Any(a => a.Equals("--build-iso", StringComparison.OrdinalIgnoreCase));
            bool confirmErase = args.Any(a => a.Equals("--confirm-erase", StringComparison.OrdinalIgnoreCase));
            string verifyUsbStr = GetArgValue(args, "--verify-usb");
            string verifyIsoPath = GetArgValue(args, "--verify-iso");
            string inspectIsoPath = GetArgValue(args, "--inspect-iso");
            string exportScriptsDir = GetArgValue(args, "--export-scripts");

            if (!doStatus && !doPrereqs && !doListUsb && !doListDrivers && !doSelfTest && !doTestM365 &&
                !doBuildLiveUsb && !doBuildInstUsb && !doBuildIso &&
                String.IsNullOrEmpty(verifyUsbStr) && String.IsNullOrEmpty(verifyIsoPath) &&
                String.IsNullOrEmpty(inspectIsoPath) && String.IsNullOrEmpty(exportScriptsDir))
            {
                doStatus = true;
                doPrereqs = true;
                doListUsb = true;
            }

            Console.WriteLine("==========================================================================================");
            Console.WriteLine("  MICROSOFT TEAMS ROOMS — BOOTABLE USB OS & RECOVERY MEDIA STUDIO v2.0 (CLI)");
            Console.WriteLine("==========================================================================================");

            var cfg = BuildConfigFromCliArgs(args);
            int exitCode = 0;

            if (doStatus)
            {
                var r = PrerequisiteAndHostEngine.ScanHostReadiness();
                Console.WriteLine("\n--- Host Readiness & Servicing Tools ---");
                Console.WriteLine("  OS             : {0} (Build {1})", r.OsProductName, r.OsBuild);
                Console.WriteLine("  Administrator  : {0} (Native64Bit={1})", r.IsAdministrator, r.Is64BitProcess);
                Console.WriteLine("  RAM / Free Disk: {0:F2} GB RAM | {1:F2} GB Free", r.TotalRamGB, r.SystemDriveFreeGB);
                Console.WriteLine("  Shared VM Kit  : {0} {1}", r.SharedVmStudioKitFound, r.SharedVmStudioKitFound ? ("(" + r.SharedVmStudioPrereqPath + ")") : "");
                Console.WriteLine("  Imaging Tools  : DISM/BCDBoot/BCDEdit/DiskPart/Reg={0} | Oscdimg={1} | USB Drives={2}",
                    r.DismAndBcdbootAvailable, r.OscdimgAvailable, r.AttachedUsbCount);
                foreach (var c in r.Checks)
                    Console.WriteLine("  [{0,-7}] {1,-42} : {2}", c.Status.ToString().ToUpperInvariant(), c.Name, c.CurrentValue);
            }

            if (doPrereqs)
            {
                var prereqs = PrerequisiteAndHostEngine.ScanPrerequisites();
                Console.WriteLine("\n--- Official MTR Kit & Prerequisites ---");
                foreach (var p in prereqs)
                    Console.WriteLine("  [{0,-7}] {1,-54} | {2}", p.IsPresent ? "READY" : "MISSING", p.Name, p.StatusText);
            }

            if (doListUsb)
            {
                var usbs = UsbDiskEngine.ListEligibleUsbDisks(cfg.AllowVirtualTestDisks);
                Console.WriteLine("\n--- Eligible Non-System USB Drives (Virtual Test Disks: {0}) ---", cfg.AllowVirtualTestDisks);
                if (usbs.Count == 0)
                {
                    Console.WriteLine("  (No eligible non-system USB drives detected. Plug in a USB drive or pass --allow-virtual-usb.)");
                }
                else
                {
                    foreach (var u in usbs)
                        Console.WriteLine("  Disk #{0,-2} | {1,-34} | {2,-19} | {3,6:F1} GB | {4,-12} | {5}",
                            u.DiskNumber,
                            u.FriendlyName.Length > 34 ? u.FriendlyName.Substring(0, 31) + "..." : u.FriendlyName,
                            u.BusType,
                            u.SizeGB,
                            String.IsNullOrEmpty(u.DriveLetters) ? "(unmounted)" : u.DriveLetters,
                            String.IsNullOrEmpty(u.DetectedMtrRole) ? "-" : u.DetectedMtrRole);
                }
            }

            if (doListDrivers)
            {
                var packs = PrerequisiteAndHostEngine.GetOfficialDriverPackCatalog();
                Console.WriteLine("\n--- Official SRSDeploymentKit 5.7.112.0 Certified OEM Driver Packs ---");
                foreach (var d in packs)
                    Console.WriteLine("  {0,-20} | {1}", d.Id, d.ToString());
            }

            if (!String.IsNullOrEmpty(inspectIsoPath))
            {
                Console.WriteLine("\n--- Inspecting Windows ISO Editions: {0} ---", inspectIsoPath);
                var editions = PrerequisiteAndHostEngine.InspectIsoEditions(inspectIsoPath, l => Console.WriteLine("  " + l));
                foreach (var ed in editions)
                    Console.WriteLine("  Index {0} : {1} [EditionId={2}, Version={3}, {4}]", ed.Index, ed.Name, ed.EditionId, ed.Version, ed.SizeText);
            }

            if (doSelfTest)
            {
                Console.WriteLine("\n--- Suite 1: Full System, Kit Signatures, XML DOM, PS AST & Cloud Audit ---");
                try
                {
                    var rep = VerificationAndTestingEngine.RunFullSystemAndPrereqSelfTestAsync(
                        cfg,
                        l => Console.WriteLine("  " + l),
                        (pct, msg) => Console.WriteLine("  [{0,3}%] {1}", pct, msg),
                        CancellationToken.None).GetAwaiter().GetResult();
                    PrintVerificationReport(rep);
                    if (rep.FailCount > 0) exitCode = 2;
                }
                catch (Exception ex)
                {
                    PrintFriendlyCliException("Self-Test Suite", ex);
                    exitCode = 1;
                }
            }

            if (doTestM365)
            {
                Console.WriteLine("\n--- Suite 2: M365 Room Account Pre-Flight (Entra OIDC, MFA/CA & SKU) ---");
                try
                {
                    var rep = VerificationAndTestingEngine.TestM365RoomAccountReadinessAsync(
                        null, cfg.RoomResourceUpn, cfg.RoomResourcePassword,
                        l => Console.WriteLine("  " + l),
                        (pct, msg) => Console.WriteLine("  [{0,3}%] {1}", pct, msg),
                        CancellationToken.None).GetAwaiter().GetResult();
                    PrintVerificationReport(rep);
                }
                catch (Exception ex)
                {
                    PrintFriendlyCliException("M365 Pre-Flight", ex);
                    exitCode = 1;
                }
            }

            if (!String.IsNullOrEmpty(verifyUsbStr))
            {
                int diskNum;
                if (int.TryParse(verifyUsbStr, out diskNum))
                {
                    Console.WriteLine("\n--- Suite 3A: Deep USB Key Forensics Verification (Disk #{0}) ---", diskNum);
                    try
                    {
                        var rep = VerificationAndTestingEngine.VerifyBuiltUsbDiskAsync(
                            diskNum, cfg, l => Console.WriteLine("  " + l), CancellationToken.None).GetAwaiter().GetResult();
                        PrintVerificationReport(rep);
                        if (rep.FailCount > 0) exitCode = 2;
                    }
                    catch (Exception ex)
                    {
                        PrintFriendlyCliException("USB Forensics", ex);
                        exitCode = 1;
                    }
                }
            }

            if (!String.IsNullOrEmpty(verifyIsoPath))
            {
                Console.WriteLine("\n--- Suite 3B: Deep ISO Forensics Verification ({0}) ---", verifyIsoPath);
                try
                {
                    var rep = VerificationAndTestingEngine.VerifyBuiltIsoArtifactAsync(
                        verifyIsoPath, cfg, l => Console.WriteLine("  " + l), CancellationToken.None).GetAwaiter().GetResult();
                    PrintVerificationReport(rep);
                    if (rep.FailCount > 0) exitCode = 2;
                }
                catch (Exception ex)
                {
                    PrintFriendlyCliException("ISO Forensics", ex);
                    exitCode = 1;
                }
            }

            if (!String.IsNullOrEmpty(exportScriptsDir))
            {
                Directory.CreateDirectory(exportScriptsDir);
                File.WriteAllText(Path.Combine(exportScriptsDir, "SkypeSettings.xml"), UsbImageBuilderEngine.GenerateSkypeSettingsXml(cfg), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(exportScriptsDir, "Panther_unattend.xml"), UsbImageBuilderEngine.GenerateLiveUsbPantherUnattendXml(cfg), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(exportScriptsDir, "AutoUnattend.xml"), UsbImageBuilderEngine.GenerateInstallerAutoUnattendXml(cfg), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(exportScriptsDir, "EI.cfg"), UsbImageBuilderEngine.GenerateEiCfg(cfg.IsOemLicensingChannel), Encoding.ASCII);
                File.WriteAllText(Path.Combine(exportScriptsDir, "OEMImaging.ps1"), UsbImageBuilderEngine.GenerateOemImagingHookScript(cfg), new UTF8Encoding(true));
                File.WriteAllText(Path.Combine(exportScriptsDir, "OEMFirstRun.ps1"), UsbImageBuilderEngine.GenerateOemFirstRunHookScript(cfg), new UTF8Encoding(true));
                File.WriteAllText(Path.Combine(exportScriptsDir, "Provision-M365TeamsRoom.ps1"),
                    M365OnboardingEngine.GenerateExchangeAndTeamsOnboardingPs1(cfg.ComputerHostname, cfg.RoomResourceUpn, cfg.RoomResourcePassword, "US", "Microsoft_Teams_Rooms_Basic"),
                    new UTF8Encoding(true));
                Console.WriteLine("\n[EXPORT] Exported all 7 MTR USB XML & PowerShell provisioning files to: {0}", Path.GetFullPath(exportScriptsDir));
            }

            if (doBuildLiveUsb || doBuildInstUsb || doBuildIso)
            {
                if (doBuildLiveUsb) cfg.BuildMode = UsbBuildModeType.DirectBootableUsbOs;
                else if (doBuildInstUsb) cfg.BuildMode = UsbBuildModeType.BootableInstallerUsb;
                else cfg.BuildMode = UsbBuildModeType.BootableUnattendedIso;

                if (cfg.BuildMode != UsbBuildModeType.BootableUnattendedIso)
                {
                    if (cfg.TargetUsbDiskNumber < 0)
                    {
                        Console.Error.WriteLine("\n[ERROR] Specify target USB disk number with --disk <N> (run --cli --list-usb first).");
                        return 1;
                    }
                    if (!confirmErase)
                    {
                        Console.Error.WriteLine("\n[SAFETY] Flashing Disk #{0} will ERASE ALL DATA on that USB drive. Re-run with --confirm-erase to proceed.", cfg.TargetUsbDiskNumber);
                        return 1;
                    }
                }

                Console.WriteLine("\n--- Starting Automated MTR USB Build ({0}) ---", cfg.BuildMode);
                try
                {
                    var res = UsbImageBuilderEngine.ExecuteUsbBuildAsync(
                        cfg,
                        l => Console.WriteLine("  " + l),
                        (pct, msg) => Console.WriteLine("  [{0,3}%] {1}", pct, msg),
                        CancellationToken.None).GetAwaiter().GetResult();

                    Console.WriteLine("\n[SUCCESS] " + res.SummaryMessage);
                    if (!String.IsNullOrEmpty(res.TargetOsOrInstallerDriveRoot))
                        Console.WriteLine("  USB Volume : " + res.TargetOsOrInstallerDriveRoot);
                    if (!String.IsNullOrEmpty(res.IsoPath))
                        Console.WriteLine("  ISO Output : " + res.IsoPath);
                    if (res.PostBuildVerification != null)
                        PrintVerificationReport(res.PostBuildVerification);
                    return 0;
                }
                catch (Exception ex)
                {
                    PrintFriendlyCliException("USB Build", ex);
                    return 1;
                }
            }

            return exitCode;
        }

        private static void PrintVerificationReport(VerificationSuiteReport rep)
        {
            if (rep == null) return;
            Console.WriteLine("\n  +----------------------------------------------------------------------------------------+");
            Console.WriteLine("  | SCORECARD: {0,-75} |", rep.SuiteName.Length > 75 ? rep.SuiteName.Substring(0, 75) : rep.SuiteName);
            Console.WriteLine("  | SCORE    : {0,3}%   (Pass: {1} | Warn: {2} | Fail: {3}){4,34} |",
                rep.ScorePercent, rep.PassCount, rep.WarnCount, rep.FailCount, "");
            Console.WriteLine("  +----------------------------------------------------------------------------------------+");
            foreach (var a in rep.Assertions)
            {
                Console.WriteLine("  [{0,-7}] {1,-14} | {2,-42} | {3}",
                    a.Status.ToString().ToUpperInvariant(),
                    a.Id,
                    a.Title.Length > 42 ? a.Title.Substring(0, 39) + "..." : a.Title,
                    a.MeasuredDetail);
                if (a.Status != CheckStatus.Pass && !String.IsNullOrEmpty(a.Remediation))
                    Console.WriteLine("            -> Guidance: {0}", a.Remediation);
            }
            if (!String.IsNullOrEmpty(rep.ExportedHtmlPath))
                Console.WriteLine("\n  [HTML REPORT] {0}", rep.ExportedHtmlPath);
        }

        private static void PrintFriendlyCliException(string context, Exception ex)
        {
            DiagnosticsAndResilience.LogExceptionToDisk("CLI-" + context, ex);
            var f = DiagnosticsAndResilience.TranslateException(ex);
            Console.Error.WriteLine("\n[ERROR - {0}] {1}{2}", context, f.Title,
                String.IsNullOrEmpty(f.ErrorCode) ? "" : (" (" + f.ErrorCode + ")"));
            Console.Error.WriteLine("  Summary     : " + f.Summary);
            if (!String.IsNullOrEmpty(f.Remediation))
                Console.Error.WriteLine("  Remediation : " + f.Remediation);
            Console.Error.WriteLine("  Session Log : " + DiagnosticsAndResilience.CurrentLogFilePath);
        }

        private static UsbMtrBuildConfig BuildConfigFromCliArgs(string[] args)
        {
            var cfg = new UsbMtrBuildConfig();
            cfg.WindowsIsoPath = PrerequisiteAndHostEngine.FindDefaultWindowsIso();
            cfg.AllowVirtualTestDisks = args.Any(a => a.Equals("--allow-virtual-usb", StringComparison.OrdinalIgnoreCase));
            cfg.BypassWin11HardwareChecks = args.Any(a => a.Equals("--bypass-hw-check", StringComparison.OrdinalIgnoreCase));

            string diskStr = GetArgValue(args, "--disk");
            int diskNum;
            if (!String.IsNullOrEmpty(diskStr) && int.TryParse(diskStr, out diskNum))
                cfg.TargetUsbDiskNumber = diskNum;

            string host = GetArgValue(args, "--hostname");
            if (!String.IsNullOrEmpty(host)) cfg.ComputerHostname = UsbImageBuilderEngine.SanitizeHostname(host);

            string iso = GetArgValue(args, "--iso");
            if (!String.IsNullOrEmpty(iso)) cfg.WindowsIsoPath = iso;

            string idxStr = GetArgValue(args, "--index");
            int idx;
            if (!String.IsNullOrEmpty(idxStr) && int.TryParse(idxStr, out idx)) cfg.WimEditionIndex = idx;

            string outDir = GetArgValue(args, "--out-dir");
            if (!String.IsNullOrEmpty(outDir)) cfg.OutputDirectory = outDir;

            string drvPack = GetArgValue(args, "--driver-pack");
            if (!String.IsNullOrEmpty(drvPack)) cfg.SelectedDriverPackId = drvPack;

            string drvDir = GetArgValue(args, "--drivers-dir");
            if (!String.IsNullOrEmpty(drvDir)) cfg.CustomDriverFolderPath = drvDir;

            string upn = GetArgValue(args, "--room-upn");
            string pwd = GetArgValue(args, "--room-pass");
            if (!String.IsNullOrEmpty(upn))
            {
                cfg.EnableZeroTouchM365SignIn = true;
                cfg.RoomResourceUpn = upn;
                cfg.ExchangeAddress = upn;
                cfg.DomainUsername = upn;
                cfg.RoomResourcePassword = pwd ?? "";
            }

            return cfg;
        }

        private static string GetArgValue(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        private static void PrintHelp()
        {
            Console.WriteLine();
            Console.WriteLine("Microsoft Teams Rooms — Bootable USB OS & Recovery Media Studio v2.0");
            Console.WriteLine("Usage:");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe                                          Launch Interactive Dark Fluent GUI");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --status --prereqs --list-usb      Check Host, Kit & Attached USB Drives");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --list-drivers                     List 17 Official OEM MTR Driver Packs");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --self-test                        Run Full Signature, WIM, XML/AST & Cloud Audit");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --verify-usb <diskNum>             Run Deep Boot & Rigel Forensics on USB Disk");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --export-scripts <folder>          Export SkypeSettings, Unattend & PS1 scripts");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --build-live-usb --disk <N> --confirm-erase");
            Console.WriteLine("                                                                   Install Direct Bootable MTR OS onto USB Key");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --build-installer-usb --disk <N> --confirm-erase");
            Console.WriteLine("                                                                   Create CreateSrsMedia Unattended Installer USB");
            Console.WriteLine("  TeamsRoomsUsbStudio.exe --cli --build-iso [options]              Build Bootable Unattended MTR ISO");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --disk <N>             Target USB Disk Number (from --list-usb)");
            Console.WriteLine("  --confirm-erase        Required safety flag acknowledging target USB wipe");
            Console.WriteLine("  --allow-virtual-usb    Include mounted Virtual Test USB disks (.vhdx)");
            Console.WriteLine("  --hostname <name>      MTR Windows Hostname (<=15 chars, default: MTR-USBROOM01)");
            Console.WriteLine("  --driver-pack <id>     Official OEM driver pack ID (from --list-drivers)");
            Console.WriteLine("  --drivers-dir <path>   Custom local folder containing .inf hardware drivers");
            Console.WriteLine("  --iso <path>           Windows 11 Enterprise ISO (auto-detected from shared/local Prerequisites)");
            Console.WriteLine("  --index <n>            WIM Edition Index (default: 1)");
            Console.WriteLine("  --room-upn <email>     M365 Room Resource UPN for zero-touch SkypeSettings.xml");
            Console.WriteLine("  --room-pass <pwd>      M365 Room Resource password");
        }
    }
}
