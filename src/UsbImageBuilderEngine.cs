using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TeamsRoomsUsbStudio
{
    public static class UsbImageBuilderEngine
    {
        public static string GenerateSkypeSettingsXml(UsbMtrBuildConfig cfg)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<SkypeSettings>");
            sb.AppendLine(String.Format("  <AutoScreenShare>{0}</AutoScreenShare>", cfg.AutoScreenShare ? "true" : "false"));
            sb.AppendLine(String.Format("  <DualScreenMode>{0}</DualScreenMode>", cfg.DualScreenMode ? "true" : "false"));
            sb.AppendLine(String.Format("  <HideMeetingName>{0}</HideMeetingName>", cfg.HideMeetingNames ? "true" : "false"));
            sb.AppendLine(String.Format("  <BluetoothAdvertisementEnabled>{0}</BluetoothAdvertisementEnabled>", cfg.DisableBluetoothBeaconing ? "false" : "true"));
            sb.AppendLine("  <IsTeamsDefaultClient>true</IsTeamsDefaultClient>");
            if (cfg.EnableThirdPartyMeetingsZoomWebex)
            {
                sb.AppendLine("  <WebExMeetingsEnabled>true</WebExMeetingsEnabled>");
                sb.AppendLine("  <ZoomMeetingsEnabled>true</ZoomMeetingsEnabled>");
            }

            if (cfg.EnableZeroTouchM365SignIn && !String.IsNullOrWhiteSpace(cfg.RoomResourceUpn))
            {
                string rawUpn = cfg.RoomResourceUpn.Trim();
                bool isPlaceholder = rawUpn.EndsWith("@yourdomain.onmicrosoft.com", StringComparison.OrdinalIgnoreCase)
                                  || rawUpn.EndsWith("@yourdomain.com", StringComparison.OrdinalIgnoreCase);

                if (isPlaceholder || String.IsNullOrEmpty(cfg.RoomResourcePassword))
                {
                    sb.AppendLine("  <!-- Replace placeholder UPN & enter Room Password in Stage 3 to enable Zero-Touch M365 Sign-In -->");
                }
                else
                {
                    string upn = SecurityElement.Escape(rawUpn);
                    string exch = SecurityElement.Escape(String.IsNullOrWhiteSpace(cfg.ExchangeAddress) ? rawUpn : cfg.ExchangeAddress.Trim());
                    string domUser = SecurityElement.Escape(String.IsNullOrWhiteSpace(cfg.DomainUsername) ? rawUpn : cfg.DomainUsername.Trim());
                    string pwd = SecurityElement.Escape(cfg.RoomResourcePassword ?? "");

                    sb.AppendLine("  <UserAccount>");
                    sb.AppendLine(String.Format("    <SkypeSignInAddress>{0}</SkypeSignInAddress>", upn));
                    sb.AppendLine(String.Format("    <ExchangeAddress>{0}</ExchangeAddress>", exch));
                    sb.AppendLine(String.Format("    <DomainUsername>{0}</DomainUsername>", domUser));
                    sb.AppendLine(String.Format("    <Password>{0}</Password>", pwd));
                    sb.AppendLine("    <ModernAuthEnabled>true</ModernAuthEnabled>");
                    sb.AppendLine("  </UserAccount>");
                }
            }

            if (cfg.InjectVirtualAudioVbCable)
            {
                sb.AppendLine("  <Devices>");
                sb.AppendLine("    <MicrophoneForCommunication>CABLE Output (VB-Audio Virtual Cable)</MicrophoneForCommunication>");
                sb.AppendLine("    <SpeakerForCommunication>CABLE Input (VB-Audio Virtual Cable)</SpeakerForCommunication>");
                sb.AppendLine("    <DefaultSpeaker>CABLE Input (VB-Audio Virtual Cable)</DefaultSpeaker>");
                sb.AppendLine("  </Devices>");
            }

            sb.AppendLine("</SkypeSettings>");
            return sb.ToString();
        }

        public static string EncodeUnattendPasswordBase64(string plainPassword)
        {
            string raw = (plainPassword ?? "sfb") + "Password";
            return Convert.ToBase64String(Encoding.Unicode.GetBytes(raw));
        }

        public static string SanitizeHostname(string input)
        {
            if (String.IsNullOrWhiteSpace(input))
                return "MTR-USBROOM01";
            string cleaned = Regex.Replace(input.Trim().ToUpperInvariant(), @"[^A-Z0-9\-]", "");
            cleaned = cleaned.Trim('-');
            if (String.IsNullOrEmpty(cleaned))
                return "MTR-USBROOM01";
            if (cleaned.Length > 15)
                cleaned = cleaned.Substring(0, 15).TrimEnd('-');
            return cleaned;
        }

        private static string BuildSysprepCommandForPolicy(SysprepUsbPolicyType policy)
        {
            switch (policy)
            {
                case SysprepUsbPolicyType.OobeRebootNoGeneralize:
                    return @"%SystemRoot%\System32\Sysprep\Sysprep.exe /oobe /reboot /unattend:%SystemDrive%\Rigel\x64\Scripts\Provisioning\silent.xml";
                case SysprepUsbPolicyType.GeneralizeOobeShutdown:
                    return @"%SystemRoot%\System32\Sysprep\Sysprep.exe /generalize /oobe /shutdown /unattend:%SystemDrive%\Rigel\x64\Scripts\Provisioning\silent.xml";
                default:
                    return @"%SystemRoot%\System32\Sysprep\Sysprep.exe /generalize /oobe /reboot /unattend:%SystemDrive%\Rigel\x64\Scripts\Provisioning\silent.xml";
            }
        }

        /// <summary>
        /// Generates Windows\Panther\unattend.xml for Direct Bootable MTR OS on USB (Windows-To-Go Appliance).
        /// Uses the exact same Rigel 5.7.112.0 specialization -> auditSystem -> auditUser FinalSetup.ps1 -> Sysprep -> Skype kiosk flow
        /// plus optional SAN Policy = 4 (Offline Internal Disks) to shield the target PC's internal drive!
        /// </summary>
        public static string GenerateLiveUsbPantherUnattendXml(UsbMtrBuildConfig cfg)
        {
            string host = SecurityElement.Escape(SanitizeHostname(cfg.ComputerHostname));
            string adminPassB64 = EncodeUnattendPasswordBase64(String.IsNullOrEmpty(cfg.LocalAdminPassword) ? "sfb" : cfg.LocalAdminPassword);
            string oemMfg = SecurityElement.Escape(String.IsNullOrWhiteSpace(cfg.OemManufacturer) ? "Microsoft Corporation" : cfg.OemManufacturer);
            string oemMod = SecurityElement.Escape(String.IsNullOrWhiteSpace(cfg.OemModel) ? "Teams Rooms USB Compute" : cfg.OemModel);
            string sysprepCmd = SecurityElement.Escape(BuildSysprepCommandForPolicy(cfg.SysprepPolicy));

            string productKeyNode = "";
            if (!String.IsNullOrWhiteSpace(cfg.OptionalProductKey))
            {
                productKeyNode = String.Format("\r\n            <ProductKey>{0}</ProductKey>", SecurityElement.Escape(cfg.OptionalProductKey.Trim()));
            }

            string sanPolicyBlock = "";
            if (cfg.ProtectHostInternalDisksSanPolicy)
            {
                // SAN Policy 4 = OfflineInternal (official Windows To Go protection so internal PC SSDs are not mounted or modified!)
                sanPolicyBlock = @"
        <component name=""Microsoft-Windows-PartitionManager"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <SanPolicy>4</SanPolicy>
        </component>";
            }

            return String.Format(@"<?xml version=""1.0"" encoding=""utf-8""?>
<unattend xmlns=""urn:schemas-microsoft-com:unattend"">
    <settings pass=""specialize"">
        <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <ComputerName>{0}</ComputerName>{4}
            <OEMInformation>
                <Manufacturer>{1}</Manufacturer>
                <Model>{2}</Model>
            </OEMInformation>
        </component>{5}
        <component name=""Microsoft-Windows-Embedded-BootExp"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""NonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <DisableBootMenu>1</DisableBootMenu>
            <DisplayDisabled>1</DisplayDisabled>
        </component>
        <component name=""Microsoft-Windows-powercpl"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <PreferredPlan>8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c</PreferredPlan>
        </component>
    </settings>
    <settings pass=""auditSystem"">
        <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <AutoLogon>
                <Enabled>true</Enabled>
                <Username>Admin</Username>
                <Password>
                    <Value>{3}</Value>
                    <PlainText>false</PlainText>
                </Password>
            </AutoLogon>
            <UserAccounts>
                <LocalAccounts>
                    <LocalAccount wcm:action=""add"">
                        <Password>
                            <Value>{3}</Value>
                            <PlainText>false</PlainText>
                        </Password>
                        <Name>Admin</Name>
                        <Group>Administrators</Group>
                        <DisplayName>Administrator</DisplayName>
                        <Description>MTR Local Administrator</Description>
                    </LocalAccount>
                </LocalAccounts>
            </UserAccounts>
        </component>
    </settings>
    <settings pass=""auditUser"">
        <component name=""Microsoft-Windows-Deployment"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <RunSynchronous>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>1</Order>
                    <Path>net user Skype &quot;&quot; /add /expires:never /passwordchg:no /passwordreq:no</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>2</Order>
                    <Path>powershell -WindowStyle Hidden -ExecutionPolicy Unrestricted %SystemDrive%\Rigel\x64\Scripts\Provisioning\FinalSetup.ps1</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>3</Order>
                    <Path>{6}</Path>
                </RunSynchronousCommand>
            </RunSynchronous>
        </component>
    </settings>
    <settings pass=""oobeSystem"">
        <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <OOBE>
                <HideEULAPage>true</HideEULAPage>
            </OOBE>
        </component>
        <component name=""Microsoft-Windows-Deployment"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <Reseal>
                <Mode>Audit</Mode>
                <ForceShutdownNow>false</ForceShutdownNow>
            </Reseal>
        </component>
    </settings>
</unattend>
", host, oemMfg, oemMod, adminPassB64, productKeyNode, sanPolicyBlock, sysprepCmd);
        }

        /// <summary>
        /// Generates full WinPE + offlineServicing + specialize + audit + oobe AutoUnattend.xml
        /// aligned with official SRSDeploymentKit 5.7.112.0 Provisioning\11_25H2\AutoUnattend.xml
        /// for Bootable MTR Installer USB & Bootable Unattended MTR ISO modes.
        /// </summary>
        public static string GenerateInstallerAutoUnattendXml(UsbMtrBuildConfig cfg, bool forceRebootForInnerRecovery = false)
        {
            string host = SecurityElement.Escape(SanitizeHostname(cfg.ComputerHostname));
            string adminPassB64 = EncodeUnattendPasswordBase64(String.IsNullOrEmpty(cfg.LocalAdminPassword) ? "sfb" : cfg.LocalAdminPassword);
            string oemMfg = SecurityElement.Escape(String.IsNullOrWhiteSpace(cfg.OemManufacturer) ? "Microsoft Corporation" : cfg.OemManufacturer);
            string oemMod = SecurityElement.Escape(String.IsNullOrWhiteSpace(cfg.OemModel) ? "Microsoft Teams Room" : cfg.OemModel);

            // For installer mode, Generalize+OOBE+Reboot is standard live unit behavior (or Shutdown for image capture)
            SysprepUsbPolicyType effectivePolicy = forceRebootForInnerRecovery
                ? SysprepUsbPolicyType.GeneralizeOobeReboot
                : (cfg.SysprepPolicy == SysprepUsbPolicyType.GeneralizeOobeShutdown
                    ? SysprepUsbPolicyType.GeneralizeOobeShutdown
                    : SysprepUsbPolicyType.GeneralizeOobeReboot);
            string sysprepCmd = SecurityElement.Escape(BuildSysprepCommandForPolicy(effectivePolicy));

            string diskConfigXml;
            int installPartitionId;
            if (cfg.UseLegacyBiosPartitioning)
            {
                installPartitionId = 1;
                diskConfigXml = @"
                <Disk wcm:action=""add"">
                    <CreatePartitions>
                        <CreatePartition wcm:action=""add"">
                            <Order>1</Order>
                            <Extend>true</Extend>
                            <Type>Primary</Type>
                        </CreatePartition>
                    </CreatePartitions>
                    <ModifyPartitions>
                        <ModifyPartition wcm:action=""add"">
                            <Order>1</Order>
                            <PartitionID>1</PartitionID>
                            <Active>true</Active>
                            <Format>NTFS</Format>
                        </ModifyPartition>
                    </ModifyPartitions>
                    <DiskID>0</DiskID>
                    <WillWipeDisk>true</WillWipeDisk>
                </Disk>";
            }
            else
            {
                installPartitionId = 3;
                diskConfigXml = @"
                <Disk wcm:action=""add"">
                    <CreatePartitions>
                        <CreatePartition wcm:action=""add"">
                            <Order>1</Order>
                            <Size>300</Size>
                            <Type>EFI</Type>
                        </CreatePartition>
                        <CreatePartition wcm:action=""add"">
                            <Order>2</Order>
                            <Size>128</Size>
                            <Type>MSR</Type>
                        </CreatePartition>
                        <CreatePartition wcm:action=""add"">
                            <Order>3</Order>
                            <Extend>true</Extend>
                            <Type>Primary</Type>
                        </CreatePartition>
                    </CreatePartitions>
                    <ModifyPartitions>
                        <ModifyPartition wcm:action=""add"">
                            <Order>1</Order>
                            <PartitionID>1</PartitionID>
                            <Format>FAT32</Format>
                        </ModifyPartition>
                    </ModifyPartitions>
                    <DiskID>0</DiskID>
                    <WillWipeDisk>true</WillWipeDisk>
                </Disk>";
            }

            string labBypassXml = "";
            if (cfg.BypassWin11HardwareChecks)
            {
                labBypassXml = @"
            <RunSynchronous>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>1</Order>
                    <Path>reg add HKLM\SYSTEM\Setup\LabConfig /v BypassTPMCheck /t REG_DWORD /d 1 /f</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>2</Order>
                    <Path>reg add HKLM\SYSTEM\Setup\LabConfig /v BypassSecureBootCheck /t REG_DWORD /d 1 /f</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>3</Order>
                    <Path>reg add HKLM\SYSTEM\Setup\LabConfig /v BypassRAMCheck /t REG_DWORD /d 1 /f</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>4</Order>
                    <Path>reg add HKLM\SYSTEM\Setup\LabConfig /v BypassCPUCheck /t REG_DWORD /d 1 /f</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>5</Order>
                    <Path>reg add HKLM\SYSTEM\Setup\LabConfig /v BypassStorageCheck /t REG_DWORD /d 1 /f</Path>
                </RunSynchronousCommand>
            </RunSynchronous>";
            }

            string productKeyNode = "";
            string keyToInject = !String.IsNullOrWhiteSpace(cfg.OptionalProductKey)
                ? cfg.OptionalProductKey.Trim()
                : (cfg.IsOemLicensingChannel ? "XQQYW-NFFMW-XJPBH-K8732-CKFFD" : "");
            if (!String.IsNullOrEmpty(keyToInject))
            {
                productKeyNode = String.Format("\r\n            <ProductKey>{0}</ProductKey>", SecurityElement.Escape(keyToInject));
            }

            // When exporting single-index WIM/SWM for Installer USB, Index is 1; for ISO we use cfg.WimEditionIndex
            int effectiveIndex = (cfg.BuildMode == UsbBuildModeType.BootableInstallerUsb && cfg.InstallerLayout == InstallerUsbLayoutType.SingleFat32SplitSwm)
                ? 1
                : Math.Max(1, cfg.WimEditionIndex);

            return String.Format(@"<?xml version=""1.0"" encoding=""utf-8""?>
<!--srsv2-compat-rev:2-->
<unattend xmlns=""urn:schemas-microsoft-com:unattend"">
    <servicing>
        <package action=""configure"">
            <assemblyIdentity name=""Microsoft-Windows-Foundation-Package"" version=""10.0.26100.1"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language="""" />
            <selection name=""Client-DeviceLockdown"" state=""true"" />
            <selection name=""Client-EmbeddedLogon"" state=""true"" />
            <selection name=""Client-EmbeddedBootExp"" state=""true"" />
            <selection name=""Client-EmbeddedShellLauncher"" state=""true"" />
            <selection name=""Client-KeyboardFilter"" state=""true"" />
            <selection name=""MediaPlayback"" state=""false"" />
            <selection name=""WindowsMediaPlayer"" state=""false"" />
            <selection name=""WorkFolders-Client"" state=""false"" />
            <selection name=""SmbDirect"" state=""false"" />
            <selection name=""SearchEngine-Client-Package"" state=""false"" />
            <selection name=""Printing-Foundation-Features"" state=""false"" />
            <selection name=""Printing-Foundation-InternetPrinting-Client"" state=""false"" />
            <selection name=""Printing-XPSServices-Features"" state=""false"" />
            <selection name=""Printing-PrintToPDFServices-Features"" state=""false"" />
        </package>
    </servicing>
    <settings pass=""windowsPE"">
        <component name=""Microsoft-Windows-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">{7}
            <UserData>
                <AcceptEula>true</AcceptEula>
            </UserData>
            <DiskConfiguration>{5}
                <WillShowUI>OnError</WillShowUI>
            </DiskConfiguration>
            <ImageInstall>
                <OSImage>
                    <InstallFrom>
                        <MetaData wcm:action=""add"">
                            <Key>/IMAGE/INDEX</Key>
                            <Value>{4}</Value>
                        </MetaData>
                    </InstallFrom>
                    <InstallTo>
                        <DiskID>0</DiskID>
                        <PartitionID>{6}</PartitionID>
                    </InstallTo>
                    <WillShowUI>OnError</WillShowUI>
                </OSImage>
            </ImageInstall>
            <UseConfigurationSet>true</UseConfigurationSet>
        </component>
        <component name=""Microsoft-Windows-International-Core-WinPE"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <SetupUILanguage>
                <UILanguage>en-US</UILanguage>
            </SetupUILanguage>
            <UILanguage>en-US</UILanguage>
        </component>
    </settings>
    <settings pass=""offlineServicing"">
        <component name=""Microsoft-Windows-PnpCustomizationsNonWinPE"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <DriverPaths>
                <PathAndCredentials wcm:keyValue=""8822ed14"" wcm:action=""add"">
                    <Path>%configsetroot%\AutoUnattend_Files\DistShare\Out-of-Box Drivers</Path>
                </PathAndCredentials>
            </DriverPaths>
        </component>
    </settings>
    <settings pass=""specialize"">
        <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <ComputerName>{0}</ComputerName>{8}
            <OEMInformation>
                <Manufacturer>{1}</Manufacturer>
                <Model>{2}</Model>
            </OEMInformation>
        </component>
        <component name=""Microsoft-Windows-Embedded-BootExp"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""NonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <DisableBootMenu>1</DisableBootMenu>
            <DisplayDisabled>1</DisplayDisabled>
        </component>
        <component name=""Microsoft-Windows-powercpl"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <PreferredPlan>8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c</PreferredPlan>
        </component>
    </settings>
    <settings pass=""auditSystem"">
        <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <AutoLogon>
                <Enabled>true</Enabled>
                <Username>Admin</Username>
                <Password>
                    <Value>{3}</Value>
                    <PlainText>false</PlainText>
                </Password>
            </AutoLogon>
            <UserAccounts>
                <LocalAccounts>
                    <LocalAccount wcm:action=""add"">
                        <Password>
                            <Value>{3}</Value>
                            <PlainText>false</PlainText>
                        </Password>
                        <Name>Admin</Name>
                        <Group>Administrators</Group>
                        <DisplayName>Administrator</DisplayName>
                        <Description>MTR Local Administrator</Description>
                    </LocalAccount>
                </LocalAccounts>
            </UserAccounts>
        </component>
    </settings>
    <settings pass=""auditUser"">
        <component name=""Microsoft-Windows-Deployment"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <RunSynchronous>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>1</Order>
                    <Path>net user Skype &quot;&quot; /add /expires:never /passwordchg:no /passwordreq:no</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>2</Order>
                    <Path>powershell -WindowStyle Hidden -ExecutionPolicy Unrestricted %SystemDrive%\Rigel\x64\Scripts\Provisioning\FinalSetup.ps1</Path>
                </RunSynchronousCommand>
                <RunSynchronousCommand wcm:action=""add"">
                    <Order>3</Order>
                    <Path>{9}</Path>
                </RunSynchronousCommand>
            </RunSynchronous>
        </component>
    </settings>
    <settings pass=""oobeSystem"">
        <component name=""Microsoft-Windows-Shell-Setup"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <OOBE>
                <HideEULAPage>true</HideEULAPage>
            </OOBE>
        </component>
        <component name=""Microsoft-Windows-Deployment"" processorArchitecture=""amd64"" publicKeyToken=""31bf3856ad364e35"" language=""neutral"" versionScope=""nonSxS"" xmlns:wcm=""http://schemas.microsoft.com/WMIConfig/2002/State"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"">
            <Reseal>
                <Mode>Audit</Mode>
                <ForceShutdownNow>false</ForceShutdownNow>
            </Reseal>
        </component>
    </settings>
</unattend>
", host, oemMfg, oemMod, adminPassB64, effectiveIndex, diskConfigXml, installPartitionId, labBypassXml, productKeyNode, sysprepCmd);
        }

        public static string GenerateOemImagingHookScript(UsbMtrBuildConfig cfg)
        {
            string camName = (cfg.VirtualCameraName ?? "Teams Room Virtual Camera").Replace("'", "''").Replace("\"", "");
            var sb = new StringBuilder();
            sb.AppendLine("# Microsoft Teams Rooms Bootable USB Studio v2.0 — Official OEMImaging.ps1 Hook");
            sb.AppendLine("$ErrorActionPreference = 'Continue'");
            sb.AppendLine("$logDir = 'C:\\Rigel\\SimLogs'");
            sb.AppendLine("New-Item -ItemType Directory -Force -Path $logDir | Out-Null");
            sb.AppendLine("$logFile = \"$logDir\\OEMImaging.log\"");
            sb.AppendLine("function Write-UsbLog([string]$m) { Add-Content -Path $logFile -Value (('{0:yyyy-MM-dd HH:mm:ss} ' -f (Get-Date)) + $m) }");
            sb.AppendLine("Write-UsbLog 'Starting OEMImaging.ps1 provisioning hook (TeamsRoomsUsbStudio v2.0)...'");

            // Sysprep Safeguard: Prevent background Store auto-downloads & ensure PortableOperatingSystem=0 before Sysprep
            sb.AppendLine("reg.exe add 'HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent' /v DisableWindowsConsumerFeatures /t REG_DWORD /d 1 /f *> $null");
            sb.AppendLine("reg.exe add 'HKLM\\SOFTWARE\\Policies\\Microsoft\\WindowsStore' /v AutoDownload /t REG_DWORD /d 2 /f *> $null");
            sb.AppendLine("reg.exe add 'HKLM\\SYSTEM\\CurrentControlSet\\Control' /v PortableOperatingSystem /t REG_DWORD /d 0 /f *> $null");
            sb.AppendLine("reg.exe add 'HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' /v HiberbootEnabled /t REG_DWORD /d 0 /f *> $null");
            sb.AppendLine("try { Get-AppxPackage 'Microsoft.Ink.Handwriting.*' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue } catch {}");

            // Ensure USB boot-start drivers stay intact even if Sysprep /generalize runs
            if (cfg.BuildMode == UsbBuildModeType.DirectBootableUsbOs)
            {
                sb.AppendLine("Write-UsbLog 'Reinforcing USB3/UASP BootDriverFlags=0x14 for portable USB boot resilience...'");
                sb.AppendLine("Get-ChildItem 'HKLM:\\SYSTEM\\HardwareConfig' -ErrorAction SilentlyContinue | ForEach-Object {");
                sb.AppendLine("    Set-ItemProperty -Path $_.PSPath -Name 'BootDriverFlags' -Value 20 -Type DWord -Force -ErrorAction SilentlyContinue");
                sb.AppendLine("}");
                sb.AppendLine("foreach ($svc in @('USBSTOR','UASPStor','USBXHCI','USBHUB3')) {");
                sb.AppendLine("    if (Test-Path \"HKLM:\\SYSTEM\\CurrentControlSet\\Services\\$svc\") {");
                sb.AppendLine("        Set-ItemProperty -Path \"HKLM:\\SYSTEM\\CurrentControlSet\\Services\\$svc\" -Name 'Start' -Value 0 -Type DWord -Force -ErrorAction SilentlyContinue");
                sb.AppendLine("    }");
                sb.AppendLine("}");
            }

            // Ensure required MTR Windows features are enabled
            sb.AppendLine("foreach ($feat in @('Client-DeviceLockdown','Client-EmbeddedLogon','Client-EmbeddedBootExp','Client-EmbeddedShellLauncher','Client-KeyboardFilter')) {");
            sb.AppendLine("    try { Enable-WindowsOptionalFeature -Online -FeatureName $feat -All -NoRestart -ErrorAction SilentlyContinue *> $null } catch {}");
            sb.AppendLine("}");

            if (cfg.InjectVirtualAudioVbCable)
            {
                sb.AppendLine("$vbDir = 'C:\\Rigel\\SimPeripherals\\VBCABLE'");
                sb.AppendLine("if (Test-Path \"$vbDir\\vbMmeCable64_win10.inf\") {");
                sb.AppendLine("    Write-UsbLog 'Installing optional VB-Audio Virtual Cable driver...'");
                sb.AppendLine("    $sig = Get-AuthenticodeSignature \"$vbDir\\vbaudio_cable64_win10.cat\"");
                sb.AppendLine("    if ($sig -and $sig.SignerCertificate) {");
                sb.AppendLine("        $store = Get-Item 'Cert:\\LocalMachine\\TrustedPublisher'");
                sb.AppendLine("        $store.Open('ReadWrite'); $store.Add($sig.SignerCertificate); $store.Close()");
                sb.AppendLine("    }");
                sb.AppendLine("    pnputil.exe /add-driver \"$vbDir\\vbMmeCable64_win10.inf\" /install *> $null");
                sb.AppendLine("    if (Test-Path \"$vbDir\\VBCABLE_Setup_x64.exe\") {");
                sb.AppendLine("        Start-Process -FilePath \"$vbDir\\VBCABLE_Setup_x64.exe\" -ArgumentList '-i -h' -Wait -NoNewWindow -ErrorAction SilentlyContinue");
                sb.AppendLine("    }");
                sb.AppendLine("}");
            }

            if (cfg.InjectVirtualCamera)
            {
                sb.AppendLine("$ucDir = 'C:\\Rigel\\SimPeripherals\\UnityCapture'");
                sb.AppendLine("if (Test-Path \"$ucDir\\UnityCaptureFilter64.dll\") {");
                sb.AppendLine("    Write-UsbLog 'Registering optional DirectShow Virtual Conference Camera...'");
                sb.AppendLine(String.Format("    Start-Process 'regsvr32.exe' -ArgumentList '/s \"C:\\Rigel\\SimPeripherals\\UnityCapture\\UnityCaptureFilter64.dll\" \"/i:UnityCaptureName={0}\"' -Wait -NoNewWindow", camName));
                sb.AppendLine(String.Format("    if (Test-Path \"$ucDir\\UnityCaptureFilter32.dll\") {{ Start-Process 'regsvr32.exe' -ArgumentList '/s \"C:\\Rigel\\SimPeripherals\\UnityCapture\\UnityCaptureFilter32.dll\" \"/i:UnityCaptureName={0}\"' -Wait -NoNewWindow }}", camName));
                sb.AppendLine("    reg.exe add 'HKLM\\SOFTWARE\\Microsoft\\Windows Media Foundation\\Platform' /v EnableFrameServerMode /t REG_DWORD /d 0 /f *> $null");
                sb.AppendLine("}");
            }

            if (cfg.InjectProManagementAgent)
            {
                sb.AppendLine("$pmpMsi = 'C:\\Rigel\\SimPeripherals\\PMP\\ManagedRoomsInstaller.msi'");
                sb.AppendLine("if (Test-Path $pmpMsi) {");
                sb.AppendLine("    Write-UsbLog 'Installing Microsoft Teams Rooms Pro Management Portal Agent...'");
                sb.AppendLine("    $pmpProc = Start-Process 'msiexec.exe' -ArgumentList \"/i `\"$pmpMsi`\" /qn /norestart /L*v `\"$logDir\\PMPAgentInstall.log`\"\" -Wait -NoNewWindow -PassThru");
                sb.AppendLine("    New-Item -Path 'HKLM:\\SOFTWARE\\Microsoft\\PPI\\SkypeSettings\\PMPAgentInstall' -Force | Out-Null");
                sb.AppendLine("    Set-ItemProperty -Path 'HKLM:\\SOFTWARE\\Microsoft\\PPI\\SkypeSettings\\PMPAgentInstall' -Name 'IsInstalled' -Value 1 -Type DWord -Force");
                sb.AppendLine("    Set-ItemProperty -Path 'HKLM:\\SOFTWARE\\Microsoft\\PPI\\SkypeSettings\\PMPAgentInstall' -Name 'ExitCode' -Value $pmpProc.ExitCode -Type DWord -Force");
                sb.AppendLine("    Write-UsbLog ('PMP Agent MSI exit code: ' + $pmpProc.ExitCode)");
                sb.AppendLine("}");
            }

            if (!String.IsNullOrWhiteSpace(cfg.ProManagementEnrollmentKey))
            {
                string keyClean = cfg.ProManagementEnrollmentKey.Trim().Replace("'", "''");
                sb.AppendLine("New-Item -Path 'HKLM:\\SOFTWARE\\Microsoft\\PPI\\SkypeSettings' -Force | Out-Null");
                sb.AppendLine(String.Format("Set-ItemProperty -Path 'HKLM:\\SOFTWARE\\Microsoft\\PPI\\SkypeSettings' -Name 'CustomerKey' -Value '{0}' -Force", keyClean));
            }

            sb.AppendLine("Write-UsbLog 'Completed OEMImaging.ps1 cleanly.'");
            return sb.ToString();
        }

        public static string GenerateOemFirstRunHookScript(UsbMtrBuildConfig cfg)
        {
            // IMPORTANT: ApplyOEMFirstRun.ps1 captures stdout from ScriptLaunch.ps1 and expects ONLY 'Finished' (or empty)
            var sb = new StringBuilder();
            sb.AppendLine("# Microsoft Teams Rooms Bootable USB Studio v2.0 — Official OEMFirstRun.ps1 Hook");
            sb.AppendLine("$ErrorActionPreference = 'Continue'");
            sb.AppendLine("$logDir = 'C:\\Rigel\\SimLogs'");
            sb.AppendLine("New-Item -ItemType Directory -Force -Path $logDir *> $null");
            sb.AppendLine("$logFile = \"$logDir\\OEMFirstRun.log\"");
            sb.AppendLine("function Write-UsbLog([string]$m) { Add-Content -Path $logFile -Value (('{0:yyyy-MM-dd HH:mm:ss} ' -f (Get-Date)) + $m) }");
            sb.AppendLine("Write-UsbLog 'Starting OEMFirstRun.ps1 post-Sysprep hook...'");

            if (cfg.BuildMode == UsbBuildModeType.DirectBootableUsbOs)
            {
                sb.AppendLine("# Post-Sysprep Portable USB Resilience (safe now that Sysprep has completed)");
                if (cfg.EnablePortableOsPostSysprep)
                {
                    sb.AppendLine("reg.exe add 'HKLM\\SYSTEM\\CurrentControlSet\\Control' /v PortableOperatingSystem /t REG_DWORD /d 1 /f *> $null");
                }
                sb.AppendLine("reg.exe add 'HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' /v HiberbootEnabled /t REG_DWORD /d 0 /f *> $null");
                sb.AppendLine("Get-ChildItem 'HKLM:\\SYSTEM\\HardwareConfig' -ErrorAction SilentlyContinue | ForEach-Object {");
                sb.AppendLine("    Set-ItemProperty -Path $_.PSPath -Name 'BootDriverFlags' -Value 20 -Type DWord -Force -ErrorAction SilentlyContinue");
                sb.AppendLine("}");
                sb.AppendLine("bcdedit.exe /set {current} bootstatuspolicy ignoreallfailures *> $null");
                sb.AppendLine("Write-UsbLog 'Applied Portable USB post-Sysprep resilience flags.'");
            }

            if (cfg.InjectVirtualAudioVbCable)
            {
                sb.AppendLine("$vbExe = 'C:\\Rigel\\SimPeripherals\\VBCABLE\\VBCABLE_Setup_x64.exe'");
                sb.AppendLine("if (Test-Path $vbExe) {");
                sb.AppendLine("    $hasVb = Get-CimInstance Win32_SoundDevice -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'VB-Audio' }");
                sb.AppendLine("    if (-not $hasVb) { Start-Process -FilePath $vbExe -ArgumentList '-i -h' -Wait -NoNewWindow -ErrorAction SilentlyContinue *> $null }");
                sb.AppendLine("}");
            }

            if (cfg.InjectVirtualCamera)
            {
                string camName = (cfg.VirtualCameraName ?? "Teams Room Virtual Camera").Replace("'", "''").Replace("\"", "");
                sb.AppendLine("if (Test-Path 'C:\\Rigel\\SimPeripherals\\UnityCapture\\UnityCaptureFilter64.dll') {");
                sb.AppendLine(String.Format("    Start-Process 'regsvr32.exe' -ArgumentList '/s \"C:\\Rigel\\SimPeripherals\\UnityCapture\\UnityCaptureFilter64.dll\" \"/i:UnityCaptureName={0}\"' -Wait -NoNewWindow *> $null", camName));
                sb.AppendLine("}");
            }

            sb.AppendLine("# Ensure accurate UTC clock & WebView2 runtime once network is active on first boot");
            sb.AppendLine("Start-Service w32time -ErrorAction SilentlyContinue *> $null");
            sb.AppendLine("w32tm.exe /resync /force *> $null");
            sb.AppendLine("if (Test-Path 'C:\\Rigel\\x64\\Scripts\\Provisioning\\InstallWebView2.ps1') {");
            sb.AppendLine("    & 'C:\\Rigel\\x64\\Scripts\\Provisioning\\ScriptLaunch.ps1' InstallWebView2.ps1 *> $null");
            sb.AppendLine("}");

            sb.AppendLine("$xmlTemplate = 'C:\\Rigel\\SimPeripherals\\SkypeSettings.template.xml'");
            sb.AppendLine("if (Test-Path $xmlTemplate) {");
            sb.AppendLine("    $localState = 'C:\\Users\\Skype\\AppData\\Local\\Packages\\Microsoft.SkypeRoomSystem_8wekyb3d8bbwe\\LocalState'");
            sb.AppendLine("    New-Item -ItemType Directory -Force -Path $localState *> $null");
            sb.AppendLine("    Copy-Item $xmlTemplate \"$localState\\SkypeSettings.xml\" -Force *> $null");
            sb.AppendLine("    icacls.exe \"$localState\" /grant \"Skype:(OI)(CI)F\" /T /C *> $null");
            sb.AppendLine("    Write-UsbLog 'Injected SkypeSettings.xml into Skype LocalState.'");
            sb.AppendLine("}");

            sb.AppendLine("Write-UsbLog 'OEMFirstRun.ps1 complete.'");
            sb.AppendLine("Write-Output 'Finished'");
            return sb.ToString();
        }

        public static string GenerateEiCfg(bool isOem)
        {
            if (isOem)
                return "[EditionID]\r\nEnterprise\r\n[Channel]\r\nOEM\r\n[VL]\r\n0\r\n";
            return "[EditionID]\r\nEnterprise\r\n[Channel]\r\nRetail\r\n[VL]\r\n1\r\n";
        }

        public static async Task<UsbBuildResult> ExecuteUsbBuildAsync(
            UsbMtrBuildConfig cfg,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            if (!PrerequisiteAndHostEngine.IsCurrentProcessAdmin())
                throw new UnauthorizedAccessException("Creating a bootable MTR USB key or ISO requires Administrator privileges.");

            var result = new UsbBuildResult { ModeUsed = cfg.BuildMode };

            // 1. Validate SRSDeploymentKit & Windows ISO
            bool srsShared;
            string srsMsiPath = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("SRSDeploymentKit-5.7.112.0.msi", out srsShared);
            if (!File.Exists(srsMsiPath))
                throw new FileNotFoundException("SRSDeploymentKit-5.7.112.0.msi is missing. Download it in Stage 1 first.", srsMsiPath);

            if (String.IsNullOrWhiteSpace(cfg.WindowsIsoPath) || !File.Exists(cfg.WindowsIsoPath))
                throw new FileNotFoundException("Windows 11 Enterprise ISO file was not found. Select or download an ISO first.", cfg.WindowsIsoPath ?? "");

            // 2. Real-time USB Safety Guard (if targeting USB)
            UsbDiskInfo targetDisk = null;
            if (cfg.BuildMode != UsbBuildModeType.BootableUnattendedIso)
            {
                targetDisk = UsbDiskEngine.VerifyDiskSafeToErase(cfg.TargetUsbDiskNumber, cfg.AllowVirtualTestDisks);
                result.TargetDiskNumber = targetDisk.DiskNumber;
                result.TargetDiskFriendlyName = targetDisk.FriendlyName;
            }

            // 3. Space Guard
            DiagnosticsAndResilience.ValidateSpaceForBuild(cfg, targetDisk);

            string outFolder = String.IsNullOrWhiteSpace(cfg.OutputDirectory) ? @"C:\MTR-USB-Media" : cfg.OutputDirectory;
            Directory.CreateDirectory(outFolder);

            string skypeXmlPreview = Path.Combine(outFolder, "SkypeSettings.generated.xml");
            File.WriteAllText(skypeXmlPreview, GenerateSkypeSettingsXml(cfg), new UTF8Encoding(false));
            result.SkypeSettingsPreviewPath = skypeXmlPreview;

            // 4. Extract SRSDeploymentKit MSI into cache (or reuse existing cache)
            string rigelSourceRoot = await EnsureSrsKitExtractedAsync(srsMsiPath, onLog, onProgress, ct);

            // 5. Resolve OEM Driver Pack (auto-download if selected and not cached yet) + Custom Driver Folder
            var driverFoldersToInject = new List<string>();
            if (!String.IsNullOrWhiteSpace(cfg.SelectedDriverPackId) && !cfg.SelectedDriverPackId.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                var catalog = PrerequisiteAndHostEngine.GetOfficialDriverPackCatalog();
                var pack = catalog.FirstOrDefault(p => p.Id.Equals(cfg.SelectedDriverPackId, StringComparison.OrdinalIgnoreCase));
                if (pack != null && !pack.IsNoneOption)
                {
                    if (!pack.IsCachedLocally)
                    {
                        if (onLog != null) onLog("[DRIVERS] Auto-downloading selected OEM Driver Pack: " + pack.DisplayName + " ...");
                        string dlDir = await PrerequisiteAndHostEngine.DownloadAndExtractOemDriverPackAsync(pack, onLog,
                            (pct, msg) => { if (onProgress != null) onProgress(5 + (int)(pct * 0.05), msg); }, ct);
                        if (!String.IsNullOrEmpty(dlDir) && Directory.Exists(dlDir))
                            driverFoldersToInject.Add(dlDir);
                    }
                    else if (Directory.Exists(pack.LocalExtractedPath))
                    {
                        if (onLog != null) onLog("[DRIVERS] Using cached OEM Driver Pack: " + pack.DisplayName);
                        driverFoldersToInject.Add(pack.LocalExtractedPath);
                    }
                }
            }
            if (!String.IsNullOrWhiteSpace(cfg.CustomDriverFolderPath) && Directory.Exists(cfg.CustomDriverFolderPath))
            {
                if (onLog != null) onLog("[DRIVERS] Including custom local driver folder: " + cfg.CustomDriverFolderPath);
                driverFoldersToInject.Add(cfg.CustomDriverFolderPath);
            }

            // 6. Mount Windows 11 ISO with PnP volume-letter wait loop
            if (onProgress != null) onProgress(10, "Mounting Windows 11 Enterprise ISO...");
            if (onLog != null) onLog("[ISO] Mounting " + cfg.WindowsIsoPath + " ...");

            bool isoWasAlreadyMounted = false;
            string isoDriveLetter = "";
            try
            {
                string mountInfo = PrerequisiteAndHostEngine.RunPowerShellCapture(String.Format(@"
$ErrorActionPreference = 'Stop'
$iso = '{0}'
$already = Get-DiskImage -ImagePath $iso -ErrorAction SilentlyContinue
$wasAttached = ($already -ne $null -and $already.Attached)
if (-not $wasAttached) {{
    Mount-DiskImage -ImagePath $iso -StorageType ISO -Access ReadOnly -PassThru | Out-Null
}}
$drv = $null
for ($w = 0; $w -lt 25; $w++) {{
    $vol = Get-DiskImage -ImagePath $iso | Get-Volume -ErrorAction SilentlyContinue | Where-Object {{ $_.DriveLetter }} | Select-Object -First 1
    if ($vol -and $vol.DriveLetter) {{ $drv = $vol.DriveLetter; break }}
    Start-Sleep -Milliseconds 250
}}
if (-not $drv) {{ throw 'Mounted ISO did not receive a drive letter within timeout.' }}
if ($wasAttached) {{ Write-Output ('ALREADY|' + $drv) }} else {{ Write-Output ('MOUNTED|' + $drv) }}
", cfg.WindowsIsoPath.Replace("'", "''")), 35000);

                foreach (string l in mountInfo.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (l.StartsWith("ALREADY|")) { isoWasAlreadyMounted = true; isoDriveLetter = l.Substring(8).Trim() + ":"; }
                    else if (l.StartsWith("MOUNTED|")) { isoWasAlreadyMounted = false; isoDriveLetter = l.Substring(8).Trim() + ":"; }
                }

                if (String.IsNullOrEmpty(isoDriveLetter) || !Directory.Exists(isoDriveLetter + "\\"))
                    throw new InvalidOperationException("Failed to mount Windows ISO image or obtain drive letter: " + mountInfo);

                string installWim = Path.Combine(isoDriveLetter + "\\", "sources", "install.wim");
                if (!File.Exists(installWim))
                    installWim = Path.Combine(isoDriveLetter + "\\", "sources", "install.esd");
                if (!File.Exists(installWim))
                    throw new FileNotFoundException("Neither install.wim nor install.esd was found in ISO sources folder.", installWim);

                if (onLog != null) onLog(String.Format("[ISO] Mounted at {0} ({1}, Index {2}).", isoDriveLetter, Path.GetFileName(installWim), cfg.WimEditionIndex));

                // Execute Selected Mode
                if (cfg.BuildMode == UsbBuildModeType.DirectBootableUsbOs)
                {
                    result.TargetOsOrInstallerDriveRoot = await BuildDirectBootableUsbOsInternalAsync(
                        cfg, targetDisk, installWim, rigelSourceRoot, driverFoldersToInject, onLog, onProgress, ct);
                }
                else if (cfg.BuildMode == UsbBuildModeType.BootableInstallerUsb)
                {
                    result.TargetOsOrInstallerDriveRoot = await BuildBootableInstallerUsbInternalAsync(
                        cfg, targetDisk, isoDriveLetter + "\\", installWim, rigelSourceRoot, driverFoldersToInject, outFolder, onLog, onProgress, ct);
                }
                else
                {
                    string outIsoPath = Path.Combine(outFolder, SanitizeHostname(cfg.ComputerHostname) + "_BootableMTR.iso");
                    await BuildBootableIsoInternalAsync(cfg, isoDriveLetter + "\\", outIsoPath, rigelSourceRoot, driverFoldersToInject, onLog, onProgress, ct);
                    result.IsoPath = outIsoPath;
                }
            }
            finally
            {
                if (!isoWasAlreadyMounted && !String.IsNullOrEmpty(cfg.WindowsIsoPath))
                {
                    PrerequisiteAndHostEngine.RunPowerShellCapture(
                        String.Format("Dismount-DiskImage -ImagePath '{0}' -ErrorAction SilentlyContinue | Out-Null", cfg.WindowsIsoPath.Replace("'", "''")),
                        15000);
                }
            }

            // 7. Post-Build Deep Forensics Verification
            if (cfg.RunPostBuildVerification)
            {
                if (cfg.BuildMode == UsbBuildModeType.BootableUnattendedIso && !String.IsNullOrEmpty(result.IsoPath))
                {
                    if (onProgress != null) onProgress(92, "Running Deep Post-Build ISO Forensics Verification...");
                    result.PostBuildVerification = await VerificationAndTestingEngine.VerifyBuiltIsoArtifactAsync(result.IsoPath, cfg, onLog, ct);
                }
                else if (targetDisk != null)
                {
                    if (onProgress != null) onProgress(92, "Running Deep Post-Build USB Key Forensics Verification...");
                    result.PostBuildVerification = await VerificationAndTestingEngine.VerifyBuiltUsbDiskAsync(targetDisk.DiskNumber, cfg, onLog, ct);
                }
            }

            // 8. Optional Safe Eject (only after verification!)
            if (cfg.SafeEjectAfterBuild && targetDisk != null && cfg.BuildMode != UsbBuildModeType.BootableUnattendedIso)
            {
                if (onProgress != null) onProgress(98, "Flushing write buffers & safely ejecting USB key...");
                UsbDiskEngine.SafeEjectUsbDisk(targetDisk, onLog);
            }

            result.Success = true;
            string verifyBadge = (result.PostBuildVerification != null)
                ? String.Format(" [Verified: {0}/{1} Passed, Score {2}%]",
                    result.PostBuildVerification.PassCount,
                    result.PostBuildVerification.Assertions.Count,
                    result.PostBuildVerification.ScorePercent)
                : "";

            if (cfg.BuildMode == UsbBuildModeType.DirectBootableUsbOs)
            {
                result.SummaryMessage = String.Format(
                    "Direct Bootable MTR 5.7.112.0 OS installed onto USB Disk #{0} ({1}) at {2}! Plug into any x64 UEFI PC and select USB from Boot Menu (F12/F8).{3}",
                    result.TargetDiskNumber, result.TargetDiskFriendlyName, result.TargetOsOrInstallerDriveRoot, verifyBadge);
            }
            else if (cfg.BuildMode == UsbBuildModeType.BootableInstallerUsb)
            {
                result.SummaryMessage = String.Format(
                    "Bootable Unattended MTR Installer USB created on Disk #{0} ({1}) at {2}! Boot target MTR compute unit from USB to image Disk 0 automatically.{3}",
                    result.TargetDiskNumber, result.TargetDiskFriendlyName, result.TargetOsOrInstallerDriveRoot, verifyBadge);
            }
            else
            {
                result.SummaryMessage = String.Format("Bootable Unattended MTR ISO created at {0}!{1}", result.IsoPath, verifyBadge);
            }

            if (onProgress != null) onProgress(100, "MTR USB Build & Verification Complete!");
            return result;
        }

        private static bool IsValidExtractedSrsKit(string rigelSourceRoot)
        {
            try
            {
                if (String.IsNullOrEmpty(rigelSourceRoot) || !Directory.Exists(rigelSourceRoot))
                    return false;

                string rigelRoot = Path.Combine(rigelSourceRoot, "$oem$", "$1", "Rigel");
                string finalSetup = Path.Combine(rigelRoot, "x64", "Scripts", "Provisioning", "FinalSetup.ps1");
                string silentXml = Path.Combine(rigelRoot, "x64", "Scripts", "Provisioning", "silent.xml");
                if (!File.Exists(finalSetup) || !File.Exists(silentXml))
                    return false;

                string appxDir = Path.Combine(rigelRoot, "x64", "Ship", "AppPackages");
                if (!Directory.Exists(appxDir))
                    return false;

                var appxFiles = Directory.GetFiles(appxDir, "Microsoft.SkypeTeam.RigelApp*.appx", SearchOption.AllDirectories);
                if (appxFiles.Length == 0 || new FileInfo(appxFiles[0]).Length < 100000000L)
                    return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<string> EnsureSrsKitExtractedAsync(
            string srsMsiPath,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            // Always use a short, SYSTEM-accessible cache path under C:\ProgramData\MtrUsb\Kit
            // to avoid Windows Installer (msiexec /a) 260-character MAX_PATH (Error 1603) and
            // user-profile Downloads/OneDrive permission blocks.
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (String.IsNullOrWhiteSpace(progData)) progData = @"C:\ProgramData";
            string shortCacheDir = Path.Combine(progData, "MtrUsb", "Kit");
            string shortRigelRoot = Path.Combine(shortCacheDir, "Skype Room System Deployment Kit");

            if (IsValidExtractedSrsKit(shortRigelRoot))
            {
                if (onLog != null) onLog("[KIT] Reusing verified SRSDeploymentKit 5.7.112.0 cache at " + shortRigelRoot);
                return shortRigelRoot;
            }

            // Also check local or shared VM Studio caches ONLY if 100% complete (guards against partial/empty caches from prior interrupted runs)
            string localCacheDir = Path.Combine(PrerequisiteAndHostEngine.PrerequisitesDir, "SRSKitCache");
            string localRigelRoot = Path.Combine(localCacheDir, "Skype Room System Deployment Kit");
            if (IsValidExtractedSrsKit(localRigelRoot))
            {
                if (onLog != null) onLog("[KIT] Reusing verified local SRSDeploymentKit 5.7.112.0 cache.");
                return localRigelRoot;
            }
            else if (Directory.Exists(localCacheDir))
            {
                if (onLog != null) onLog("[KIT] Ignoring incomplete leftover SRSKitCache from a previous interrupted run — extracting fresh into " + shortCacheDir + " ...");
                try { ClearReadOnlyAttributesRecursive(localCacheDir); Directory.Delete(localCacheDir, true); } catch { }
            }

            string sharedDir = PrerequisiteAndHostEngine.SharedVmStudioPrerequisitesDir;
            if (!String.IsNullOrEmpty(sharedDir))
            {
                string sharedRigelRoot = Path.Combine(sharedDir, "SRSKitCache", "Skype Room System Deployment Kit");
                if (IsValidExtractedSrsKit(sharedRigelRoot))
                {
                    if (onLog != null) onLog("[KIT] Reusing verified SRSDeploymentKit 5.7.112.0 cache from TeamsRoomsVMStudio.");
                    return sharedRigelRoot;
                }
            }

            if (onProgress != null) onProgress(4, "Extracting SRSDeploymentKit-5.7.112.0.msi...");
            if (onLog != null) onLog("[KIT] Extracting official Microsoft Teams Rooms 5.7.112.0 Deployment Kit to " + shortCacheDir + " ...");
            await Task.Run(() => ExtractMsiAdminSafe(srsMsiPath, shortCacheDir, onLog, ct), ct);

            if (!IsValidExtractedSrsKit(shortRigelRoot))
                throw new InvalidOperationException("SRSDeploymentKit extraction finished, but RigelApp Appx / FinalSetup.ps1 / silent.xml are missing under " + shortRigelRoot + ". Verify SRSDeploymentKit-5.7.112.0.msi is not corrupted.");

            if (onLog != null) onLog("[KIT] Deployment Kit extracted and verified cleanly at " + shortCacheDir);
            return shortRigelRoot;
        }

        /// <summary>
        /// Runs msiexec /a safely from a short, SYSTEM-readable, Zone-unblocked staging path so
        /// running the portable tool from deep C:\Users\...\Downloads folders never triggers MSI error 1603.
        /// </summary>
        internal static void ExtractMsiAdminSafe(string sourceMsiPath, string targetDir, Action<string> onLog, CancellationToken ct)
        {
            if (String.IsNullOrWhiteSpace(sourceMsiPath) || !File.Exists(sourceMsiPath))
                throw new FileNotFoundException("MSI file not found: " + sourceMsiPath, sourceMsiPath);

            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (String.IsNullOrWhiteSpace(progData)) progData = @"C:\ProgramData";
            string workRoot = Path.Combine(progData, "MtrUsb");
            Directory.CreateDirectory(workRoot);

            string stagedMsi = Path.Combine(workRoot, "_stage_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".msi");
            string msiLog = Path.Combine(workRoot, "msi_extract.log");

            try
            {
                if (Directory.Exists(targetDir))
                {
                    try { ClearReadOnlyAttributesRecursive(targetDir); Directory.Delete(targetDir, true); } catch { }
                }
                Directory.CreateDirectory(targetDir);

                // Copy MSI into C:\ProgramData\MtrUsb\ (short path, SYSTEM-readable, strips Zone.Identifier MOTW!)
                File.Copy(sourceMsiPath, stagedMsi, true);
                try
                {
                    File.SetAttributes(stagedMsi, FileAttributes.Normal);
                    PrerequisiteAndHostEngine.RunPowerShellCapture(
                        String.Format("Unblock-File -Path '{0}' -ErrorAction SilentlyContinue", stagedMsi.Replace("'", "''")), 8000);
                }
                catch { }

                try
                {
                    string args = String.Format("/a \"{0}\" /qn /norestart TARGETDIR=\"{1}\" /L*v \"{2}\"",
                        stagedMsi, targetDir.TrimEnd('\\'), msiLog);
                    RunProcessStreaming("msiexec.exe", args, null, ct);
                }
                catch (Exception ex)
                {
                    string msiDetail = ReadMsiErrorTail(msiLog);
                    if (!String.IsNullOrEmpty(msiDetail))
                    {
                        throw new InvalidOperationException(ex.Message + "\r\nMSI Log Diagnostic:\r\n" + msiDetail, ex);
                    }
                    throw;
                }

                // Remove duplicate .msi that msiexec /a writes into TARGETDIR
                string dupMsi = Path.Combine(targetDir, Path.GetFileName(stagedMsi));
                if (File.Exists(dupMsi)) { try { File.Delete(dupMsi); } catch { } }
                string dupOrig = Path.Combine(targetDir, Path.GetFileName(sourceMsiPath));
                if (File.Exists(dupOrig)) { try { File.Delete(dupOrig); } catch { } }
            }
            finally
            {
                if (File.Exists(stagedMsi)) { try { File.Delete(stagedMsi); } catch { } }
            }
        }

        private static string ReadMsiErrorTail(string msiLogPath)
        {
            try
            {
                if (!File.Exists(msiLogPath)) return "";
                var interesting = new List<string>();
                foreach (string line in File.ReadLines(msiLogPath))
                {
                    if (line.IndexOf("Error ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf("Return value 3", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf("1320", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf("1321", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf("1324", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        interesting.Add(line.Trim());
                        if (interesting.Count > 12) interesting.RemoveAt(0);
                    }
                }
                return String.Join("\r\n", interesting.ToArray());
            }
            catch
            {
                return "";
            }
        }

        // =========================================================================
        // MODE 0: DIRECT BOOTABLE MTR OS ON USB (WINDOWS-TO-GO PORTABLE APPLIANCE)
        // =========================================================================

        private static async Task<string> BuildDirectBootableUsbOsInternalAsync(
            UsbMtrBuildConfig cfg,
            UsbDiskInfo targetDisk,
            string installWimPath,
            string rigelSourceRoot,
            List<string> driverFolders,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            // Final real-time safety check immediately before DiskPart clean
            UsbDiskEngine.VerifyDiskSafeToErase(targetDisk.DiskNumber, cfg.AllowVirtualTestDisks);

            char[] letters = FindUnusedDriveLetters(2);
            char efiLetter = letters[0];
            char osLetter = letters[1];

            if (onProgress != null) onProgress(14, String.Format("Partitioning USB Disk #{0} as GPT UEFI (EFI + MSR + NTFS OS)...", targetDisk.DiskNumber));
            if (onLog != null) onLog(String.Format("[USB-PART] Cleaning & creating GPT UEFI layout on Disk #{0} ({1}, {2:F1} GB) -> EFI={3}:, OS={4}: ...",
                targetDisk.DiskNumber, targetDisk.FriendlyName, targetDisk.SizeGB, efiLetter, osLetter));

            string dpCreate = String.Format(@"select disk {0}
attributes disk clear readonly noerr
online disk noerr
clean
convert gpt
create partition efi size=300
format quick fs=fat32 label=""MTR_EFI""
assign letter={1}
create partition msr size=128
create partition primary
format quick fs=ntfs label=""TeamsRoomOS""
assign letter={2}
exit
", targetDisk.DiskNumber, efiLetter, osLetter);

            await Task.Run(() => RunDiskPartScript(dpCreate, onLog), ct);

            string efiRoot = efiLetter + ":\\";
            string osRoot = osLetter + ":\\";
            WaitForDriveRootReady(efiRoot, 10000);
            WaitForDriveRootReady(osRoot, 10000);

            if (!Directory.Exists(osRoot) || !Directory.Exists(efiRoot))
                throw new InvalidOperationException("DiskPart partitioned USB Disk #" + targetDisk.DiskNumber + " but Windows did not mount " + efiRoot + " / " + osRoot);

            try
            {
                // Step 1: DISM Apply Windows 11 Enterprise directly onto USB NTFS partition
                if (onProgress != null) onProgress(18, "Applying Windows 11 Enterprise OS Image onto USB via DISM...");
                if (onLog != null) onLog("[DISM] Applying Windows 11 Enterprise image directly onto USB OS partition " + osRoot + " (speed depends on USB 3.x write speed)...");

                await Task.Run(() =>
                {
                    string dismArgs = String.Format("/English /Apply-Image /ImageFile:\"{0}\" /Index:{1} /ApplyDir:{2}",
                        installWimPath, Math.Max(1, cfg.WimEditionIndex), osRoot);

                    RunProcessStreaming("dism.exe", dismArgs, line =>
                    {
                        var m = Regex.Match(line, @"(\d{1,3})\.\d%");
                        if (m.Success)
                        {
                            int wimPct;
                            if (int.TryParse(m.Groups[1].Value, out wimPct))
                            {
                                int mapped = 18 + (int)(wimPct * 0.44); // 18% -> 62%
                                if (onProgress != null)
                                    onProgress(mapped, String.Format("Applying Windows 11 Enterprise to USB ({0}%)...", wimPct));
                            }
                        }
                    }, ct);
                }, ct);

                if (onLog != null) onLog("[DISM] Base Windows 11 Enterprise OS applied cleanly to USB.");

                // Step 2: Offline MTR 25H2 Lockdown Features
                if (cfg.EnableLockdownFeaturesOffline)
                {
                    if (onProgress != null) onProgress(64, "Configuring MTR 25H2 Kiosk Lockdown Features Offline...");
                    if (onLog != null) onLog("[DISM] Batch-enabling MTR Lockdown features & disabling 9 non-appliance features offline...");
                    await Task.Run(() =>
                    {
                        ct.ThrowIfCancellationRequested();
                        string enableArgs = String.Format(
                            "/English /Image:{0} /Enable-Feature /FeatureName:Client-DeviceLockdown /FeatureName:Client-EmbeddedLogon /FeatureName:Client-EmbeddedBootExp /FeatureName:Client-EmbeddedShellLauncher /FeatureName:Client-KeyboardFilter /All /NoRestart /Quiet",
                            osRoot);
                        RunProcessStreaming("dism.exe", enableArgs, null, ct, allowNonZeroExit: true);

                        ct.ThrowIfCancellationRequested();
                        string disableArgs = String.Format(
                            "/English /Image:{0} /Disable-Feature /FeatureName:MediaPlayback /FeatureName:WindowsMediaPlayer /FeatureName:WorkFolders-Client /FeatureName:SmbDirect /FeatureName:SearchEngine-Client-Package /FeatureName:Printing-Foundation-Features /FeatureName:Printing-Foundation-InternetPrinting-Client /FeatureName:Printing-XPSServices-Features /FeatureName:Printing-PrintToPDFServices-Features /NoRestart /Quiet",
                            osRoot);
                        RunProcessStreaming("dism.exe", disableArgs, null, ct, allowNonZeroExit: true);
                    }, ct);
                }

                // Step 3: Offline OEM / Custom Driver Injection into USB OS
                if (driverFolders != null && driverFolders.Count > 0)
                {
                    if (onProgress != null) onProgress(71, "Injecting OEM & Custom Hardware Drivers Offline via DISM...");
                    foreach (string drvDir in driverFolders)
                    {
                        ct.ThrowIfCancellationRequested();
                        int infs = Directory.GetFiles(drvDir, "*.inf", SearchOption.AllDirectories).Length;
                        if (infs == 0) continue;
                        if (onLog != null) onLog(String.Format("[DISM-DRV] Injecting {0} .inf driver package(s) from {1} ...", infs, drvDir));
                        await Task.Run(() =>
                        {
                            string args = String.Format("/English /Image:{0} /Add-Driver /Driver:\"{1}\" /Recurse", osRoot, drvDir.TrimEnd('\\'));
                            RunProcessStreaming("dism.exe", args, null, ct, allowNonZeroExit: true);
                        }, ct);
                    }
                }

                // Step 4: Stage Official Rigel 5.7.112.0 + Provisioning 11_25H2 + Hooks + PMP + SkypeSettings + Panther\unattend.xml
                if (onProgress != null) onProgress(76, "Staging Microsoft Teams Rooms 5.7.112.0 (Rigel) & Provisioning Hooks...");
                if (onLog != null) onLog("[RIGEL] Staging Microsoft.SkypeRoomSystem 5.7.112.0 Appx, Provisioning 11_25H2, AdminHookScripts & SkypeSettings.xml...");

                await Task.Run(() =>
                {
                    StageRigelAndHooksIntoTargetRoot(cfg, osRoot, rigelSourceRoot, onLog);

                    string pantherDir = Path.Combine(osRoot, "Windows", "Panther");
                    Directory.CreateDirectory(pantherDir);
                    File.WriteAllText(Path.Combine(pantherDir, "unattend.xml"), GenerateLiveUsbPantherUnattendXml(cfg), new UTF8Encoding(false));
                }, ct);

                // Step 5: Offline Registry Hardening for Portable USB Boot (Hiberboot=0, USB3 BootStart, BootDriverFlags=0x14, PortableOS=0 pre-Sysprep)
                if (onProgress != null) onProgress(82, "Hardening Offline SYSTEM Registry Hive for USB3/UASP Boot...");
                if (onLog != null) onLog("[USB-REG] Applying portable USB boot registry hardening (USBXHCI/USBHUB3/USBSTOR/UASPStor BootStart + HiberbootEnabled=0)...");
                await Task.Run(() => ApplyOfflineUsbBootRegistryHardening(osRoot, onLog), ct);

                // Step 6: Host-Safe UEFI Bootloader Installation (bcdboot /nofirmwaresync + \EFI\Boot\bootx64.efi + bcdedit ignoreallfailures)
                if (onProgress != null) onProgress(86, "Writing Host-Safe UEFI Bootloader & BCD Store to USB EFI Partition...");
                if (onLog != null) onLog("[UEFI] Running bcdboot.exe with /nofirmwaresync (preserves host PC NVRAM boot order)...");

                await Task.Run(() =>
                {
                    bool bcdOk = false;
                    try
                    {
                        string bcdArgs = String.Format("{0}Windows /s {1}: /f UEFI /nofirmwaresync", osRoot, efiLetter);
                        RunProcessStreaming("bcdboot.exe", bcdArgs, l => { if (onLog != null && !String.IsNullOrWhiteSpace(l)) onLog("[BCDBOOT] " + l); }, ct);
                        bcdOk = true;
                    }
                    catch
                    {
                        if (onLog != null) onLog("[BCDBOOT] Host bcdboot did not accept /nofirmwaresync; falling back to /f UEFI /d ...");
                    }

                    if (!bcdOk)
                    {
                        string bcdFallback = String.Format("{0}Windows /s {1}: /f UEFI /d", osRoot, efiLetter);
                        RunProcessStreaming("bcdboot.exe", bcdFallback, l => { if (onLog != null && !String.IsNullOrWhiteSpace(l)) onLog("[BCDBOOT] " + l); }, ct);
                    }

                    // Ensure removable UEFI fallback path \EFI\Boot\bootx64.efi exists for universal F12 Boot Menu discovery
                    string bootMgfw = Path.Combine(efiRoot, "EFI", "Microsoft", "Boot", "bootmgfw.efi");
                    string fallbackDir = Path.Combine(efiRoot, "EFI", "Boot");
                    string fallbackEfi = Path.Combine(fallbackDir, "bootx64.efi");
                    if (File.Exists(bootMgfw) && !File.Exists(fallbackEfi))
                    {
                        Directory.CreateDirectory(fallbackDir);
                        File.Copy(bootMgfw, fallbackEfi, true);
                        if (onLog != null) onLog("[UEFI] Populated removable UEFI fallback bootloader: \\EFI\\Boot\\bootx64.efi");
                    }

                    // Disable automatic recovery loop on power cut (critical for portable meeting-room USB sticks)
                    string bcdStore = Path.Combine(efiRoot, "EFI", "Microsoft", "Boot", "BCD");
                    if (File.Exists(bcdStore))
                    {
                        RunProcessStreaming("bcdedit.exe", String.Format("/store \"{0}\" /set {{default}} bootstatuspolicy ignoreallfailures", bcdStore), null, ct, allowNonZeroExit: true);
                        RunProcessStreaming("bcdedit.exe", String.Format("/store \"{0}\" /set {{default}} recoveryenabled No", bcdStore), null, ct, allowNonZeroExit: true);
                        if (onLog != null) onLog("[UEFI] Configured USB BCD store with bootstatuspolicy=ignoreallfailures & recoveryenabled=No.");
                    }
                }, ct);

                // Flush OS volume write cache
                PrerequisiteAndHostEngine.RunPowerShellCapture(
                    String.Format("Write-VolumeCache -DriveLetter '{0}' -ErrorAction SilentlyContinue; Write-VolumeCache -DriveLetter '{1}' -ErrorAction SilentlyContinue",
                        efiLetter, osLetter), 15000);
            }
            finally
            {
                // Hide the EFI System Partition drive letter cleanly (leaving OS partition accessible for verification & inspection)
                try
                {
                    string dpHideEfi = String.Format("select volume {0}\r\nremove letter={0} noerr\r\nexit\r\n", efiLetter);
                    RunDiskPartScript(dpHideEfi, null);
                }
                catch { }
            }

            if (onLog != null)
                onLog(String.Format("[SUCCESS] Direct Bootable MTR OS USB ready on Disk #{0} (OS Partition: {1}).", targetDisk.DiskNumber, osRoot));

            return osRoot;
        }

        private static void ApplyOfflineUsbBootRegistryHardening(string osRoot, Action<string> onLog)
        {
            string sysHivePath = Path.Combine(osRoot, "Windows", "System32", "config", "SYSTEM");
            if (!File.Exists(sysHivePath)) return;

            string tempMount = "HKLM\\MTR_USB_SYS_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            bool loaded = false;
            try
            {
                RunProcessStreaming("reg.exe", String.Format("load {0} \"{1}\"", tempMount, sysHivePath), null, CancellationToken.None);
                loaded = true;

                // Ensure PortableOperatingSystem=0 pre-Sysprep so Audit Mode Sysprep succeeds cleanly
                RunProcessStreaming("reg.exe", String.Format("add \"{0}\\ControlSet001\\Control\" /v PortableOperatingSystem /t REG_DWORD /d 0 /f", tempMount), null, CancellationToken.None, allowNonZeroExit: true);
                // Disable Fast Startup (Hiberboot) so portable USB NTFS volume never gets dirty/corrupted across machines
                RunProcessStreaming("reg.exe", String.Format("add \"{0}\\ControlSet001\\Control\\Session Manager\\Power\" /v HiberbootEnabled /t REG_DWORD /d 0 /f", tempMount), null, CancellationToken.None, allowNonZeroExit: true);
                // Enable BootDriverFlags=0x14 (USB + USB3 disk boot load)
                RunProcessStreaming("reg.exe", String.Format("add \"{0}\\ControlSet001\\Control\\PnP\" /v BootDriverFlags /t REG_DWORD /d 20 /f", tempMount), null, CancellationToken.None, allowNonZeroExit: true);

                // Ensure USB boot-critical drivers are set to BootStart (Start=0)
                string[] usbDrivers = new[] { "USBSTOR", "UASPStor", "USBXHCI", "USBHUB3" };
                foreach (string drv in usbDrivers)
                {
                    RunProcessStreaming("reg.exe", String.Format("add \"{0}\\ControlSet001\\Services\\{1}\" /v Start /t REG_DWORD /d 0 /f", tempMount, drv), null, CancellationToken.None, allowNonZeroExit: true);
                }

                if (onLog != null) onLog("[USB-REG] Offline SYSTEM hive hardened cleanly (USB3/UASP BootStart + Hiberboot=0 + BootDriverFlags=0x14).");
            }
            finally
            {
                if (loaded)
                {
                    // Retry unload briefly in case reg.exe holds a transient handle
                    for (int i = 0; i < 3; i++)
                    {
                        try
                        {
                            RunProcessStreaming("reg.exe", String.Format("unload {0}", tempMount), null, CancellationToken.None);
                            break;
                        }
                        catch
                        {
                            Thread.Sleep(500);
                        }
                    }
                }
            }
        }

        // =========================================================================
        // MODE 1: BOOTABLE UNATTENDED MTR INSTALLER USB (OFFICIAL CreateSrsMedia)
        // =========================================================================

        private static async Task<string> BuildBootableInstallerUsbInternalAsync(
            UsbMtrBuildConfig cfg,
            UsbDiskInfo targetDisk,
            string mountedIsoRoot,
            string installWimPath,
            string rigelSourceRoot,
            List<string> driverFolders,
            string scratchFolder,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            UsbDiskEngine.VerifyDiskSafeToErase(targetDisk.DiskNumber, cfg.AllowVirtualTestDisks);

            if (cfg.InstallerLayout == InstallerUsbLayoutType.DualPartitionFat32Ntfs)
            {
                return await BuildDualPartitionInstallerUsbAsync(
                    cfg, targetDisk, mountedIsoRoot, rigelSourceRoot, driverFolders, onLog, onProgress, ct);
            }

            // DEFAULT: Official CreateSrsMedia.ps1 Single FAT32 (<= 32GB) + DISM 2047MB Split install.swm
            char usbLetter = FindUnusedDriveLetters(1)[0];
            bool capAt32GB = (targetDisk.SizeGB >= 31.5);
            string createPartLine = capAt32GB ? "create partition primary size=30720" : "create partition primary";

            if (onProgress != null) onProgress(14, String.Format("Formatting USB Disk #{0} as Active FAT32 ('SRSV2')...", targetDisk.DiskNumber));
            if (onLog != null) onLog(String.Format("[USB-PART] Creating official CreateSrsMedia bootable FAT32 layout on Disk #{0} ({1}) -> {2}: ...",
                targetDisk.DiskNumber, targetDisk.FriendlyName, usbLetter));

            string dpFmt = String.Format(@"select disk {0}
attributes disk clear readonly noerr
online disk noerr
clean
convert mbr
{1}
active
format quick fs=fat32 label=""SRSV2""
assign letter={2}
exit
", targetDisk.DiskNumber, createPartLine, usbLetter);

            await Task.Run(() => RunDiskPartScript(dpFmt, onLog), ct);
            string usbRoot = usbLetter + ":\\";
            WaitForDriveRootReady(usbRoot, 10000);

            if (!Directory.Exists(usbRoot))
                throw new InvalidOperationException("DiskPart formatted USB Disk #" + targetDisk.DiskNumber + " but drive letter " + usbRoot + " did not come online.");

            // Copy Windows Setup files EXCEPT install.wim / install.esd
            if (onProgress != null) onProgress(22, "Copying Windows 11 UEFI/BIOS Setup Files to USB...");
            if (onLog != null) onLog("[INSTALLER] Copying Windows Setup boot & sources files (excluding monolithic install.wim)...");
            await Task.Run(() =>
            {
                CopyDirectoryRecursive(mountedIsoRoot, usbRoot, ct, skipFileNames: new[] { "install.wim", "install.esd" });
                ClearReadOnlyAttributesRecursive(usbRoot);
            }, ct);

            // Handle install.wim -> Export selected edition + DISM /Split-Image into 2047MB install.swm chunks
            string tempScratchWim = Path.Combine(scratchFolder, "_tmp_export_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".wim");
            try
            {
                string targetSourcesDir = Path.Combine(usbRoot, "sources");
                Directory.CreateDirectory(targetSourcesDir);

                long wimLen = new FileInfo(installWimPath).Length;
                bool isEsd = installWimPath.EndsWith(".esd", StringComparison.OrdinalIgnoreCase);

                if (!isEsd && wimLen < 3800000000L)
                {
                    if (onProgress != null) onProgress(50, "Copying install.wim (<4 GB) directly to FAT32 USB...");
                    if (onLog != null) onLog("[INSTALLER] install.wim is under 4 GB (" + PrerequisiteAndHostEngine.FormatBytes(wimLen) + ") — copying directly.");
                    await Task.Run(() => File.Copy(installWimPath, Path.Combine(targetSourcesDir, "install.wim"), true), ct);
                }
                else
                {
                    if (onProgress != null) onProgress(36, String.Format("Exporting Windows Edition Index {0} via DISM...", cfg.WimEditionIndex));
                    if (onLog != null) onLog(String.Format("[DISM] Exporting single-edition Index {0} from {1} ({2}) for FAT32 SWM splitting...",
                        cfg.WimEditionIndex, Path.GetFileName(installWimPath), PrerequisiteAndHostEngine.FormatBytes(wimLen)));

                    await Task.Run(() =>
                    {
                        string expArgs = String.Format("/English /Export-Image /SourceImageFile:\"{0}\" /SourceIndex:{1} /DestinationImageFile:\"{2}\" /Compress:fast",
                            installWimPath, Math.Max(1, cfg.WimEditionIndex), tempScratchWim);
                        RunProcessStreaming("dism.exe", expArgs, line =>
                        {
                            var m = Regex.Match(line, @"(\d{1,3})\.\d%");
                            if (m.Success)
                            {
                                int p;
                                if (int.TryParse(m.Groups[1].Value, out p) && onProgress != null)
                                    onProgress(36 + (int)(p * 0.24), String.Format("Exporting Windows 11 Edition ({0}%)...", p));
                            }
                        }, ct);
                    }, ct);

                    if (onProgress != null) onProgress(62, "Splitting install.wim into FAT32-Safe 2047 MB install.swm chunks...");
                    if (onLog != null) onLog("[DISM] Splitting image into 2047 MB install.swm chunks on USB (official CreateSrsMedia method)...");
                    await Task.Run(() =>
                    {
                        string splitArgs = String.Format("/English /Split-Image /ImageFile:\"{0}\" /SWMFile:\"{1}\" /FileSize:2047",
                            tempScratchWim, Path.Combine(targetSourcesDir, "install.swm"));
                        RunProcessStreaming("dism.exe", splitArgs, line =>
                        {
                            var m = Regex.Match(line, @"(\d{1,3})\.\d%");
                            if (m.Success)
                            {
                                int p;
                                if (int.TryParse(m.Groups[1].Value, out p) && onProgress != null)
                                    onProgress(62 + (int)(p * 0.14), String.Format("Writing split install.swm to USB ({0}%)...", p));
                            }
                        }, ct);
                    }, ct);
                }
            }
            finally
            {
                try { if (File.Exists(tempScratchWim)) File.Delete(tempScratchWim); } catch { }
            }

            // Stage Rigel, OEM Drivers, AutoUnattend.xml, EI.cfg & Clean System Volume Information
            await StageInstallerUsbPayloadAsync(cfg, usbRoot, rigelSourceRoot, driverFolders, onLog, onProgress, ct);

            PrerequisiteAndHostEngine.RunPowerShellCapture(
                String.Format("Write-VolumeCache -DriveLetter '{0}' -ErrorAction SilentlyContinue", usbLetter), 15000);

            if (onLog != null)
                onLog(String.Format("[SUCCESS] Official CreateSrsMedia-compatible MTR Installer USB ready at {0}!", usbRoot));

            return usbRoot;
        }

        private static async Task<string> BuildDualPartitionInstallerUsbAsync(
            UsbMtrBuildConfig cfg,
            UsbDiskInfo targetDisk,
            string mountedIsoRoot,
            string rigelSourceRoot,
            List<string> driverFolders,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            char[] letters = FindUnusedDriveLetters(2);
            char bootLetter = letters[0];
            char dataLetter = letters[1];

            if (onProgress != null) onProgress(14, String.Format("Creating Dual-Partition UEFI Installer on Disk #{0}...", targetDisk.DiskNumber));
            if (onLog != null) onLog(String.Format("[USB-PART] Creating 1 GB FAT32 Boot ({0}:) + NTFS Data ({1}:) on Disk #{2}...", bootLetter, dataLetter, targetDisk.DiskNumber));

            string dpDual = String.Format(@"select disk {0}
attributes disk clear readonly noerr
online disk noerr
clean
convert gpt
create partition primary size=1024
format quick fs=fat32 label=""MTR_BOOT""
assign letter={1}
create partition primary
format quick fs=ntfs label=""MTR_DATA""
assign letter={2}
exit
", targetDisk.DiskNumber, bootLetter, dataLetter);

            await Task.Run(() => RunDiskPartScript(dpDual, onLog), ct);
            string bootRoot = bootLetter + ":\\";
            string dataRoot = dataLetter + ":\\";
            WaitForDriveRootReady(bootRoot, 10000);
            WaitForDriveRootReady(dataRoot, 10000);

            if (onProgress != null) onProgress(22, "Copying UEFI Bootloader & WinPE boot.wim to FAT32 Boot Partition...");
            await Task.Run(() =>
            {
                string[] bootDirs = new[] { "boot", "efi" };
                foreach (string d in bootDirs)
                {
                    string src = Path.Combine(mountedIsoRoot, d);
                    if (Directory.Exists(src)) CopyDirectoryRecursive(src, Path.Combine(bootRoot, d), ct);
                }
                string[] bootFiles = new[] { "bootmgr", "bootmgr.efi", "setup.exe" };
                foreach (string f in bootFiles)
                {
                    string src = Path.Combine(mountedIsoRoot, f);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(bootRoot, f), true);
                }
                string bootSrcDir = Path.Combine(bootRoot, "sources");
                Directory.CreateDirectory(bootSrcDir);
                string bootWimSrc = Path.Combine(mountedIsoRoot, "sources", "boot.wim");
                if (File.Exists(bootWimSrc)) File.Copy(bootWimSrc, Path.Combine(bootSrcDir, "boot.wim"), true);
            }, ct);

            if (onProgress != null) onProgress(38, "Copying Full Windows 11 Enterprise Media (No WIM Split) to NTFS Data Partition...");
            if (onLog != null) onLog("[INSTALLER] Copying full Windows 11 Setup media to NTFS partition " + dataRoot + " ...");
            await Task.Run(() =>
            {
                CopyDirectoryRecursive(mountedIsoRoot, dataRoot, ct);
                ClearReadOnlyAttributesRecursive(dataRoot);
            }, ct);

            await StageInstallerUsbPayloadAsync(cfg, dataRoot, rigelSourceRoot, driverFolders, onLog, onProgress, ct);

            // Mirror AutoUnattend.xml to FAT32 boot root as well so WinPE finds it immediately
            File.WriteAllText(Path.Combine(bootRoot, "AutoUnattend.xml"), GenerateInstallerAutoUnattendXml(cfg), new UTF8Encoding(false));

            PrerequisiteAndHostEngine.RunPowerShellCapture(
                String.Format("Write-VolumeCache -DriveLetter '{0}' -ErrorAction SilentlyContinue; Write-VolumeCache -DriveLetter '{1}' -ErrorAction SilentlyContinue",
                    bootLetter, dataLetter), 15000);

            return dataRoot;
        }

        private static async Task StageInstallerUsbPayloadAsync(
            UsbMtrBuildConfig cfg,
            string installerRoot,
            string rigelSourceRoot,
            List<string> driverFolders,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            if (onProgress != null) onProgress(78, "Staging Rigel 5.7.112.0, OEM Drivers & AutoUnattend.xml onto Installer USB...");
            if (onLog != null) onLog("[RIGEL] Copying $oem$\\$1\\Rigel + Provisioning 11_25H2 + OEM Drivers + AutoUnattend.xml...");

            await Task.Run(() =>
            {
                string oemTargetRoot = Path.Combine(installerRoot, "$oem$", "$1");
                Directory.CreateDirectory(oemTargetRoot);
                StageRigelAndHooksIntoTargetRoot(cfg, oemTargetRoot, rigelSourceRoot, onLog);

                // Copy RecoveryTool.ps1 from kit root if present
                string recTool = Path.Combine(rigelSourceRoot, "RecoveryTool.ps1");
                if (File.Exists(recTool))
                    File.Copy(recTool, Path.Combine(installerRoot, "RecoveryTool.ps1"), true);

                // Stage Out-of-Box Drivers (matches AutoUnattend.xml %configsetroot%\AutoUnattend_Files\DistShare\Out-of-Box Drivers)
                string oobDriversDir = Path.Combine(installerRoot, "AutoUnattend_Files", "DistShare", "Out-of-Box Drivers");
                Directory.CreateDirectory(oobDriversDir);
                if (driverFolders != null)
                {
                    foreach (string drvDir in driverFolders)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!Directory.Exists(drvDir)) continue;
                        string subName = Path.GetFileName(drvDir.TrimEnd('\\'));
                        if (String.IsNullOrWhiteSpace(subName)) subName = "CustomDrivers";
                        CopyDirectoryRecursive(drvDir, Path.Combine(oobDriversDir, subName), ct);
                    }
                }

                // Root AutoUnattend.xml + Inner Recovery AutoUnattend.xml (matching CreateSrsMedia.ps1 lines 1640-1662)
                string rootXml = GenerateInstallerAutoUnattendXml(cfg, forceRebootForInnerRecovery: false);
                string innerXml = GenerateInstallerAutoUnattendXml(cfg, forceRebootForInnerRecovery: true);
                File.WriteAllText(Path.Combine(installerRoot, "AutoUnattend.xml"), rootXml, new UTF8Encoding(false));

                string innerProvDir = Path.Combine(oemTargetRoot, "Rigel", "x64", "Scripts", "Provisioning");
                Directory.CreateDirectory(innerProvDir);
                File.WriteAllText(Path.Combine(innerProvDir, "AutoUnattend.xml"), innerXml, new UTF8Encoding(false));

                // sources\EI.cfg
                string sourcesDir = Path.Combine(installerRoot, "sources");
                Directory.CreateDirectory(sourcesDir);
                File.WriteAllText(Path.Combine(sourcesDir, "EI.cfg"), GenerateEiCfg(cfg.IsOemLicensingChannel), Encoding.ASCII);

                // Delete System Volume Information (CreateSrsMedia.ps1 line 1698 workaround for Windows Setup ConfigSet errors)
                try
                {
                    string svi = Path.Combine(installerRoot, "System Volume Information");
                    if (Directory.Exists(svi)) Directory.Delete(svi, true);
                }
                catch { }
            }, ct);
        }

        // =========================================================================
        // MODE 2: BOOTABLE UNATTENDED MTR ISO (FOR RUFUS / VENTOY / ARCHIVE)
        // =========================================================================

        private static async Task BuildBootableIsoInternalAsync(
            UsbMtrBuildConfig cfg,
            string mountedIsoRoot,
            string outputIsoPath,
            string rigelSourceRoot,
            List<string> driverFolders,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            bool oscShared;
            string oscdimgExe = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("oscdimg.exe", out oscShared);
            if (!File.Exists(oscdimgExe))
                oscdimgExe = @"C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe";
            if (!File.Exists(oscdimgExe))
                throw new FileNotFoundException("oscdimg.exe is required to build a bootable ISO. Download Windows ADK tools in Stage 1.", oscdimgExe);

            string stageDir = Path.Combine(Path.GetDirectoryName(outputIsoPath), "_iso_stage_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                Directory.CreateDirectory(stageDir);
                if (onProgress != null) onProgress(30, "Staging Windows 11 Setup Media for ISO Mastering...");
                if (onLog != null) onLog("[ISO-BUILD] Staging Windows 11 Setup media...");

                await Task.Run(() =>
                {
                    CopyDirectoryRecursive(mountedIsoRoot, stageDir, ct);
                    ClearReadOnlyAttributesRecursive(stageDir);
                }, ct);

                await StageInstallerUsbPayloadAsync(cfg, stageDir, rigelSourceRoot, driverFolders, onLog, onProgress, ct);

                if (onProgress != null) onProgress(84, "Mastering Bootable UEFI/BIOS ISO with oscdimg.exe...");
                if (onLog != null) onLog("[ISO-BUILD] Mastering UEFI bootable ISO " + Path.GetFileName(outputIsoPath) + " ...");

                bool dummy;
                string etfsBoot = Path.Combine(stageDir, "boot", "etfsboot.com");
                if (!File.Exists(etfsBoot)) etfsBoot = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("etfsboot.com", out dummy);

                string efiSys = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("efisys_noprompt.bin", out dummy);
                if (!File.Exists(efiSys)) efiSys = Path.Combine(stageDir, "efi", "microsoft", "boot", "efisys_noprompt.bin");
                if (!File.Exists(efiSys)) efiSys = Path.Combine(stageDir, "efi", "microsoft", "boot", "efisys.bin");

                if (File.Exists(outputIsoPath)) File.Delete(outputIsoPath);

                await Task.Run(() =>
                {
                    string oscArgs = String.Format("-m -o -u2 -udfver102 -l\"MTR_WIN11_USB\" -bootdata:2#p0,e,b\"{0}\"#pEF,e,b\"{1}\" \"{2}\" \"{3}\"",
                        etfsBoot, efiSys, stageDir.TrimEnd('\\'), outputIsoPath);
                    RunProcessStreaming(oscdimgExe, oscArgs, null, ct);
                }, ct);

                if (onLog != null)
                    onLog(String.Format("[ISO-BUILD] Created bootable unattended MTR ISO: {0} ({1}).",
                        outputIsoPath, PrerequisiteAndHostEngine.FormatBytes(new FileInfo(outputIsoPath).Length)));
            }
            finally
            {
                if (Directory.Exists(stageDir))
                {
                    try { ClearReadOnlyAttributesRecursive(stageDir); Directory.Delete(stageDir, true); } catch { }
                }
            }
        }

        // =========================================================================
        // SHARED RIGEL STAGING, DISKPART & PROCESS HELPERS
        // =========================================================================

        private static void StageRigelAndHooksIntoTargetRoot(
            UsbMtrBuildConfig cfg,
            string targetSystemDriveRoot,
            string rigelSourceRoot,
            Action<string> onLog)
        {
            string srcRigel = Path.Combine(rigelSourceRoot, "$oem$", "$1", "Rigel");
            string dstRigel = Path.Combine(targetSystemDriveRoot, "Rigel");
            CopyDirectoryRecursive(srcRigel, dstRigel, CancellationToken.None);

            // Prefer 11_25H2 provisioning scripts (supports 26100/26200), fallback to 11_24H2
            string prov11 = Path.Combine(rigelSourceRoot, "Provisioning", "11_25H2");
            if (!Directory.Exists(prov11))
                prov11 = Path.Combine(rigelSourceRoot, "Provisioning", "11_24H2");

            string dstProv = Path.Combine(dstRigel, "x64", "Scripts", "Provisioning");
            Directory.CreateDirectory(dstProv);
            if (Directory.Exists(prov11))
            {
                foreach (string f in Directory.GetFiles(prov11))
                    File.Copy(f, Path.Combine(dstProv, Path.GetFileName(f)), true);
            }

            string simRoot = Path.Combine(dstRigel, "SimPeripherals");
            Directory.CreateDirectory(simRoot);

            bool sharedFlag;
            string vbDir = PrerequisiteAndHostEngine.ResolvePrerequisiteDirectory("VBCABLE", out sharedFlag);
            if (cfg.InjectVirtualAudioVbCable && Directory.Exists(vbDir))
            {
                if (onLog != null) onLog("[PERIPHERALS] Staging optional VB-Audio Virtual Cable driver...");
                CopyDirectoryRecursive(vbDir, Path.Combine(simRoot, "VBCABLE"), CancellationToken.None);
            }

            string ucDir = PrerequisiteAndHostEngine.ResolvePrerequisiteDirectory("UnityCapture", out sharedFlag);
            if (cfg.InjectVirtualCamera && Directory.Exists(ucDir))
            {
                if (onLog != null) onLog("[PERIPHERALS] Staging optional Virtual Camera (" + cfg.VirtualCameraName + ")...");
                CopyDirectoryRecursive(ucDir, Path.Combine(simRoot, "UnityCapture"), CancellationToken.None);
            }

            string pmpMsi = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("ManagedRoomsInstaller.msi", out sharedFlag);
            if (cfg.InjectProManagementAgent && File.Exists(pmpMsi))
            {
                if (onLog != null) onLog("[PMP] Staging Microsoft Teams Rooms Pro Management Portal Agent MSI...");
                string pmpDst = Path.Combine(simRoot, "PMP");
                Directory.CreateDirectory(pmpDst);
                File.Copy(pmpMsi, Path.Combine(pmpDst, "ManagedRoomsInstaller.msi"), true);
            }

            File.WriteAllText(Path.Combine(simRoot, "SkypeSettings.template.xml"), GenerateSkypeSettingsXml(cfg), new UTF8Encoding(false));

            string hooksDir = Path.Combine(dstRigel, "AdminHookScripts");
            Directory.CreateDirectory(hooksDir);
            File.WriteAllText(Path.Combine(hooksDir, "OEMImaging.ps1"), GenerateOemImagingHookScript(cfg), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(hooksDir, "OEMFirstRun.ps1"), GenerateOemFirstRunHookScript(cfg), new UTF8Encoding(true));

            string labTools = Path.Combine(dstRigel, "LabTools");
            Directory.CreateDirectory(labTools);
            File.WriteAllText(Path.Combine(labTools, "Reapply-SkypeSettings.ps1"),
                "Copy-Item 'C:\\Rigel\\SimPeripherals\\SkypeSettings.template.xml' 'C:\\Users\\Skype\\AppData\\Local\\Packages\\Microsoft.SkypeRoomSystem_8wekyb3d8bbwe\\LocalState\\SkypeSettings.xml' -Force\r\nicacls.exe 'C:\\Users\\Skype\\AppData\\Local\\Packages\\Microsoft.SkypeRoomSystem_8wekyb3d8bbwe\\LocalState' /grant 'Skype:(OI)(CI)F' /T /C\r\nRestart-Computer -Force\r\n",
                new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(labTools, "Check-MTRHealth.ps1"),
                "Write-Host '=== Microsoft Teams Rooms USB Appliance Diagnostic ===' -ForegroundColor Cyan\r\nGet-AppxPackage Microsoft.SkypeRoomSystem -AllUsers | Select-Object Name, Version, PackageUserInformation\r\nGet-AppxPackage MSTeamsRooms -AllUsers | Select-Object Name, Version\r\nGet-CimInstance Win32_SoundDevice | Select-Object Name, Status\r\nGet-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\PPI\\SkypeSettings\\PMPAgentInstall' -ErrorAction SilentlyContinue\r\nGet-EventLog -LogName 'ScriptLaunch' -Newest 15 -ErrorAction SilentlyContinue | Format-Table TimeGenerated, EntryType, EventID, Message -Wrap\r\n",
                new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(labTools, "USB-Boot-Info.txt"),
                String.Format("Built by TeamsRoomsUsbStudio v2.0 on {0:yyyy-MM-dd HH:mm:ss}\r\nMode: {1}\r\nHostname: {2}\r\nOEM: {3} {4}\r\nDriver Pack: {5}\r\n",
                    DateTime.Now, cfg.BuildMode, SanitizeHostname(cfg.ComputerHostname), cfg.OemManufacturer, cfg.OemModel, cfg.SelectedDriverPackId),
                new UTF8Encoding(false));
        }

        private static char[] FindUnusedDriveLetters(int count)
        {
            var used = new HashSet<char>(
                DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])));
            var picked = new List<char>();
            for (char c = 'W'; c >= 'G'; c--)
            {
                if (!used.Contains(c))
                {
                    picked.Add(c);
                    if (picked.Count == count)
                    {
                        picked.Reverse();
                        return picked.ToArray();
                    }
                }
            }
            throw new InvalidOperationException("Could not find " + count + " unused drive letter(s) on this host.");
        }

        private static void WaitForDriveRootReady(string rootPath, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (Directory.Exists(rootPath)) return;
                Thread.Sleep(250);
            }
        }

        internal static void RunDiskPartScript(string scriptContent, Action<string> onLog)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "mtr_usb_dp_" + Guid.NewGuid().ToString("N") + ".txt");
            var captured = new StringBuilder();
            try
            {
                File.WriteAllText(tmp, scriptContent, Encoding.ASCII);
                RunProcessStreaming("diskpart.exe", String.Format("/s \"{0}\"", tmp), l =>
                {
                    if (l != null)
                    {
                        lock (captured) captured.AppendLine(l);
                        if (onLog != null && !String.IsNullOrWhiteSpace(l) && !l.StartsWith("Microsoft DiskPart") && !l.StartsWith("Copyright"))
                            onLog("[DISKPART] " + l.Trim());
                    }
                }, CancellationToken.None);

                string full = captured.ToString();
                if (full.IndexOf("DiskPart has encountered an error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    full.IndexOf("Virtual Disk Service error", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    throw new InvalidOperationException("DiskPart reported an imaging error:\r\n" + full.Trim());
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        internal static void CopyDirectoryRecursive(string sourceDir, string targetDir, CancellationToken ct, string[] skipFileNames = null)
        {
            Directory.CreateDirectory(targetDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                ct.ThrowIfCancellationRequested();
                string fileName = Path.GetFileName(file);
                if (skipFileNames != null && skipFileNames.Any(s => fileName.Equals(s, StringComparison.OrdinalIgnoreCase)))
                    continue;
                string dst = Path.Combine(targetDir, fileName);
                File.Copy(file, dst, true);
            }
            foreach (string dir in Directory.GetDirectories(sourceDir))
            {
                ct.ThrowIfCancellationRequested();
                string name = Path.GetFileName(dir);
                if (name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase))
                    continue;
                CopyDirectoryRecursive(dir, Path.Combine(targetDir, name), ct, skipFileNames);
            }
        }

        private static void ClearReadOnlyAttributesRecursive(string dir)
        {
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var attr = File.GetAttributes(f);
                    if ((attr & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                        File.SetAttributes(f, attr & ~FileAttributes.ReadOnly);
                }
                catch { }
            }
        }

        internal static void RunProcessStreaming(
            string fileName,
            string arguments,
            Action<string> onLine,
            CancellationToken ct,
            bool allowNonZeroExit = false)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            var errTail = new StringBuilder();
            using (var proc = new Process())
            {
                proc.StartInfo = psi;
                proc.OutputDataReceived += (s, e) =>
                {
                    if (e.Data != null)
                    {
                        if (onLine != null) onLine(e.Data);
                        lock (errTail)
                        {
                            if (errTail.Length > 4000) errTail.Remove(0, 2000);
                            errTail.AppendLine(e.Data);
                        }
                    }
                };
                proc.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data != null)
                    {
                        if (onLine != null) onLine(e.Data);
                        lock (errTail)
                        {
                            if (errTail.Length > 4000) errTail.Remove(0, 2000);
                            errTail.AppendLine(e.Data);
                        }
                    }
                };

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                while (!proc.WaitForExit(400))
                {
                    if (ct.IsCancellationRequested)
                    {
                        try { proc.Kill(); } catch { }
                        ct.ThrowIfCancellationRequested();
                    }
                }
                proc.WaitForExit();

                if (!allowNonZeroExit && proc.ExitCode != 0)
                {
                    throw new InvalidOperationException(String.Format(
                        "Command '{0} {1}' exited with code {2}. Details:\r\n{3}",
                        Path.GetFileName(fileName), arguments, proc.ExitCode, errTail.ToString().Trim()));
                }
            }
        }
    }
}
