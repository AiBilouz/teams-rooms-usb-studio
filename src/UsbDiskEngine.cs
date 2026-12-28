using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TeamsRoomsUsbStudio
{
    /// <summary>
    /// Safe Physical USB Enumeration, Hardware Guard, Virtual Test USB Manager,
    /// Post-Flash SkypeSettings.xml Hot-Updater, Driver Injector & Boot Log Collector.
    /// </summary>
    public static class UsbDiskEngine
    {
        public static List<UsbDiskInfo> ListEligibleUsbDisks(bool includeVirtualTestDisks)
        {
            var results = new List<UsbDiskInfo>();

            string ps = String.Format(@"
$ErrorActionPreference = 'SilentlyContinue'
$includeVirt = {0}
$disks = Get-Disk | Where-Object {{
    (-not $_.IsSystem) -and (-not $_.IsBoot) -and (
        ($_.BusType -eq 'USB') -or ($includeVirt -and ($_.BusType -eq 'File Backed Virtual'))
    )
}}
foreach ($d in $disks) {{
    $parts = @(Get-Partition -DiskNumber $d.Number -ErrorAction SilentlyContinue)
    $letters = @()
    $labels = @()
    $mtrRole = ''
    foreach ($p in $parts) {{
        if ($p.DriveLetter) {{
            $dl = $p.DriveLetter.ToString() + ':'
            $letters += $dl
            $vol = Get-Volume -DriveLetter $p.DriveLetter -ErrorAction SilentlyContinue
            if ($vol -and $vol.FileSystemLabel) {{ $labels += $vol.FileSystemLabel }}
            $root = $dl + '\'
            if ((Test-Path (Join-Path $root 'Rigel\x64\Scripts\Provisioning\FinalSetup.ps1')) -and (Test-Path (Join-Path $root 'Windows\System32\ntoskrnl.exe'))) {{
                $mtrRole = 'Live MTR OS USB'
            }} elseif ((Test-Path (Join-Path $root '$oem$\$1\Rigel\x64\Scripts\Provisioning\FinalSetup.ps1')) -and (Test-Path (Join-Path $root 'AutoUnattend.xml'))) {{
                $mtrRole = 'MTR Installer USB'
            }} elseif ((Test-Path (Join-Path $root 'sources\boot.wim')) -and (Test-Path (Join-Path $root 'AutoUnattend.xml'))) {{
                if (-not $mtrRole) {{ $mtrRole = 'MTR Installer Boot' }}
            }}
        }}
    }}
    $locPath = if ($d.BusType -eq 'File Backed Virtual') {{ $d.Location }} else {{ '' }}
    $fields = @(
        'USBDISK',
        $d.Number,
        (($d.FriendlyName -replace '\|',' ') -replace '[\r\n]',''),
        (($d.SerialNumber -replace '\|',' ') -replace '[\r\n]','').Trim(),
        $d.BusType.ToString(),
        $d.PartitionStyle.ToString(),
        $d.OperationalStatus.ToString(),
        $d.Size,
        $d.IsSystem.ToString(),
        $d.IsBoot.ToString(),
        $d.IsReadOnly.ToString(),
        ($letters -join ', '),
        ($labels -join ', '),
        $mtrRole,
        (($locPath -replace '\|',' ') -replace '[\r\n]','')
    )
    Write-Output ($fields -join '|')
}}
", includeVirtualTestDisks ? "$true" : "$false");

            string output = PrerequisiteAndHostEngine.RunPowerShellCapture(ps, 18000);
            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("USBDISK|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 14) continue;

                int num;
                if (!int.TryParse(p[1], out num)) continue;
                long sizeBytes;
                long.TryParse(p[7], out sizeBytes);

                var info = new UsbDiskInfo
                {
                    DiskNumber = num,
                    FriendlyName = p[2].Trim(),
                    SerialNumber = p[3].Trim(),
                    BusType = p[4].Trim(),
                    PartitionStyle = p[5].Trim(),
                    OperationalStatus = p[6].Trim(),
                    SizeBytes = sizeBytes,
                    SizeGB = Math.Round(sizeBytes / (1024.0 * 1024.0 * 1024.0), 2),
                    IsSystem = p[8].Equals("True", StringComparison.OrdinalIgnoreCase),
                    IsBoot = p[9].Equals("True", StringComparison.OrdinalIgnoreCase),
                    IsReadOnly = p[10].Equals("True", StringComparison.OrdinalIgnoreCase),
                    DriveLetters = p[11].Trim(),
                    VolumeLabels = p[12].Trim(),
                    DetectedMtrRole = p[13].Trim(),
                    VirtualImagePath = p.Length >= 15 ? p[14].Trim() : ""
                };
                info.IsVirtualTestDisk = info.BusType.Equals("File Backed Virtual", StringComparison.OrdinalIgnoreCase);

                // Hard double safety gate: NEVER return system or boot disks
                if (!info.IsSystem && !info.IsBoot)
                    results.Add(info);
            }

            return results.OrderBy(d => d.DiskNumber).ToList();
        }

        /// <summary>
        /// Real-time safety gate executed immediately prior to ANY destructive partition/clean command.
        /// Queries live OS storage state and refuses to touch System, Boot, PageFile, or internal disks.
        /// </summary>
        public static UsbDiskInfo VerifyDiskSafeToErase(int diskNumber, bool allowVirtualTestDisk)
        {
            if (diskNumber < 0)
                throw new InvalidOperationException("SAFETY BLOCK: Invalid target disk number (" + diskNumber + ").");

            var live = ListEligibleUsbDisks(allowVirtualTestDisk);
            UsbDiskInfo match = live.FirstOrDefault(d => d.DiskNumber == diskNumber);
            if (match == null)
            {
                throw new InvalidOperationException(String.Format(
                    "SAFETY BLOCK: Disk #{0} is NOT an eligible non-system USB drive (it may be an internal drive, system disk, or disconnected). Operation aborted safely before any disk write.",
                    diskNumber));
            }

            if (match.IsSystem || match.IsBoot)
            {
                throw new InvalidOperationException(String.Format(
                    "SAFETY BLOCK: Disk #{0} ({1}) is marked IsSystem/IsBoot! Refusing to modify.",
                    diskNumber, match.FriendlyName));
            }

            if (match.IsReadOnly)
            {
                throw new InvalidOperationException(String.Format(
                    "Target USB Disk #{0} ({1}) is currently write-protected / read-only.",
                    diskNumber, match.FriendlyName));
            }

            if (!match.BusType.Equals("USB", StringComparison.OrdinalIgnoreCase) &&
                !(allowVirtualTestDisk && match.BusType.Equals("File Backed Virtual", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(String.Format(
                    "SAFETY BLOCK: Disk #{0} has BusType='{1}', which is not permitted for USB flashing.",
                    diskNumber, match.BusType));
            }

            return match;
        }

        /// <summary>
        /// Finds the primary mounted root (e.g. "E:\") containing MTR files on a given USB disk.
        /// </summary>
        public static string FindPrimaryMtrVolumeRoot(int diskNumber, out bool isLiveOsUsb, out bool isInstallerUsb)
        {
            isLiveOsUsb = false;
            isInstallerUsb = false;

            string ps = String.Format(@"
$ErrorActionPreference = 'SilentlyContinue'
Get-Partition -DiskNumber {0} | Where-Object {{ $_.DriveLetter }} | ForEach-Object {{
    Write-Output ($_.DriveLetter.ToString() + ':\')
}}
", diskNumber);
            string outStr = PrerequisiteAndHostEngine.RunPowerShellCapture(ps, 10000);
            var roots = outStr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length >= 3 && s[1] == ':' && Directory.Exists(s))
                .ToList();

            foreach (string root in roots)
            {
                if (File.Exists(Path.Combine(root, "Windows", "System32", "ntoskrnl.exe")) &&
                    Directory.Exists(Path.Combine(root, "Rigel")))
                {
                    isLiveOsUsb = true;
                    return root;
                }
            }

            foreach (string root in roots)
            {
                if (Directory.Exists(Path.Combine(root, "$oem$", "$1", "Rigel")) ||
                    File.Exists(Path.Combine(root, "AutoUnattend.xml")))
                {
                    isInstallerUsb = true;
                    return root;
                }
            }

            return roots.FirstOrDefault() ?? "";
        }

        /// <summary>
        /// Hot-updates SkypeSettings.xml directly on an already-flashed MTR USB key (Live OS or Installer USB)
        /// in ~1 second without needing to re-flash the entire Windows 11 image!
        /// </summary>
        public static string HotUpdateSkypeSettingsOnUsb(int diskNumber, string skypeSettingsXml, Action<string> onLog)
        {
            bool isLive, isInst;
            string root = FindPrimaryMtrVolumeRoot(diskNumber, out isLive, out isInst);
            if (String.IsNullOrEmpty(root))
                throw new InvalidOperationException("No mounted drive letter found on USB Disk #" + diskNumber + ". Ensure the USB partition is online.");

            var updatedPaths = new List<string>();
            if (isLive)
            {
                string tplDir = Path.Combine(root, "Rigel", "SimPeripherals");
                Directory.CreateDirectory(tplDir);
                string tplPath = Path.Combine(tplDir, "SkypeSettings.template.xml");
                File.WriteAllText(tplPath, skypeSettingsXml, new UTF8Encoding(false));
                updatedPaths.Add(tplPath);

                // Also update live Skype UWP LocalState if the USB has already completed first boot!
                string localState = Path.Combine(root, "Users", "Skype", "AppData", "Local", "Packages", "Microsoft.SkypeRoomSystem_8wekyb3d8bbwe", "LocalState");
                if (Directory.Exists(Path.Combine(root, "Users", "Skype")))
                {
                    Directory.CreateDirectory(localState);
                    string liveXml = Path.Combine(localState, "SkypeSettings.xml");
                    File.WriteAllText(liveXml, skypeSettingsXml, new UTF8Encoding(false));
                    updatedPaths.Add(liveXml);
                }
            }
            else if (isInst)
            {
                string tplDir = Path.Combine(root, "$oem$", "$1", "Rigel", "SimPeripherals");
                Directory.CreateDirectory(tplDir);
                string tplPath = Path.Combine(tplDir, "SkypeSettings.template.xml");
                File.WriteAllText(tplPath, skypeSettingsXml, new UTF8Encoding(false));
                updatedPaths.Add(tplPath);
            }
            else
            {
                throw new InvalidOperationException("USB Disk #" + diskNumber + " (" + root + ") does not appear to contain a provisioned MTR image yet.");
            }

            string summary = "Updated SkypeSettings.xml on USB Disk #" + diskNumber + ": " + String.Join(", ", updatedPaths.ToArray());
            if (onLog != null) onLog("[USB-HOTUPDATE] " + summary);
            return summary;
        }

        /// <summary>
        /// Hot-injects additional .inf hardware drivers into an already-flashed MTR USB key.
        /// Uses DISM /Add-Driver for Live MTR OS USB, or stages into Out-of-Box Drivers for Installer USB.
        /// </summary>
        public static async Task<string> HotInjectDriversIntoUsbAsync(
            int diskNumber,
            string driverFolderPath,
            Action<string> onLog,
            CancellationToken ct)
        {
            if (String.IsNullOrWhiteSpace(driverFolderPath) || !Directory.Exists(driverFolderPath))
                throw new DirectoryNotFoundException("Driver folder does not exist: " + driverFolderPath);

            int infCount = Directory.GetFiles(driverFolderPath, "*.inf", SearchOption.AllDirectories).Length;
            if (infCount == 0)
                throw new InvalidOperationException("No .inf driver files found inside: " + driverFolderPath);

            bool isLive, isInst;
            string root = FindPrimaryMtrVolumeRoot(diskNumber, out isLive, out isInst);
            if (String.IsNullOrEmpty(root))
                throw new InvalidOperationException("No mounted partition found on USB Disk #" + diskNumber);

            if (isLive)
            {
                if (onLog != null) onLog(String.Format("[DISM] Injecting {0} .inf driver package(s) offline into Live MTR OS USB ({1})...", infCount, root));
                await Task.Run(() =>
                {
                    string args = String.Format("/English /Image:\"{0}\" /Add-Driver /Driver:\"{1}\" /Recurse",
                        root.TrimEnd('\\'), driverFolderPath.TrimEnd('\\'));
                    UsbImageBuilderEngine.RunProcessStreaming("dism.exe", args, l =>
                    {
                        if (onLog != null && !String.IsNullOrWhiteSpace(l))
                            onLog("[DISM-DRV] " + l.Trim());
                    }, ct, allowNonZeroExit: true);
                }, ct);
                return String.Format("Injected {0} .inf driver(s) offline into Live MTR OS USB ({1}) via DISM.", infCount, root);
            }
            else if (isInst)
            {
                string dst = Path.Combine(root, "AutoUnattend_Files", "DistShare", "Out-of-Box Drivers", Path.GetFileName(driverFolderPath.TrimEnd('\\')));
                if (onLog != null) onLog(String.Format("[DRIVERS] Staging {0} .inf driver(s) into Installer USB ({1})...", infCount, dst));
                await Task.Run(() => UsbImageBuilderEngine.CopyDirectoryRecursive(driverFolderPath, dst, ct), ct);
                return String.Format("Copied {0} .inf driver(s) into Installer USB Out-of-Box Drivers folder ({1}).", infCount, dst);
            }

            throw new InvalidOperationException("USB Disk #" + diskNumber + " is not recognized as an MTR Live OS or MTR Installer USB.");
        }

        /// <summary>
        /// Pulls provisioning & first-boot logs off a Live MTR USB key after it has been booted on target hardware.
        /// </summary>
        public static string CollectBootLogsFromUsb(int diskNumber, Action<string> onLog)
        {
            bool isLive, isInst;
            string root = FindPrimaryMtrVolumeRoot(diskNumber, out isLive, out isInst);
            if (String.IsNullOrEmpty(root) || !isLive)
                throw new InvalidOperationException("Boot log collection requires a Live MTR OS USB key with a mounted Windows OS partition.");

            string outDir = Path.Combine(DiagnosticsAndResilience.LogsDir,
                String.Format("USB_BootLogs_Disk{0}_{1:yyyyMMdd_HHmmss}", diskNumber, DateTime.Now));
            Directory.CreateDirectory(outDir);

            var candidates = new[]
            {
                new[] { @"Rigel\SimLogs\OEMImaging.log", "OEMImaging.log" },
                new[] { @"Rigel\SimLogs\OEMFirstRun.log", "OEMFirstRun.log" },
                new[] { @"Rigel\SimLogs\PMPAgentInstall.log", "PMPAgentInstall.log" },
                new[] { @"Windows\Panther\setuperr.log", "Panther_setuperr.log" },
                new[] { @"Windows\Panther\setupact.log", "Panther_setupact.log" },
                new[] { @"Windows\System32\Sysprep\Panther\setuperr.log", "Sysprep_setuperr.log" },
                new[] { @"Windows\System32\Sysprep\Panther\setupact.log", "Sysprep_setupact.log" },
                new[] { @"Users\Skype\AppData\Local\Packages\Microsoft.SkypeRoomSystem_8wekyb3d8bbwe\LocalState\SkypeSettings.xml", "Live_SkypeSettings.xml" }
            };

            var summary = new StringBuilder();
            summary.AppendLine("=== MTR USB Key Boot Diagnostics Collector (Disk #" + diskNumber + " — " + root + ") ===");
            int copied = 0;
            foreach (var c in candidates)
            {
                string src = Path.Combine(root, c[0]);
                if (File.Exists(src))
                {
                    string dst = Path.Combine(outDir, c[1]);
                    try
                    {
                        File.Copy(src, dst, true);
                        copied++;
                        summary.AppendLine("  [COLLECTED] " + c[0] + " (" + PrerequisiteAndHostEngine.FormatBytes(new FileInfo(src).Length) + ")");
                    }
                    catch (Exception ex)
                    {
                        summary.AppendLine("  [SKIPPED]   " + c[0] + " — " + ex.Message);
                    }
                }
                else
                {
                    summary.AppendLine("  [ABSENT]    " + c[0] + " (normal if USB has not booted on target PC yet)");
                }
            }

            // Include tail of OEMImaging.log & OEMFirstRun.log directly in summary
            string imgLog = Path.Combine(outDir, "OEMImaging.log");
            if (File.Exists(imgLog))
            {
                summary.AppendLine("\n--- OEMImaging.log ---");
                summary.AppendLine(File.ReadAllText(imgLog));
            }
            string firstLog = Path.Combine(outDir, "OEMFirstRun.log");
            if (File.Exists(firstLog))
            {
                summary.AppendLine("\n--- OEMFirstRun.log ---");
                summary.AppendLine(File.ReadAllText(firstLog));
            }
            string sysErr = Path.Combine(outDir, "Sysprep_setuperr.log");
            if (File.Exists(sysErr))
            {
                string errTxt = File.ReadAllText(sysErr).Trim();
                if (!String.IsNullOrEmpty(errTxt))
                {
                    summary.AppendLine("\n--- Sysprep setuperr.log ---");
                    summary.AppendLine(errTxt.Length > 1500 ? errTxt.Substring(errTxt.Length - 1500) : errTxt);
                }
            }

            summary.AppendLine("\nSaved " + copied + " log file(s) to: " + outDir);
            File.WriteAllText(Path.Combine(outDir, "Summary.txt"), summary.ToString(), new UTF8Encoding(true));
            if (onLog != null) onLog("[USB-LOGS] Collected " + copied + " boot diagnostic file(s) to " + outDir);
            return summary.ToString();
        }

        /// <summary>
        /// Creates and attaches a dynamically expanding VHDX virtual USB disk for safe lab testing
        /// of the full USB imaging & verification pipeline without requiring a physical USB stick.
        /// </summary>
        public static async Task<UsbDiskInfo> CreateAndAttachVirtualTestUsbAsync(
            string vhdxPath,
            int sizeGB,
            Action<string> onLog,
            CancellationToken ct)
        {
            if (!PrerequisiteAndHostEngine.IsCurrentProcessAdmin())
                throw new UnauthorizedAccessException("Creating a virtual test USB disk requires Administrator privileges.");

            Directory.CreateDirectory(Path.GetDirectoryName(vhdxPath));
            if (File.Exists(vhdxPath))
            {
                DetachVirtualDiskSafe(vhdxPath);
                File.Delete(vhdxPath);
            }

            int sizeMB = Math.Max(20, sizeGB) * 1024;
            string dp = String.Format("create vdisk file=\"{0}\" maximum={1} type=expandable\r\nselect vdisk file=\"{0}\"\r\nattach vdisk\r\nexit\r\n",
                vhdxPath, sizeMB);

            if (onLog != null) onLog(String.Format("[TEST-USB] Creating & attaching {0} GB Virtual Test USB disk at {1} ...", sizeGB, vhdxPath));
            await Task.Run(() => UsbImageBuilderEngine.RunDiskPartScript(dp, onLog), ct);
            await Task.Delay(800, ct);

            var disks = ListEligibleUsbDisks(includeVirtualTestDisks: true);
            var matched = disks.FirstOrDefault(d =>
                d.IsVirtualTestDisk &&
                d.VirtualImagePath.Equals(vhdxPath, StringComparison.OrdinalIgnoreCase));

            if (matched == null)
                matched = disks.LastOrDefault(d => d.IsVirtualTestDisk);

            if (matched != null && onLog != null)
                onLog(String.Format("[TEST-USB] Virtual Test USB ready as Disk #{0} ({1:F1} GB).", matched.DiskNumber, matched.SizeGB));

            return matched;
        }

        public static void DetachVirtualDiskSafe(string vhdxPath)
        {
            if (String.IsNullOrWhiteSpace(vhdxPath) || !File.Exists(vhdxPath)) return;
            string dp = String.Format("select vdisk file=\"{0}\"\r\ndetach vdisk\r\nexit\r\n", vhdxPath);
            try { UsbImageBuilderEngine.RunDiskPartScript(dp, null); } catch { }
        }

        /// <summary>
        /// Flushes write buffers and safely ejects a physical USB drive (or detaches a virtual test USB).
        /// </summary>
        public static string SafeEjectUsbDisk(UsbDiskInfo disk, Action<string> onLog)
        {
            if (disk == null)
                throw new ArgumentNullException("disk");

            if (disk.IsVirtualTestDisk && !String.IsNullOrEmpty(disk.VirtualImagePath))
            {
                DetachVirtualDiskSafe(disk.VirtualImagePath);
                string msg = "Detached Virtual Test USB Disk #" + disk.DiskNumber + " (" + Path.GetFileName(disk.VirtualImagePath) + ").";
                if (onLog != null) onLog("[EJECT] " + msg);
                return msg;
            }

            string ps = String.Format(@"
$ErrorActionPreference = 'SilentlyContinue'
$diskNum = {0}
$parts = Get-Partition -DiskNumber $diskNum | Where-Object {{ $_.DriveLetter }}
$shell = New-Object -ComObject Shell.Application
$ejected = @()
foreach ($p in $parts) {{
    $dl = $p.DriveLetter.ToString() + ':'
    Write-VolumeCache -DriveLetter $p.DriveLetter -ErrorAction SilentlyContinue
    $item = $shell.Namespace(17).ParseName($dl)
    if ($item) {{
        $item.InvokeVerb('Eject')
        $ejected += $dl
    }}
}}
Write-Output ('EJECTED|' + ($ejected -join ','))
", disk.DiskNumber);

            string outStr = PrerequisiteAndHostEngine.RunPowerShellCapture(ps, 15000);
            string res = "Flushed write cache & issued safe eject for USB Disk #" + disk.DiskNumber + " (" + disk.FriendlyName + "). Wait 2 seconds before unplugging.";
            if (onLog != null) onLog("[EJECT] " + res + " [" + outStr.Trim() + "]");
            return res;
        }
    }
}
