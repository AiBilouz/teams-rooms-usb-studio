using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace TeamsRoomsUsbStudio
{
    public static class PrerequisiteAndHostEngine
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                this.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static string StudioRootDir
        {
            get
            {
                try
                {
                    string asmLoc = typeof(PrerequisiteAndHostEngine).Assembly.Location;
                    if (!String.IsNullOrEmpty(asmLoc))
                    {
                        string dir = Path.GetDirectoryName(asmLoc);
                        if (!String.IsNullOrEmpty(dir))
                            return dir.TrimEnd('\\');
                    }
                }
                catch { }
                return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            }
        }

        public static string PrerequisitesDir
        {
            get
            {
                string dir = Path.Combine(StudioRootDir, "Prerequisites");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        public static string DriverPacksDir
        {
            get
            {
                // Keep driver extraction path short to prevent 260-char MAX_PATH errors when running from Downloads
                string dir = PrerequisitesDir.Length > 55
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MtrUsb", "DriverPacks")
                    : Path.Combine(PrerequisitesDir, "DriverPacks");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        /// <summary>
        /// Auto-discovers sibling TeamsRoomsVMStudio\Prerequisites so both Studios seamlessly share
        /// the exact same SRSDeploymentKit-5.7.112.0.msi, Windows 11 ISO, ManagedRoomsInstaller.msi,
        /// oscdimg.exe, and optional peripherals without duplicating 9+ GB on disk.
        /// </summary>
        public static string SharedVmStudioPrerequisitesDir
        {
            get
            {
                try
                {
                    DirectoryInfo parent = Directory.GetParent(StudioRootDir);
                    if (parent != null)
                    {
                        string sibling = Path.Combine(parent.FullName, "TeamsRoomsVMStudio", "Prerequisites");
                        if (Directory.Exists(sibling))
                            return sibling;
                    }
                }
                catch { }
                return "";
            }
        }

        public static string ResolvePrerequisiteFile(string relativePath, out bool isSharedFromVmStudio)
        {
            isSharedFromVmStudio = false;
            string local = Path.Combine(PrerequisitesDir, relativePath);
            if (File.Exists(local))
                return local;

            string sharedDir = SharedVmStudioPrerequisitesDir;
            if (!String.IsNullOrEmpty(sharedDir))
            {
                string shared = Path.Combine(sharedDir, relativePath);
                if (File.Exists(shared))
                {
                    isSharedFromVmStudio = true;
                    return shared;
                }
            }
            return local;
        }

        public static string ResolvePrerequisiteDirectory(string relativeSubDir, out bool isSharedFromVmStudio)
        {
            isSharedFromVmStudio = false;
            string local = Path.Combine(PrerequisitesDir, relativeSubDir);
            if (Directory.Exists(local))
                return local;

            string sharedDir = SharedVmStudioPrerequisitesDir;
            if (!String.IsNullOrEmpty(sharedDir))
            {
                string shared = Path.Combine(sharedDir, relativeSubDir);
                if (Directory.Exists(shared))
                {
                    isSharedFromVmStudio = true;
                    return shared;
                }
            }
            return local;
        }

        public static bool IsCurrentProcessAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static List<IsoCatalogEntry> GetOfficialIsoCatalog()
        {
            return new List<IsoCatalogEntry>
            {
                new IsoCatalogEntry
                {
                    Id = "win11-ent-eval-enus",
                    DisplayName = "Windows 11 Enterprise Evaluation (x64 GA)",
                    Language = "en-US",
                    FwLinkUrl = "https://go.microsoft.com/fwlink/?LinkId=2382600&clcid=0x409&culture=en-us&country=us",
                    SuggestedFileName = "Win11_Enterprise_Eval_x64_en-us.iso",
                    ApproxSizeLabel = "~7.66 GB"
                },
                new IsoCatalogEntry
                {
                    Id = "win11-ent-eval-frfr",
                    DisplayName = "Windows 11 Enterprise Evaluation (x64 GA)",
                    Language = "fr-FR",
                    FwLinkUrl = "https://go.microsoft.com/fwlink/?LinkId=2382602&clcid=0x409&culture=en-us&country=us",
                    SuggestedFileName = "Win11_Enterprise_Eval_x64_fr-fr.iso",
                    ApproxSizeLabel = "~7.67 GB"
                },
                new IsoCatalogEntry
                {
                    Id = "win11-ent-eval-engb",
                    DisplayName = "Windows 11 Enterprise Evaluation (x64 GA)",
                    Language = "en-GB",
                    FwLinkUrl = "https://go.microsoft.com/fwlink/?LinkId=2382700&clcid=0x409&culture=en-us&country=us",
                    SuggestedFileName = "Win11_Enterprise_Eval_x64_en-gb.iso",
                    ApproxSizeLabel = "~7.67 GB"
                },
                new IsoCatalogEntry
                {
                    Id = "win11-ent-eval-dede",
                    DisplayName = "Windows 11 Enterprise Evaluation (x64 GA)",
                    Language = "de-DE",
                    FwLinkUrl = "https://go.microsoft.com/fwlink/?LinkId=2382603&clcid=0x409&culture=en-us&country=us",
                    SuggestedFileName = "Win11_Enterprise_Eval_x64_de-de.iso",
                    ApproxSizeLabel = "~7.72 GB"
                },
                new IsoCatalogEntry
                {
                    Id = "win11-ltsc-eval-enus",
                    DisplayName = "Windows 11 Enterprise LTSC 2024 Evaluation (Build 26100)",
                    Language = "en-US",
                    FwLinkUrl = "https://go.microsoft.com/fwlink/?linkid=2289029&clcid=0x409&culture=en-us&country=us",
                    SuggestedFileName = "Win11_LTSC_26100_Eval_x64_en-us.iso",
                    ApproxSizeLabel = "~4.76 GB"
                }
            };
        }

        /// <summary>
        /// Complete Official Microsoft SRSDeploymentKit 5.7.112.0 Certified OEM Driver Pack Catalog
        /// directly matching Provisioning\11_25H2\config.json FWLinks.
        /// </summary>
        public static List<OemDriverPackEntry> GetOfficialDriverPackCatalog()
        {
            var packs = new List<OemDriverPackEntry>
            {
                new OemDriverPackEntry
                {
                    Id = "none",
                    Vendor = "Generic",
                    ModelName = "No OEM Driver Pack (Use Windows Inbox / Custom Folder)",
                    DisplayName = "None — Generic UEFI x64 PC / Use Custom Local Drivers",
                    IsNoneOption = true,
                    CacheFolderName = ""
                },
                new OemDriverPackEntry
                {
                    Id = "logitech-lognuc15",
                    Vendor = "Logitech",
                    ModelName = "TEAMS-LOGNUC15CRKV7",
                    DisplayName = "Logitech — TEAMS-LOGNUC15CRKV7",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?LinkId=2378511" },
                    CacheFolderName = "logitech-lognuc15"
                },
                new OemDriverPackEntry
                {
                    Id = "logitech-nuc13",
                    Vendor = "Logitech",
                    ModelName = "NUC13L3Kv5",
                    DisplayName = "Logitech — NUC13L3Kv5",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?LinkId=2362065" },
                    CacheFolderName = "logitech-nuc13"
                },
                new OemDriverPackEntry
                {
                    Id = "logitech-entry",
                    Vendor = "Logitech",
                    ModelName = "Entry-Level Small Room Solution",
                    DisplayName = "Logitech — Entry-Level Small Room Solution",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?LinkId=2377859" },
                    CacheFolderName = "logitech-entry"
                },
                new OemDriverPackEntry
                {
                    Id = "lenovo-tiny",
                    Vendor = "Lenovo",
                    ModelName = "ThinkSmart Tiny Kit",
                    DisplayName = "Lenovo — ThinkSmart Tiny Kit",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2321824" },
                    CacheFolderName = "lenovo-tiny"
                },
                new OemDriverPackEntry
                {
                    Id = "lenovo-onepro",
                    Vendor = "Lenovo",
                    ModelName = "ThinkSmart One Pro",
                    DisplayName = "Lenovo — ThinkSmart One Pro",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2342112" },
                    CacheFolderName = "lenovo-onepro"
                },
                new OemDriverPackEntry
                {
                    Id = "poly-g9plus",
                    Vendor = "HP / Poly",
                    ModelName = "Poly Studio G9 Plus",
                    DisplayName = "HP / Poly — Poly Studio G9 Plus",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2270155" },
                    CacheFolderName = "poly-g9plus"
                },
                new OemDriverPackEntry
                {
                    Id = "hp-presence",
                    Vendor = "HP",
                    ModelName = "HP Presence Mini Conferencing PC",
                    DisplayName = "HP — HP Presence Mini Conferencing PC",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2198256" },
                    CacheFolderName = "hp-presence"
                },
                new OemDriverPackEntry
                {
                    Id = "yealink-mcore4",
                    Vendor = "Yealink",
                    ModelName = "Yealink MCore 4",
                    DisplayName = "Yealink — Yealink MCore 4",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2341524" },
                    CacheFolderName = "yealink-mcore4"
                },
                new OemDriverPackEntry
                {
                    Id = "crestron-cc110",
                    Vendor = "Crestron",
                    ModelName = "Crestron Collab Compute 110/120",
                    DisplayName = "Crestron — Crestron Collab Compute 110/120",
                    DownloadUrls = new List<string>
                    {
                        "https://go.microsoft.com/fwlink/?LinkId=2378414",
                        "https://go.microsoft.com/fwlink/?LinkId=2378315"
                    },
                    CacheFolderName = "crestron-cc110"
                },
                new OemDriverPackEntry
                {
                    Id = "msft-surfacehub",
                    Vendor = "Microsoft",
                    ModelName = "Surface Hub",
                    DisplayName = "Microsoft — Surface Hub",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2257138" },
                    CacheFolderName = "msft-surfacehub"
                },
                new OemDriverPackEntry
                {
                    Id = "shure-intellimix",
                    Vendor = "Shure",
                    ModelName = "Shure Intellimix Room Kit",
                    DisplayName = "Shure — Shure Intellimix Room Kit",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2310474" },
                    CacheFolderName = "shure-intellimix"
                },
                new OemDriverPackEntry
                {
                    Id = "maxhub-xcore",
                    Vendor = "MAXHUB",
                    ModelName = "XCore Kit",
                    DisplayName = "MAXHUB — XCore Kit",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2256959" },
                    CacheFolderName = "maxhub-xcore"
                },
                new OemDriverPackEntry
                {
                    Id = "maxhub-xcorepro",
                    Vendor = "MAXHUB",
                    ModelName = "XCore Kit Pro",
                    DisplayName = "MAXHUB — XCore Kit Pro",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2270345" },
                    CacheFolderName = "maxhub-xcorepro"
                },
                new OemDriverPackEntry
                {
                    Id = "maxhub-xboardv7",
                    Vendor = "MAXHUB",
                    ModelName = "XBoard V7 Teams Room",
                    DisplayName = "MAXHUB — XBoard V7 Teams Room",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2321906" },
                    CacheFolderName = "maxhub-xboardv7"
                },
                new OemDriverPackEntry
                {
                    Id = "maxhub-xbarw70",
                    Vendor = "MAXHUB",
                    ModelName = "XBar W70 Kit",
                    DisplayName = "MAXHUB — XBar W70 Kit",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2335856" },
                    CacheFolderName = "maxhub-xbarw70"
                },
                new OemDriverPackEntry
                {
                    Id = "viewsonic-trs10",
                    Vendor = "ViewSonic",
                    ModelName = "ViewSonic TeamJoin TRS10",
                    DisplayName = "ViewSonic — TeamJoin TRS10",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?linkid=2276790" },
                    CacheFolderName = "viewsonic-trs10"
                },
                new OemDriverPackEntry
                {
                    Id = "qsys-roomsuite",
                    Vendor = "Q-SYS",
                    ModelName = "Q-SYS RoomSuite Collaboration Bar",
                    DisplayName = "Q-SYS — RoomSuite Collaboration Bar",
                    DownloadUrls = new List<string> { "https://go.microsoft.com/fwlink/?LinkId=2378512" },
                    CacheFolderName = "qsys-roomsuite"
                }
            };

            foreach (var p in packs)
            {
                if (!p.IsNoneOption && !String.IsNullOrEmpty(p.CacheFolderName))
                {
                    string dir = Path.Combine(DriverPacksDir, p.CacheFolderName);
                    p.LocalExtractedPath = dir;
                    if (Directory.Exists(dir))
                    {
                        try
                        {
                            p.IsCachedLocally = Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories).Length > 0;
                        }
                        catch { }
                    }
                }
            }

            return packs;
        }

        public static List<OemHardwarePreset> GetOemHardwarePresets()
        {
            return new List<OemHardwarePreset>
            {
                new OemHardwarePreset
                {
                    Id = "generic-usb-pc",
                    DisplayName = "Generic Physical PC / Intel NUC / Lab Compute (USB Boot)",
                    Manufacturer = "Microsoft Corporation",
                    Model = "Teams Rooms Portable USB Compute",
                    DefaultDriverPackId = "none",
                    VirtualCameraName = "Teams Room Virtual Camera",
                    DualScreenDefault = false
                },
                new OemHardwarePreset
                {
                    Id = "logitech-lognuc15",
                    DisplayName = "Logitech Rally Bar + LOGNUC15 Compute",
                    Manufacturer = "Logitech",
                    Model = "TEAMS-LOGNUC15CRKV7",
                    DefaultDriverPackId = "logitech-lognuc15",
                    VirtualCameraName = "Logitech Rally Bar Virtual Camera",
                    DualScreenDefault = false
                },
                new OemHardwarePreset
                {
                    Id = "lenovo-thinksmart",
                    DisplayName = "Lenovo ThinkSmart Tiny / Core Kit",
                    Manufacturer = "LENOVO",
                    Model = "ThinkSmart Tiny Kit",
                    DefaultDriverPackId = "lenovo-tiny",
                    VirtualCameraName = "Lenovo ThinkSmart Cam Virtual",
                    DualScreenDefault = false
                },
                new OemHardwarePreset
                {
                    Id = "poly-g9",
                    DisplayName = "HP Poly Studio G9 Plus Room Kit",
                    Manufacturer = "HP / Poly",
                    Model = "Poly Studio G9 Plus",
                    DefaultDriverPackId = "poly-g9plus",
                    VirtualCameraName = "Poly Studio E70 Virtual Camera",
                    DualScreenDefault = true
                },
                new OemHardwarePreset
                {
                    Id = "yealink-mcore4",
                    DisplayName = "Yealink MCore 4 + MTouch Plus",
                    Manufacturer = "Yealink",
                    Model = "Yealink MCore 4",
                    DefaultDriverPackId = "yealink-mcore4",
                    VirtualCameraName = "Yealink UVC86 Virtual Camera",
                    DualScreenDefault = false
                },
                new OemHardwarePreset
                {
                    Id = "crestron-flex",
                    DisplayName = "Crestron Flex Collab Compute 110/120",
                    Manufacturer = "Crestron Electronics",
                    Model = "Collab Compute 120",
                    DefaultDriverPackId = "crestron-cc110",
                    VirtualCameraName = "Crestron Huddly IQ Virtual Camera",
                    DualScreenDefault = false
                },
                new OemHardwarePreset
                {
                    Id = "hp-presence",
                    DisplayName = "HP Presence Mini Conferencing PC",
                    Manufacturer = "HP",
                    Model = "HP Presence Mini Conferencing PC",
                    DefaultDriverPackId = "hp-presence",
                    VirtualCameraName = "HP Presence Room Camera",
                    DualScreenDefault = false
                }
            };
        }

        public static List<PrerequisiteItem> ScanPrerequisites()
        {
            var list = new List<PrerequisiteItem>
            {
                new PrerequisiteItem
                {
                    Id = "createsrsmedia",
                    Name = "CreateSrsMedia.ps1 (Official MTR Script)",
                    Category = "Microsoft Official",
                    Version = "1.10.0",
                    DownloadUrl = "https://go.microsoft.com/fwlink/?linkid=867842",
                    LocalRelativePath = "CreateSrsMedia.ps1",
                    ExpectedMinBytes = 50000,
                    Description = "Official Microsoft SRSv2 / Teams Rooms USB media creation script (Authenticode signed)."
                },
                new PrerequisiteItem
                {
                    Id = "srsdeploymentkit",
                    Name = "SRSDeploymentKit-5.7.112.0.msi (Teams Rooms App & Rigel)",
                    Category = "Microsoft Official",
                    Version = "5.7.112.0",
                    DownloadUrl = "https://go.microsoft.com/fwlink/?linkid=851168",
                    LocalRelativePath = "SRSDeploymentKit-5.7.112.0.msi",
                    ExpectedMinBytes = 350000000,
                    Description = "Contains Microsoft.SkypeRoomSystem 5.7.112.0 Appx, New Teams 2.1 Rooms MSIX, 11_25H2 Provisioning & OEM Driver Catalog."
                },
                new PrerequisiteItem
                {
                    Id = "pmpagent",
                    Name = "ManagedRoomsInstaller.msi (Pro Management Portal Agent)",
                    Category = "M365 Cloud Mgmt",
                    Version = "Latest Release",
                    DownloadUrl = "https://aka.ms/serviceportalagentmsi",
                    LocalRelativePath = "ManagedRoomsInstaller.msi",
                    ExpectedMinBytes = 200000000,
                    IsArchiveExtract = true,
                    Description = "Enrolls and monitors the USB-booted Teams Room in portal.rooms.microsoft.com."
                },
                new PrerequisiteItem
                {
                    Id = "oscdimg",
                    Name = "Windows ADK Oscdimg & UEFI Boot Sectors (Optional ISO Mode)",
                    Category = "Imaging Tools",
                    Version = "Windows ADK 10/11",
                    DownloadUrl = "https://go.microsoft.com/fwlink/?linkid=2289980",
                    LocalRelativePath = "oscdimg.exe",
                    ExpectedMinBytes = 100000,
                    IsOptionalComponent = true,
                    Description = "Required only if mastering a standalone Bootable MTR ISO for Rufus/Ventoy."
                },
                new PrerequisiteItem
                {
                    Id = "vbcable",
                    Name = "VB-Audio Virtual Cable (Optional Lab PC Audio)",
                    Category = "Optional Lab Drivers",
                    Version = "Pack 45 (x64)",
                    DownloadUrl = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip",
                    LocalRelativePath = @"VBCABLE\VBCABLE_Setup_x64.exe",
                    ExpectedMinBytes = 500000,
                    IsArchiveExtract = true,
                    IsOptionalComponent = true,
                    Description = "Optional virtual speaker/mic driver when booting MTR USB on a headless lab PC with no room audio hardware."
                },
                new PrerequisiteItem
                {
                    Id = "unitycapture",
                    Name = "DirectShow Virtual Camera (Optional Lab PC Cam)",
                    Category = "Optional Lab Drivers",
                    Version = "x64 Filter",
                    DownloadUrl = "https://github.com/schellingb/UnityCapture/archive/refs/heads/master.zip",
                    LocalRelativePath = @"UnityCapture\UnityCaptureFilter64.dll",
                    ExpectedMinBytes = 100000,
                    IsArchiveExtract = true,
                    IsOptionalComponent = true,
                    Description = "Optional virtual camera filter when booting MTR USB on a test PC with no physical USB webcam."
                },
                new PrerequisiteItem
                {
                    Id = "win11iso",
                    Name = "Windows 11 Enterprise Evaluation ISO (x64 EN-US)",
                    Category = "Base OS Media",
                    Version = "Enterprise x64",
                    DownloadUrl = "https://go.microsoft.com/fwlink/?LinkId=2382600&clcid=0x409&culture=en-us&country=us",
                    LocalRelativePath = "Win11_Enterprise_Eval_x64_en-us.iso",
                    ExpectedMinBytes = 4000000000L,
                    IsOptionalIso = true,
                    Description = "Official Windows 11 Enterprise x64 ISO (or supply your own VLSC / IoT Enterprise OEM ISO)."
                }
            };

            foreach (var item in list)
            {
                bool isShared;
                string resolved = ResolvePrerequisiteFile(item.LocalRelativePath, out isShared);

                if (item.Id == "oscdimg" && !File.Exists(resolved))
                {
                    string adkPath = @"C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe";
                    if (File.Exists(adkPath))
                    {
                        resolved = adkPath;
                        isShared = false;
                    }
                }

                item.FullLocalPath = resolved;
                item.IsSharedFromVmStudio = isShared;

                if (File.Exists(item.FullLocalPath))
                {
                    var fi = new FileInfo(item.FullLocalPath);
                    item.ActualBytes = fi.Length;
                    item.IsPresent = fi.Length >= item.ExpectedMinBytes;
                    if (item.IsPresent)
                    {
                        item.StatusText = isShared
                            ? String.Format("Shared Kit ({0})", FormatBytes(fi.Length))
                            : String.Format("Ready ({0})", FormatBytes(fi.Length));
                    }
                    else
                    {
                        item.StatusText = String.Format("Incomplete ({0})", FormatBytes(fi.Length));
                    }
                }
                else
                {
                    string dlTmp = Path.Combine(PrerequisitesDir, item.LocalRelativePath) + ".downloading";
                    if (File.Exists(dlTmp))
                    {
                        long partial = new FileInfo(dlTmp).Length;
                        item.IsPresent = false;
                        item.ActualBytes = partial;
                        item.StatusText = String.Format("Downloading ({0})...", FormatBytes(partial));
                    }
                    else
                    {
                        item.IsPresent = false;
                        item.ActualBytes = 0;
                        item.StatusText = item.IsOptionalIso
                            ? "Not Downloaded (Or Use Custom ISO)"
                            : (item.IsOptionalComponent ? "Optional - Click Download" : "Missing - Click Download");
                    }
                }
            }

            return list;
        }

        public static string FindDefaultWindowsIso()
        {
            string[] searchDirs = new[] { PrerequisitesDir, SharedVmStudioPrerequisitesDir };
            foreach (string dir in searchDirs)
            {
                if (String.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                string pIso = Path.Combine(dir, "Win11_Enterprise_Eval_x64_en-us.iso");
                if (File.Exists(pIso) && new FileInfo(pIso).Length > 4000000000L)
                    return pIso;

                try
                {
                    var anyIso = Directory.GetFiles(dir, "*.iso", SearchOption.TopDirectoryOnly)
                        .Select(f => new FileInfo(f))
                        .Where(fi => fi.Length > 3000000000L)
                        .OrderByDescending(fi => fi.LastWriteTimeUtc)
                        .FirstOrDefault();
                    if (anyIso != null)
                        return anyIso.FullName;
                }
                catch { }
            }
            return "";
        }

        public static HostReadinessReport ScanHostReadiness()
        {
            var report = new HostReadinessReport();
            report.IsAdministrator = IsCurrentProcessAdmin();
            report.Is64BitProcess = (IntPtr.Size == 8);

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (key != null)
                    {
                        string prod = Convert.ToString(key.GetValue("ProductName", "Windows"));
                        string build = Convert.ToString(key.GetValue("CurrentBuildNumber", ""));
                        string ubr = Convert.ToString(key.GetValue("UBR", ""));
                        report.OsProductName = prod;
                        report.OsBuild = String.IsNullOrEmpty(ubr) ? build : String.Format("{0}.{1}", build, ubr);
                    }
                }
            }
            catch { }

            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem))
                    report.TotalRamGB = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 2);
            }
            catch { }

            try
            {
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                DriveInfo di = new DriveInfo(sysRoot);
                report.SystemDriveFreeGB = Math.Round(di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0), 2);
            }
            catch { }

            string sysDir = Environment.SystemDirectory;
            report.DismAndBcdbootAvailable =
                File.Exists(Path.Combine(sysDir, "dism.exe")) &&
                File.Exists(Path.Combine(sysDir, "bcdboot.exe")) &&
                File.Exists(Path.Combine(sysDir, "bcdedit.exe")) &&
                File.Exists(Path.Combine(sysDir, "diskpart.exe")) &&
                File.Exists(Path.Combine(sysDir, "reg.exe"));

            bool sharedOsc;
            string resolvedOsc = ResolvePrerequisiteFile("oscdimg.exe", out sharedOsc);
            string adkOsc = @"C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe";
            report.OscdimgAvailable = File.Exists(resolvedOsc) || File.Exists(adkOsc);

            report.SharedVmStudioPrereqPath = SharedVmStudioPrerequisitesDir;
            report.SharedVmStudioKitFound = !String.IsNullOrEmpty(report.SharedVmStudioPrereqPath) &&
                File.Exists(Path.Combine(report.SharedVmStudioPrereqPath, "SRSDeploymentKit-5.7.112.0.msi"));

            string psProbe = @"
