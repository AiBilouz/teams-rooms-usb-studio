using System;
using System.Collections.Generic;

namespace TeamsRoomsUsbStudio
{
    public enum CheckStatus
    {
        Pending,
        Pass,
        Warning,
        Fail
    }

    public enum UsbBuildModeType
    {
        /// <summary>
        /// Direct Bootable MTR OS on USB (Windows-To-Go / Portable Appliance):
        /// Partitions USB as GPT (300MB FAT32 EFI + 128MB MSR + NTFS OS), applies Windows 11 Enterprise
        /// directly onto the USB via DISM, configures MTR 25H2 lockdown features offline, injects OEM drivers
        /// + Rigel 5.7.112.0 + SkypeSettings.xml, hardens USB boot-start & writes host-safe UEFI BCD.
        /// Boots Windows + Teams Rooms directly FROM the USB key without touching internal PC drives!
        /// </summary>
        DirectBootableUsbOs = 0,

        /// <summary>
        /// Bootable Unattended MTR Installer / Recovery USB (Official CreateSrsMedia.ps1 Principle):
        /// Formats USB as bootable UEFI FAT32 (with DISM 2047MB split install.swm) or Dual-Partition FAT32+NTFS,
        /// stages Windows Setup + $oem$\$1\Rigel + OEM Drivers + AutoUnattend.xml + EI.cfg.
        /// Boots on a physical MTR compute unit (NUC/ThinkSmart/Poly/MCore/PC) and wipes Disk 0 to install MTR.
        /// </summary>
        BootableInstallerUsb = 1,

        /// <summary>
        /// Bootable Unattended MTR ISO (For Rufus / Ventoy / Multi-USB Archival):
        /// Masters a standalone UEFI/BIOS bootable .iso image using oscdimg.exe with the same kit & config.
        /// </summary>
        BootableUnattendedIso = 2
    }

    public enum InstallerUsbLayoutType
    {
        SingleFat32SplitSwm = 0,     // Official CreateSrsMedia.ps1 layout (max 32GB FAT32 + 2047MB install.swm) - 100% UEFI compatible
        DualPartitionFat32Ntfs = 1   // 1GB FAT32 UEFI Boot + NTFS Data partition (no WIM splitting, faster copy)
    }

    public enum SysprepUsbPolicyType
    {
        OobeRebootNoGeneralize = 0,   // Recommended for Direct Live USB OS: runs FinalSetup + OOBE/silent.xml without stripping USB3 controller drivers
        GeneralizeOobeReboot = 1,     // Official MTR live single-unit flow: /generalize /oobe /reboot (with BootDriverFlags=0x14 hardening)
        GeneralizeOobeShutdown = 2    // Official MTR OEM capture flow: /generalize /oobe /shutdown (for WinPE WIM capture)
    }

    public class ReadinessCheckItem
    {
        public string Category { get; set; }
        public string Name { get; set; }
        public CheckStatus Status { get; set; }
        public string CurrentValue { get; set; }
        public string Recommendation { get; set; }

        public ReadinessCheckItem()
        {
            Category = "";
            Name = "";
            Status = CheckStatus.Pending;
            CurrentValue = "";
            Recommendation = "";
        }
    }

    public class HostReadinessReport
    {
        public string OsProductName { get; set; }
        public string OsBuild { get; set; }
        public bool IsAdministrator { get; set; }
        public bool Is64BitProcess { get; set; }
        public double TotalRamGB { get; set; }
        public double SystemDriveFreeGB { get; set; }
        public bool DismAndBcdbootAvailable { get; set; }
        public bool OscdimgAvailable { get; set; }
        public bool ExchangeModuleInstalled { get; set; }
        public bool SharedVmStudioKitFound { get; set; }
        public string SharedVmStudioPrereqPath { get; set; }
        public int AttachedUsbCount { get; set; }
        public List<ReadinessCheckItem> Checks { get; set; }

        public HostReadinessReport()
        {
            OsProductName = "";
            OsBuild = "";
            SharedVmStudioPrereqPath = "";
            Checks = new List<ReadinessCheckItem>();
        }
    }

    public class PrerequisiteItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Version { get; set; }
        public string DownloadUrl { get; set; }
        public string LocalRelativePath { get; set; }
        public string FullLocalPath { get; set; }
        public long ExpectedMinBytes { get; set; }
        public long ActualBytes { get; set; }
        public bool IsPresent { get; set; }
        public bool IsSharedFromVmStudio { get; set; }
        public bool IsArchiveExtract { get; set; }
        public bool IsOptionalIso { get; set; }
        public bool IsOptionalComponent { get; set; }
        public string StatusText { get; set; }
        public string Description { get; set; }