$ErrorActionPreference = 'SilentlyContinue'
$exoMod = [bool](Get-Module -ListAvailable ExchangeOnlineManagement)
$usbs = @(Get-Disk | Where-Object { $_.BusType -eq 'USB' -and -not $_.IsSystem -and -not $_.IsBoot })
Write-Output ""EXOMOD=$exoMod""
Write-Output (""USBCOUNT="" + $usbs.Count)
";
            string psOut = RunPowerShellCapture(psProbe, 12000);
            foreach (string rawLine in psOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("EXOMOD="))
                    report.ExchangeModuleInstalled = line.Substring(7).Equals("True", StringComparison.OrdinalIgnoreCase);
                else if (line.StartsWith("USBCOUNT="))
                {
                    int cnt;
                    if (int.TryParse(line.Substring(9), out cnt))
                        report.AttachedUsbCount = cnt;
                }
            }

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "Security",
                Name = "Administrator Elevation & Native x64",
                Status = (report.IsAdministrator && report.Is64BitProcess) ? CheckStatus.Pass : CheckStatus.Fail,
                CurrentValue = String.Format("Admin={0} | Native64Bit={1}", report.IsAdministrator, report.Is64BitProcess),
                Recommendation = report.IsAdministrator
                    ? "Ready for physical USB DiskPart, DISM offline servicing, Registry hive hardening & BCDBoot."
                    : "Relaunch TeamsRoomsUsbStudio.exe as Administrator."
            });

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "Host OS",
                Name = "Windows Servicing Stack (DISM Engine)",
                Status = CheckStatus.Pass,
                CurrentValue = String.Format("{0} (Build {1})", report.OsProductName, report.OsBuild),
                Recommendation = "64-bit DISM supports Windows 11 24H2/25H2 WIM Apply, Feature Lockdown & SWM Split."
            });

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "Storage",
                Name = "Host Scratch Disk Free Space",
                Status = report.SystemDriveFreeGB >= 10 ? CheckStatus.Pass : (report.SystemDriveFreeGB >= 1.5 ? CheckStatus.Warning : CheckStatus.Fail),
                CurrentValue = String.Format("{0:F1} GB RAM | {1:F1} GB Free on System Drive", report.TotalRamGB, report.SystemDriveFreeGB),
                Recommendation = "Direct Live USB OS writes straight to USB (~1.5 GB host scratch). Installer Split-SWM uses ~8.5 GB temporary scratch."
            });

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "MTR Kit",
                Name = "Shared TeamsRoomsVMStudio Kit Discovery",
                Status = report.SharedVmStudioKitFound ? CheckStatus.Pass : CheckStatus.Warning,
                CurrentValue = report.SharedVmStudioKitFound ? "Linked to TeamsRoomsVMStudio\\Prerequisites" : "Using Standalone Local Prerequisites",
                Recommendation = report.SharedVmStudioKitFound
                    ? "Reuses SRSDeploymentKit 5.7.112.0, Win11 ISO & PMP Agent with zero disk duplication!"
                    : "Download official kit packages on the right panel."
            });

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "Imaging",
                Name = "DISM + DiskPart + BCDBoot + BCDEdit + Reg",
                Status = report.DismAndBcdbootAvailable ? CheckStatus.Pass : CheckStatus.Fail,
                CurrentValue = String.Format("Core Tools: {0} | Oscdimg (ISO): {1}",
                    report.DismAndBcdbootAvailable ? "Ready" : "Missing",
                    report.OscdimgAvailable ? "Ready" : "Optional"),
                Recommendation = "Supports Direct Bootable MTR USB OS, CreateSrsMedia Installer USB & Bootable ISO."
            });

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "USB Bus",
                Name = "Attached Removable USB Drives",
                Status = report.AttachedUsbCount > 0 ? CheckStatus.Pass : CheckStatus.Warning,
                CurrentValue = report.AttachedUsbCount > 0
                    ? String.Format("{0} Physical USB Key(s) Detected", report.AttachedUsbCount)
                    : "No Physical USB Key Plugged In Yet",
                Recommendation = report.AttachedUsbCount > 0
                    ? "Select your target USB key in Stage 4 (64 GB+ USB 3.x recommended for Direct Live OS; 16 GB+ for Installer USB)."
                    : "Insert a 16 GB+ (Installer) or 64 GB+ (Live OS) USB key, or create a Virtual Test USB in Stage 6 for dry-run testing."
            });

            report.Checks.Add(new ReadinessCheckItem
            {
                Category = "M365 Cloud",
                Name = "Microsoft Graph OAuth2 & ExchangeOnline Module",
                Status = report.ExchangeModuleInstalled ? CheckStatus.Pass : CheckStatus.Warning,
                CurrentValue = report.ExchangeModuleInstalled ? "Graph REST + ExchangeOnlineManagement Installed" : "Graph REST Ready (EXO Module Optional)",
                Recommendation = "Ready for Entra Device-Code Sign-In, Room Account creation, Licensing & Zero-Touch SkypeSettings.xml."
            });

            return report;
        }

        public static async Task DownloadPrerequisiteAsync(
            PrerequisiteItem item,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
            string pDir = PrerequisitesDir;
            Directory.CreateDirectory(pDir);

            if (item.Id == "oscdimg")
            {
                string adkSetup = Path.Combine(pDir, "adksetup.exe");
                await DownloadFileStreamingAsync(item.DownloadUrl, adkSetup, onLog, onProgress, ct);
                if (onLog != null) onLog("[ADK] Running silent Windows ADK Deployment Tools installation...");
                if (onProgress != null) onProgress(85, "Installing Windows ADK Deployment Tools...");

                await Task.Run(() =>
                {
                    RunProcessWait("cmd.exe", String.Format("/c \"\"{0}\" /quiet /norestart /ceip off /features OptionId.DeploymentTools\"", adkSetup), 300000);
                    string oscDir = @"C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg";
                    if (Directory.Exists(oscDir))
                    {
                        foreach (string f in Directory.GetFiles(oscDir))
                            File.Copy(f, Path.Combine(pDir, Path.GetFileName(f)), true);
                    }
                }, ct);

                if (onProgress != null) onProgress(100, "oscdimg.exe ready");
                if (onLog != null) onLog("[ADK] oscdimg.exe and UEFI boot sector binaries staged.");
                return;
            }

            if (item.Id == "pmpagent")
            {
                string zipPath = Path.Combine(pDir, "PMP_Release.zip");
                await DownloadFileStreamingAsync(item.DownloadUrl, zipPath, onLog, onProgress, ct);
                if (onLog != null) onLog("[PMP] Extracting ManagedRoomsInstaller.msi...");
                if (onProgress != null) onProgress(95, "Extracting ManagedRoomsInstaller.msi...");
                await Task.Run(() =>
                {
                    string tmpExtract = Path.Combine(pDir, "PMP_ExtractTmp");
                    if (Directory.Exists(tmpExtract)) Directory.Delete(tmpExtract, true);
                    ZipFile.ExtractToDirectory(zipPath, tmpExtract);
                    string msi = Directory.GetFiles(tmpExtract, "*.msi", SearchOption.AllDirectories).FirstOrDefault();
                    if (!String.IsNullOrEmpty(msi))
                    {
                        string dst = Path.Combine(pDir, "ManagedRoomsInstaller.msi");
                        if (File.Exists(dst)) File.Delete(dst);
                        File.Move(msi, dst);
                    }
                    try { Directory.Delete(tmpExtract, true); } catch { }
                    try { File.Delete(zipPath); } catch { }
                }, ct);
                if (onProgress != null) onProgress(100, "ManagedRoomsInstaller.msi ready");
                if (onLog != null) onLog("[PMP] Teams Rooms Pro Management Portal Agent ready.");
                return;
            }

            if (item.Id == "vbcable")
            {
                string zipPath = Path.Combine(pDir, "VBCABLE_Driver_Pack45.zip");
                await DownloadFileStreamingAsync(item.DownloadUrl, zipPath, onLog, onProgress, ct);
                string vbDir = Path.Combine(pDir, "VBCABLE");
                if (Directory.Exists(vbDir)) Directory.Delete(vbDir, true);
                ZipFile.ExtractToDirectory(zipPath, vbDir);
                if (onProgress != null) onProgress(100, "VBCABLE ready");
                if (onLog != null) onLog("[AUDIO] VB-Audio Virtual Cable driver extracted.");
                return;
            }

            if (item.Id == "unitycapture")
            {
                string zipPath = Path.Combine(pDir, "UnityCapture.zip");
                await DownloadFileStreamingAsync(item.DownloadUrl, zipPath, onLog, onProgress, ct);
                string tmpDir = Path.Combine(pDir, "UC_Tmp");
                string ucDir = Path.Combine(pDir, "UnityCapture");
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
                if (Directory.Exists(ucDir)) Directory.Delete(ucDir, true);
                ZipFile.ExtractToDirectory(zipPath, tmpDir);
                Directory.CreateDirectory(ucDir);
                string installSub = Directory.GetDirectories(tmpDir, "Install", SearchOption.AllDirectories).FirstOrDefault();
                if (!String.IsNullOrEmpty(installSub))
                {
                    foreach (string f in Directory.GetFiles(installSub))
                        File.Copy(f, Path.Combine(ucDir, Path.GetFileName(f)), true);
                }
                try { Directory.Delete(tmpDir, true); } catch { }
                try { File.Delete(zipPath); } catch { }
                if (onProgress != null) onProgress(100, "Virtual Camera ready");
                if (onLog != null) onLog("[CAMERA] DirectShow Virtual Conference Camera filter extracted.");
                return;
            }

            string targetFile = Path.Combine(pDir, item.LocalRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile));
            await DownloadFileStreamingAsync(item.DownloadUrl, targetFile, onLog, onProgress, ct);
        }

        /// <summary>
        /// Downloads, Authenticode-verifies, and extracts an official Microsoft Certified OEM MTR Driver Pack
        /// (.cab or .msi) from the SRSDeploymentKit 5.7.112.0 FWLinks into Prerequisites\DriverPacks\<id>\.
        /// </summary>
        public static async Task<string> DownloadAndExtractOemDriverPackAsync(
            OemDriverPackEntry pack,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            if (pack == null || pack.IsNoneOption || pack.DownloadUrls == null || pack.DownloadUrls.Count == 0)
                return "";

            string packRoot = Path.Combine(DriverPacksDir, pack.CacheFolderName);
            string dlDir = Path.Combine(DriverPacksDir, "_downloads");
            Directory.CreateDirectory(dlDir);
            Directory.CreateDirectory(packRoot);

            int idx = 0;
            foreach (string url in pack.DownloadUrls)
            {
                idx++;
                ct.ThrowIfCancellationRequested();
                if (onLog != null) onLog(String.Format("[DRIVERS] Resolving official OEM driver pack ({0}/{1}): {2}", idx, pack.DownloadUrls.Count, pack.DisplayName));
                if (onProgress != null) onProgress(10, "Resolving Microsoft OEM driver FWLink...");

                string resolvedFileName = await ResolveDownloadFileNameAsync(url, pack.CacheFolderName + "_" + idx + ".cab");
                string localArchive = Path.Combine(dlDir, resolvedFileName);

                await DownloadFileStreamingAsync(url, localArchive, onLog, (pct, msg) =>
                {
                    if (onProgress != null)
                        onProgress(10 + (int)(pct * 0.65), String.Format("Driver Pack ({0}/{1}): {2}", idx, pack.DownloadUrls.Count, msg));
                }, ct);

                // Verify Authenticode signature (matching CreateSrsMedia.ps1 Test-Signature)
                if (onProgress != null) onProgress(80, "Verifying Authenticode digital signature on OEM driver pack...");
                string sigOut = await Task.Run(() => RunPowerShellCapture(
                    String.Format("$s = Get-AuthenticodeSignature '{0}'; Write-Output ($s.Status.ToString() + '|' + ($s.SignerCertificate.Subject))",
                        localArchive.Replace("'", "''")), 30000), ct);

                if (onLog != null) onLog("[DRIVERS] Signature check (" + Path.GetFileName(localArchive) + "): " + sigOut.Trim());
                if (sigOut.IndexOf("Valid|", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    if (onLog != null) onLog("[WARN] Driver pack Authenticode status was not 'Valid' (" + sigOut.Trim() + ") — verify driver source before production rollout.");
                }

                // Extract .cab / .msi / .zip into packRoot\sub
                string subTarget = Path.Combine(packRoot, Path.GetFileNameWithoutExtension(localArchive));
                if (Directory.Exists(subTarget)) Directory.Delete(subTarget, true);
                Directory.CreateDirectory(subTarget);

                if (onProgress != null) onProgress(88, "Extracting OEM driver pack (" + Path.GetFileName(localArchive) + ")...");
                if (onLog != null) onLog("[DRIVERS] Extracting " + Path.GetFileName(localArchive) + " to " + subTarget + " ...");

                string ext = Path.GetExtension(localArchive).ToLowerInvariant();
                await Task.Run(() =>
                {
                    if (ext == ".msi")
                    {
                        UsbImageBuilderEngine.ExtractMsiAdminSafe(localArchive, subTarget, onLog, ct);
                    }
                    else if (ext == ".cab")
                    {
                        UsbImageBuilderEngine.RunProcessStreaming("expand.exe",
                            String.Format("\"{0}\" -F:* \"{1}\"", localArchive, subTarget), null, ct);
                    }
                    else if (ext == ".zip")
                    {
                        ZipFile.ExtractToDirectory(localArchive, subTarget);
                    }
                    else
                    {
                        File.Copy(localArchive, Path.Combine(subTarget, Path.GetFileName(localArchive)), true);
                    }
                }, ct);
            }

            int infCount = Directory.GetFiles(packRoot, "*.inf", SearchOption.AllDirectories).Length;
            pack.LocalExtractedPath = packRoot;
            pack.IsCachedLocally = infCount > 0;

            if (onProgress != null) onProgress(100, String.Format("Driver Pack Ready ({0} INF drivers)", infCount));
            if (onLog != null) onLog(String.Format("[SUCCESS] OEM Driver Pack '{0}' extracted ({1} .inf driver packages ready in {2}).", pack.DisplayName, infCount, packRoot));
            return packRoot;
        }

        private static async Task<string> ResolveDownloadFileNameAsync(string url, string fallbackName)
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "HEAD";
                req.AllowAutoRedirect = true;
                req.UserAgent = "MicrosoftTeamsRooms-UsbStudio/2.0";
                req.Timeout = 20000;
                using (WebResponse resp = await Task.Factory.FromAsync<WebResponse>(req.BeginGetResponse, req.EndGetResponse, null))
                {
                    string leaf = Path.GetFileName(resp.ResponseUri.LocalPath);
                    if (!String.IsNullOrWhiteSpace(leaf) && leaf.Contains("."))
                        return leaf;
                }
            }
            catch { }
            return fallbackName;
        }

        public static async Task DownloadFileStreamingAsync(
            string url,
            string destinationPath,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
            string tmpPath = destinationPath + ".downloading";
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { }
            }

            if (onLog != null)
                onLog(String.Format("[DOWNLOAD] Connecting to {0} ...", url));

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.AllowAutoRedirect = true;
            req.UserAgent = "MicrosoftTeamsRooms-UsbStudio/2.0";
            req.Timeout = 60000;
            req.ReadWriteTimeout = 120000;

            using (WebResponse resp = await Task.Factory.FromAsync<WebResponse>(req.BeginGetResponse, req.EndGetResponse, null))
            {
                long totalBytes = resp.ContentLength;
                if (onLog != null)
                {
                    onLog(String.Format("[DOWNLOAD] Resolved CDN: {0} ({1})",
                        resp.ResponseUri.Host,
                        totalBytes > 0 ? FormatBytes(totalBytes) : "Streaming"));
                }

                using (Stream inStream = resp.GetResponseStream())
                using (FileStream outStream = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1024 * 1024))
                {
                    byte[] buffer = new byte[1024 * 1024];
                    long downloaded = 0;
                    var sw = Stopwatch.StartNew();
                    long lastUiTick = 0;

                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        int read = await inStream.ReadAsync(buffer, 0, buffer.Length, ct);
                        if (read <= 0) break;

                        await outStream.WriteAsync(buffer, 0, read, ct);
                        downloaded += read;

                        if (sw.ElapsedMilliseconds - lastUiTick >= 250)
                        {
                            lastUiTick = sw.ElapsedMilliseconds;
                            double sec = Math.Max(0.1, sw.Elapsed.TotalSeconds);
                            double mbps = (downloaded / (1024.0 * 1024.0)) / sec;
                            int pct = totalBytes > 0 ? (int)Math.Min(99, (downloaded * 100L) / totalBytes) : 50;
                            string label = totalBytes > 0
                                ? String.Format("{0} / {1} ({2:F1} MB/s)", FormatBytes(downloaded), FormatBytes(totalBytes), mbps)
                                : String.Format("{0} ({1:F1} MB/s)", FormatBytes(downloaded), mbps);
                            if (onProgress != null)
                                onProgress(pct, label);
                        }
                    }
                }
            }

            if (File.Exists(destinationPath))
                File.Delete(destinationPath);
            File.Move(tmpPath, destinationPath);

            if (onProgress != null)
                onProgress(100, "Complete (" + FormatBytes(new FileInfo(destinationPath).Length) + ")");
            if (onLog != null)
                onLog(String.Format("[DOWNLOAD] Saved {0} ({1}).", Path.GetFileName(destinationPath), FormatBytes(new FileInfo(destinationPath).Length)));
        }

        public static List<WimEditionInfo> InspectIsoEditions(string isoPath, Action<string> onLog)
        {
            var results = new List<WimEditionInfo>();
            if (String.IsNullOrWhiteSpace(isoPath) || !File.Exists(isoPath))
                return results;

            string psScript = String.Format(@"
$ErrorActionPreference = 'Stop'
$iso = '{0}'
$already = Get-DiskImage -ImagePath $iso -ErrorAction SilentlyContinue
$wasMounted = ($already -ne $null -and $already.Attached)
$mnt = if ($wasMounted) {{ $already }} else {{ Mount-DiskImage -ImagePath $iso -StorageType ISO -Access ReadOnly -PassThru }}
try {{
    $drvLetter = $null
    for ($w = 0; $w -lt 25; $w++) {{
        $vol = Get-DiskImage -ImagePath $iso | Get-Volume -ErrorAction SilentlyContinue | Where-Object {{ $_.DriveLetter }} | Select-Object -First 1
        if ($vol -and $vol.DriveLetter) {{ $drvLetter = $vol.DriveLetter; break }}
        Start-Sleep -Milliseconds 250
    }}
    if (-not $drvLetter) {{ throw 'ISO mounted but no drive letter was assigned by Windows PnP.' }}
    $drv = $drvLetter + ':'
    $wim = Join-Path $drv 'sources\install.wim'
    if (!(Test-Path $wim)) {{ $wim = Join-Path $drv 'sources\install.esd' }}
    if (Test-Path $wim) {{
        Get-WindowsImage -ImagePath $wim | ForEach-Object {{
            $idx = $_.ImageIndex
            $det = Get-WindowsImage -ImagePath $wim -Index $idx -ErrorAction SilentlyContinue
            $ver = if ($det -and $det.Version) {{ $det.Version }} else {{ $_.Version }}
            $ed = if ($det -and $det.EditionId) {{ $det.EditionId }} else {{ '' }}
            $sz = [math]::Round($_.ImageSize/1GB, 2)
            Write-Output (""WIMINFO|"" + $idx + ""|"" + $_.ImageName + ""|"" + $ver + ""|"" + $sz + "" GB|"" + $ed)
        }}
    }}
}} finally {{
    if (-not $wasMounted) {{
        Dismount-DiskImage -ImagePath $iso -ErrorAction SilentlyContinue | Out-Null
    }}
}}
", isoPath.Replace("'", "''"));

            if (onLog != null)
                onLog("[ISO] Mounting and inspecting WIM/ESD editions inside " + Path.GetFileName(isoPath) + " ...");

            string output = RunPowerShellCapture(psScript, 55000);
            foreach (string raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw.StartsWith("WIMINFO|"))
                {
                    string[] parts = raw.Split('|');
                    if (parts.Length >= 5)
                    {
                        int idx;
                        if (!int.TryParse(parts[1], out idx)) idx = 1;
                        results.Add(new WimEditionInfo
                        {
                            Index = idx,
                            Name = parts[2],
                            Version = parts[3],
                            SizeText = parts[4],
                            EditionId = parts.Length >= 6 ? parts[5] : ""
                        });
                    }
                }
            }

            if (onLog != null)
                onLog(String.Format("[ISO] Found {0} Windows image edition(s) in {1}.", results.Count, Path.GetFileName(isoPath)));

            return results;
        }

        public static string ComputeSha256(string filePath)
        {
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024))
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                    sb.Append(b.ToString("X2"));
                return sb.ToString();
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1073741824L)
                return String.Format("{0:F2} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L)
                return String.Format("{0:F2} MB", bytes / 1048576.0);
            if (bytes >= 1024L)
                return String.Format("{0:F1} KB", bytes / 1024.0);
            return bytes + " B";
        }

        public static string RunPowerShellCapture(string script, int timeoutMs)
        {
            string tempPs1 = Path.Combine(Path.GetTempPath(), "mtr_usb_studio_" + Guid.NewGuid().ToString("N") + ".ps1");
            try
            {
                File.WriteAllText(tempPs1, script, new UTF8Encoding(true));
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = String.Format("-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{0}\"", tempPs1),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                var sb = new StringBuilder();
                using (var proc = new Process())
                {
                    proc.StartInfo = psi;
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                    }
                    else
                    {
                        proc.WaitForExit();
                    }
                }
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return "ERR: " + ex.Message;
            }
            finally
            {
                try { if (File.Exists(tempPs1)) File.Delete(tempPs1); } catch { }
            }
        }

        private static int RunProcessWait(string fileName, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (var p = Process.Start(psi))
            {
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return -1;
                }
                return p.ExitCode;
            }
        }
    }
}