        public PrerequisiteItem()
        {
            Id = "";
            Name = "";
            Category = "";
            Version = "";
            DownloadUrl = "";
            LocalRelativePath = "";
            FullLocalPath = "";
            StatusText = "Checking...";
            Description = "";
        }
    }

    public class IsoCatalogEntry
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Language { get; set; }
        public string FwLinkUrl { get; set; }
        public string SuggestedFileName { get; set; }
        public string ApproxSizeLabel { get; set; }

        public IsoCatalogEntry()
        {
            Id = "";
            DisplayName = "";
            Language = "";
            FwLinkUrl = "";
            SuggestedFileName = "";
            ApproxSizeLabel = "";
        }

        public override string ToString()
        {
            return String.Format("{0} [{1}] ({2})", DisplayName, Language, ApproxSizeLabel);
        }
    }

    public class OemDriverPackEntry
    {
        public string Id { get; set; }
        public string Vendor { get; set; }
        public string ModelName { get; set; }
        public string DisplayName { get; set; }
        public List<string> DownloadUrls { get; set; }
        public string CacheFolderName { get; set; }
        public bool IsNoneOption { get; set; }
        public bool IsCachedLocally { get; set; }
        public string LocalExtractedPath { get; set; }

        public OemDriverPackEntry()
        {
            Id = "";
            Vendor = "";
            ModelName = "";
            DisplayName = "";
            DownloadUrls = new List<string>();
            CacheFolderName = "";
            LocalExtractedPath = "";
        }

        public override string ToString()
        {
            if (IsNoneOption)
                return DisplayName;
            string badge = IsCachedLocally ? " [Cached]" : " [Official Microsoft FWLink]";
            return String.Format("{0} — {1}{2}", Vendor, ModelName, badge);
        }
    }

    public class OemHardwarePreset
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Manufacturer { get; set; }
        public string Model { get; set; }
        public string DefaultDriverPackId { get; set; }
        public string VirtualCameraName { get; set; }
        public bool DualScreenDefault { get; set; }

        public OemHardwarePreset()
        {
            Id = "";
            DisplayName = "";
            Manufacturer = "";
            Model = "";
            DefaultDriverPackId = "none";
            VirtualCameraName = "";
        }

        public override string ToString()
        {
            return String.Format("{0} ({1} - {2})", DisplayName, Manufacturer, Model);
        }
    }

    public class WimEditionInfo
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public string EditionId { get; set; }
        public string Version { get; set; }
        public string SizeText { get; set; }

        public WimEditionInfo()
        {
            Index = 1;
            Name = "";
            EditionId = "";
            Version = "";
            SizeText = "";
        }

        public override string ToString()
        {
            string verPart = String.IsNullOrEmpty(Version) ? "x64" : Version;
            string edPart = String.IsNullOrEmpty(EditionId) ? "" : (" [" + EditionId + "]");
            return String.Format("[Index {0}] {1}{2} ({3}, {4})", Index, Name, edPart, verPart, SizeText);
        }
    }

    public class UsbDiskInfo
    {
        public int DiskNumber { get; set; }
        public string FriendlyName { get; set; }
        public string SerialNumber { get; set; }
        public string BusType { get; set; }
        public string PartitionStyle { get; set; }
        public string OperationalStatus { get; set; }
        public long SizeBytes { get; set; }
        public double SizeGB { get; set; }
        public bool IsSystem { get; set; }
        public bool IsBoot { get; set; }
        public bool IsReadOnly { get; set; }
        public bool IsVirtualTestDisk { get; set; }
        public string VirtualImagePath { get; set; }
        public string DriveLetters { get; set; }
        public string VolumeLabels { get; set; }
        public string DetectedMtrRole { get; set; } // "", "Live MTR OS USB", "MTR Installer USB"

        public UsbDiskInfo()
        {
            FriendlyName = "";
            SerialNumber = "";
            BusType = "";
            PartitionStyle = "";
            OperationalStatus = "";
            VirtualImagePath = "";
            DriveLetters = "";
            VolumeLabels = "";
            DetectedMtrRole = "";
        }

        public string SizeLabel
        {
            get { return String.Format("{0:F1} GB", SizeGB); }
        }

        public override string ToString()
        {
            string kind = IsVirtualTestDisk ? "VIRTUAL-USB" : BusType;
            string vols = String.IsNullOrEmpty(DriveLetters) ? "No Drive Letter" : DriveLetters;
            string role = String.IsNullOrEmpty(DetectedMtrRole) ? "" : (" [" + DetectedMtrRole + "]");
            return String.Format("Disk #{0} | {1} ({2}, {3:F1} GB) | {4}{5}",
                DiskNumber, FriendlyName, kind, SizeGB, vols, role);
        }
    }

    public class UsbMtrBuildConfig
    {
        // Target & Mode
        public UsbBuildModeType BuildMode { get; set; }
        public InstallerUsbLayoutType InstallerLayout { get; set; }
        public SysprepUsbPolicyType SysprepPolicy { get; set; }
        public int TargetUsbDiskNumber { get; set; }
        public bool AllowVirtualTestDisks { get; set; }
        public string ComputerHostname { get; set; }
        public string WindowsIsoPath { get; set; }
        public int WimEditionIndex { get; set; }
        public string OutputDirectory { get; set; }

        // Boot & Hardware Compatibility Options
        public bool ProtectHostInternalDisksSanPolicy { get; set; }   // SAN Policy = 4 (OfflineInternal) for Direct Bootable USB OS
        public bool EnablePortableOsPostSysprep { get; set; }         // Sets PortableOperatingSystem=1 & BootDriverFlags=0x14 in OEMFirstRun.ps1
        public bool BypassWin11HardwareChecks { get; set; }           // LabConfig TPM/SecureBoot/RAM bypass in Installer WinPE mode
        public bool UseLegacyBiosPartitioning { get; set; }           // Optional BIOS mode for Installer USB (default false = UEFI GPT)
        public bool IsOemLicensingChannel { get; set; }               // Enterprise VL (false) vs OEM IoT (true) EI.cfg
        public string OptionalProductKey { get; set; }                // Optional Windows product key for AutoUnattend
        public bool RunPostBuildVerification { get; set; }
        public bool SafeEjectAfterBuild { get; set; }

        // OEM Hardware, Drivers & Peripherals
        public string OemManufacturer { get; set; }
        public string OemModel { get; set; }
        public string SelectedDriverPackId { get; set; }
        public string CustomDriverFolderPath { get; set; }
        public string VirtualCameraName { get; set; }
        public bool InjectVirtualAudioVbCable { get; set; }           // Default false for physical MTR hardware; toggle on for lab PCs!
        public bool InjectVirtualCamera { get; set; }                 // Default false for physical MTR hardware; toggle on for lab PCs!
        public bool InjectProManagementAgent { get; set; }
        public string ProManagementEnrollmentKey { get; set; }
        public bool EnableLockdownFeaturesOffline { get; set; }
        public string LocalAdminPassword { get; set; }

        // SkypeSettings.xml & M365 Auto-Onboarding
        public bool EnableZeroTouchM365SignIn { get; set; }
        public string RoomResourceUpn { get; set; }
        public string RoomResourcePassword { get; set; }
        public string ExchangeAddress { get; set; }
        public string DomainUsername { get; set; }
        public bool DualScreenMode { get; set; }
        public bool AutoScreenShare { get; set; }
        public bool HideMeetingNames { get; set; }
        public bool DisableBluetoothBeaconing { get; set; }
        public bool EnableThirdPartyMeetingsZoomWebex { get; set; }

        public UsbMtrBuildConfig()
        {
            BuildMode = UsbBuildModeType.DirectBootableUsbOs;
            InstallerLayout = InstallerUsbLayoutType.SingleFat32SplitSwm;
            SysprepPolicy = SysprepUsbPolicyType.OobeRebootNoGeneralize;
            TargetUsbDiskNumber = -1;
            AllowVirtualTestDisks = false;
            ComputerHostname = "MTR-USBROOM01";
            WindowsIsoPath = "";
            WimEditionIndex = 1;
            OutputDirectory = @"C:\MTR-USB-Media";

            ProtectHostInternalDisksSanPolicy = true;
            EnablePortableOsPostSysprep = true;
            BypassWin11HardwareChecks = false;
            UseLegacyBiosPartitioning = false;
            IsOemLicensingChannel = false;
            OptionalProductKey = "";
            RunPostBuildVerification = true;
            SafeEjectAfterBuild = false;

            OemManufacturer = "Logitech";
            OemModel = "TEAMS-LOGNUC15CRKV7";
            SelectedDriverPackId = "none";
            CustomDriverFolderPath = "";
            VirtualCameraName = "Teams Room Virtual Camera";
            InjectVirtualAudioVbCable = false;
            InjectVirtualCamera = false;
            InjectProManagementAgent = true;
            ProManagementEnrollmentKey = "";
            EnableLockdownFeaturesOffline = true;
            LocalAdminPassword = "sfb";

            EnableZeroTouchM365SignIn = false;
            RoomResourceUpn = "";
            RoomResourcePassword = "";
            ExchangeAddress = "";
            DomainUsername = "";
            DualScreenMode = false;
            AutoScreenShare = true;
            HideMeetingNames = false;
            DisableBluetoothBeaconing = false;
            EnableThirdPartyMeetingsZoomWebex = true;
        }
    }

    public class TestAssertionItem
    {
        public string Id { get; set; }
        public string Stage { get; set; }
        public string Title { get; set; }
        public CheckStatus Status { get; set; }
        public string MeasuredDetail { get; set; }
        public string Remediation { get; set; }
        public long DurationMs { get; set; }

        public TestAssertionItem()
        {
            Id = "";
            Stage = "";
            Title = "";
            Status = CheckStatus.Pending;
            MeasuredDetail = "";
            Remediation = "";
        }
    }

    public class VerificationSuiteReport
    {
        public string SuiteName { get; set; }
        public string TargetArtifact { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime CompletedAt { get; set; }
        public List<TestAssertionItem> Assertions { get; set; }
        public string ExportedHtmlPath { get; set; }

        public int PassCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < Assertions.Count; i++)
                    if (Assertions[i].Status == CheckStatus.Pass) c++;
                return c;
            }
        }

        public int WarnCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < Assertions.Count; i++)
                    if (Assertions[i].Status == CheckStatus.Warning) c++;
                return c;
            }
        }

        public int FailCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < Assertions.Count; i++)
                    if (Assertions[i].Status == CheckStatus.Fail) c++;
                return c;
            }
        }

        public int ScorePercent
        {
            get
            {
                if (Assertions.Count == 0) return 100;
                double pts = (PassCount * 1.0) + (WarnCount * 0.5);
                return (int)Math.Round((pts * 100.0) / Assertions.Count);
            }
        }

        public bool IsHealthy
        {
            get { return FailCount == 0; }
        }

        public VerificationSuiteReport()
        {
            SuiteName = "Verification Suite";
            TargetArtifact = "";
            StartedAt = DateTime.Now;
            CompletedAt = DateTime.Now;
            Assertions = new List<TestAssertionItem>();
            ExportedHtmlPath = "";
        }
    }

    public class UsbBuildResult
    {
        public bool Success { get; set; }
        public UsbBuildModeType ModeUsed { get; set; }
        public int TargetDiskNumber { get; set; }
        public string TargetDiskFriendlyName { get; set; }
        public string TargetOsOrInstallerDriveRoot { get; set; }
        public string IsoPath { get; set; }
        public string SkypeSettingsPreviewPath { get; set; }
        public string SummaryMessage { get; set; }
        public VerificationSuiteReport PostBuildVerification { get; set; }

        public UsbBuildResult()
        {
            TargetDiskNumber = -1;
            TargetDiskFriendlyName = "";
            TargetOsOrInstallerDriveRoot = "";
            IsoPath = "";
            SkypeSettingsPreviewPath = "";
            SummaryMessage = "";
        }
    }

    public class M365LicenseSku
    {
        public string SkuId { get; set; }
        public string SkuPartNumber { get; set; }
        public string FriendlyName { get; set; }
        public int EnabledUnits { get; set; }
        public int ConsumedUnits { get; set; }
        public bool IsTeamsRoomsSku { get; set; }

        public int AvailableUnits
        {
            get { return Math.Max(0, EnabledUnits - ConsumedUnits); }
        }

        public M365LicenseSku()
        {
            SkuId = "";
            SkuPartNumber = "";
            FriendlyName = "";
        }

        public override string ToString()
        {
            return String.Format("{0} ({1}) — {2} free / {3} total", FriendlyName, SkuPartNumber, AvailableUnits, EnabledUnits);
        }
    }

    public class M365DeviceCodePrompt
    {
        public string DeviceCode { get; set; }
        public string UserCode { get; set; }
        public string VerificationUri { get; set; }
        public int ExpiresInSeconds { get; set; }
        public int IntervalSeconds { get; set; }
        public string Message { get; set; }

        public M365DeviceCodePrompt()
        {
            DeviceCode = "";
            UserCode = "";
            VerificationUri = "https://microsoft.com/devicelogin";
            ExpiresInSeconds = 900;
            IntervalSeconds = 5;
            Message = "";
        }
    }

    public class M365TenantSession
    {
        public bool IsConnected { get; set; }
        public string AccessToken { get; set; }
        public string TenantId { get; set; }
        public string OrganizationDisplayName { get; set; }
        public string SignedInAdminUpn { get; set; }
        public string DefaultCountryCode { get; set; }
        public List<string> VerifiedDomains { get; set; }
        public List<M365LicenseSku> LicenseSkus { get; set; }

        public M365TenantSession()
        {
            AccessToken = "";
            TenantId = "";
            OrganizationDisplayName = "";
            SignedInAdminUpn = "";
            DefaultCountryCode = "US";
            VerifiedDomains = new List<string>();
            LicenseSkus = new List<M365LicenseSku>();
        }
    }
}
