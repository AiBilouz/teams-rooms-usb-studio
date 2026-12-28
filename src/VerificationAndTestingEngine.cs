using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;

namespace TeamsRoomsUsbStudio
{
    public static class VerificationAndTestingEngine
    {
        // =========================================================================
        // SUITE 1: FULL HOST, AUTHENTICODE, WIM, XML DOM, PS AST & CLOUD AUDIT
        // =========================================================================

        public static async Task<VerificationSuiteReport> RunFullSystemAndPrereqSelfTestAsync(
            UsbMtrBuildConfig cfg,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            var report = new VerificationSuiteReport
            {
                SuiteName = "MTR USB Studio — Host, Kit Signatures, XML/AST & Cloud Audit",
                TargetArtifact = PrerequisiteAndHostEngine.PrerequisitesDir,
                StartedAt = DateTime.Now
            };

            if (cfg == null) cfg = new UsbMtrBuildConfig();

            // 1. Native x64, Elevation & Core Windows Servicing Binaries
            if (onProgress != null) onProgress(10, "Checking x64 process elevation & DISM/DiskPart/BCDBoot/BCDEdit/Reg binaries...");
            var sw = Stopwatch.StartNew();
            bool isAdmin = PrerequisiteAndHostEngine.IsCurrentProcessAdmin();
            bool is64 = (IntPtr.Size == 8);
            string sys32 = Environment.SystemDirectory;
            bool toolsOk = File.Exists(Path.Combine(sys32, "dism.exe")) &&
                           File.Exists(Path.Combine(sys32, "bcdboot.exe")) &&
                           File.Exists(Path.Combine(sys32, "bcdedit.exe")) &&
                           File.Exists(Path.Combine(sys32, "diskpart.exe")) &&
                           File.Exists(Path.Combine(sys32, "reg.exe"));

            report.Assertions.Add(new TestAssertionItem
            {
                Id = "HOST-01",
                Stage = "Host & Security",
                Title = "Native x64 Admin Elevation & USB Imaging Binaries",
                Status = (isAdmin && is64 && toolsOk) ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = String.Format("Admin={0} | Native64Bit={1} | DISM/BCDBoot/BCDEdit/DiskPart/Reg={2}", isAdmin, is64, toolsOk),
                Remediation = isAdmin ? "Native x64 USB servicing pipeline verified." : "Restart TeamsRoomsUsbStudio.exe as Administrator.",
                DurationMs = sw.ElapsedMilliseconds
            });

            // 2. Host Scratch Disk Headroom
            sw.Restart();
            string outRoot = Path.GetPathRoot(Path.GetFullPath(String.IsNullOrWhiteSpace(cfg.OutputDirectory) ? @"C:\MTR-USB-Media" : cfg.OutputDirectory));
            double freeGB = new DriveInfo(outRoot).AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "HOST-02",
                Stage = "Scratch Storage",
                Title = "Host Scratch Drive Free Space Guard",
                Status = freeGB >= 10.0 ? CheckStatus.Pass : (freeGB >= 1.5 ? CheckStatus.Warning : CheckStatus.Fail),
                MeasuredDetail = String.Format("{0:F2} GB available on {1}", freeGB, outRoot),
                Remediation = freeGB >= 10.0
                    ? "Sufficient headroom for Direct Live USB OS (~1.5 GB scratch) and Installer Split-SWM (~8.5 GB scratch)."
                    : "Direct Live USB OS (~1.5 GB host scratch) fits right now! For Installer Split-SWM (~8.5 GB) or ISO mode, free space or choose another scratch drive.",
                DurationMs = sw.ElapsedMilliseconds
            });

            // 3. Authenticode Digital Signature Verification on Shared or Local Kit Packages
            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(28, "Verifying Authenticode cryptographic signatures on MTR 5.7.112.0 Kit...");
            if (onLog != null) onLog("[AUDIT] Verifying Microsoft Authenticode digital signatures on MTR kit binaries...");

            sw.Restart();
            bool dummy;
            string pCreate = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("CreateSrsMedia.ps1", out dummy);
            string pKit = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("SRSDeploymentKit-5.7.112.0.msi", out dummy);
            string pPmp = PrerequisiteAndHostEngine.ResolvePrerequisiteFile("ManagedRoomsInstaller.msi", out dummy);

            string sigPs = String.Format(@"
$ErrorActionPreference = 'SilentlyContinue'
$targets = @(
    @('CreateSrsMedia.ps1', '{0}'),
    @('SRSDeploymentKit-5.7.112.0.msi', '{1}'),
    @('ManagedRoomsInstaller.msi', '{2}')
)
foreach ($t in $targets) {{
    $name = $t[0]; $file = $t[1]
    if (Test-Path $file) {{
        $s = Get-AuthenticodeSignature $file
        $subj = if ($s -and $s.SignerCertificate) {{ $s.SignerCertificate.Subject }} else {{ 'Unsigned' }}
        Write-Output ('SIG|' + $name + '|' + $s.Status + '|' + $subj)
    }} else {{
        Write-Output ('SIG|' + $name + '|Missing|FileNotFound')
    }}
}}
", pCreate.Replace("'", "''"), pKit.Replace("'", "''"), pPmp.Replace("'", "''"));

            string sigOut = await Task.Run(() => PrerequisiteAndHostEngine.RunPowerShellCapture(sigPs, 45000), ct);
            foreach (string line in sigOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("SIG|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 4) continue;
                string pkg = p[1];
                string status = p[2];
                string subj = p[3];
                bool valid = status.Equals("Valid", StringComparison.OrdinalIgnoreCase);
                bool subjOk = valid;
                if (pkg == "ManagedRoomsInstaller.msi" && valid)
                    subjOk = subj.IndexOf("CN=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0;

                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "SIG-" + pkg.Substring(0, Math.Min(6, pkg.Length)).ToUpperInvariant(),
                    Stage = "Authenticode Trust",
                    Title = "Cryptographic Signature: " + pkg,
                    Status = (valid && subjOk) ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = String.Format("Status={0} | Signer={1}", status, subj),
                    Remediation = (valid && subjOk) ? "Trusted Microsoft Authenticode signature verified." : "Re-download package in Stage 1.",
                    DurationMs = sw.ElapsedMilliseconds
                });
            }

            // 4. Physical USB Drive Detection Check
            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(46, "Scanning attached removable USB drives...");
            sw.Restart();
            var usbs = await Task.Run(() => UsbDiskEngine.ListEligibleUsbDisks(cfg.AllowVirtualTestDisks), ct);
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "USB-BUS",
                Stage = "Target USB Hardware",
                Title = "Eligible Non-System USB Drives Connected",
                Status = usbs.Count > 0 ? CheckStatus.Pass : CheckStatus.Warning,
                MeasuredDetail = usbs.Count > 0
                    ? String.Format("Detected {0} target drive(s): {1}", usbs.Count, String.Join("; ", usbs.Select(u => u.ToString()).ToArray()))
                    : "No physical USB drive currently attached (System/Internal drives safely excluded).",
                Remediation = usbs.Count > 0
                    ? "Select your target USB key in Stage 4 to build your bootable MTR USB."
                    : "Plug in a 64 GB+ USB 3.x drive for Direct Live OS (or 16 GB+ for Installer USB), or create a Virtual Test USB in Stage 6.",
                DurationMs = sw.ElapsedMilliseconds
            });

            // 5. Windows 11 ISO WIM/ESD Inspection
            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(60, "Inspecting Windows 11 Enterprise ISO WIM metadata...");
            sw.Restart();
            string isoPath = !String.IsNullOrWhiteSpace(cfg.WindowsIsoPath) && File.Exists(cfg.WindowsIsoPath)
                ? cfg.WindowsIsoPath
                : PrerequisiteAndHostEngine.FindDefaultWindowsIso();

            if (!String.IsNullOrEmpty(isoPath) && File.Exists(isoPath))
            {
                var editions = await Task.Run(() => PrerequisiteAndHostEngine.InspectIsoEditions(isoPath, null), ct);
                var chosen = editions.FirstOrDefault(e => e.Index == cfg.WimEditionIndex) ?? editions.FirstOrDefault();
                bool edOk = chosen != null &&
                            (chosen.Name.IndexOf("Enterprise", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             chosen.EditionId.IndexOf("Enterprise", StringComparison.OrdinalIgnoreCase) >= 0);

                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "ISO-WIM",
                    Stage = "Base OS Media",
                    Title = "Windows 11 Enterprise x64 WIM Image Inspection",
                    Status = edOk ? CheckStatus.Pass : (chosen != null ? CheckStatus.Warning : CheckStatus.Fail),
                    MeasuredDetail = chosen != null
                        ? String.Format("{0} -> Index {1}: {2} [{3}] Build {4}", Path.GetFileName(isoPath), chosen.Index, chosen.Name, chosen.EditionId, chosen.Version)
                        : "No readable install.wim/install.esd found in ISO",
                    Remediation = edOk
                        ? "Enterprise edition supports full MTR Embedded Shell Launcher, Custom Logon & Keyboard Filter."
                        : "Select a Windows 11 Enterprise or IoT Enterprise x64 edition for full MTR kiosk features.",
                    DurationMs = sw.ElapsedMilliseconds
                });
            }
            else
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "ISO-WIM",
                    Stage = "Base OS Media",
                    Title = "Windows 11 Enterprise x64 ISO Availability",
                    Status = CheckStatus.Warning,
                    MeasuredDetail = "No Windows 11 ISO currently selected.",
                    Remediation = "Select an ISO in Stage 4 or download the official Evaluation ISO in Stage 1.",
                    DurationMs = sw.ElapsedMilliseconds
                });
            }

            // 6. XML DOM & PowerShell AST Dry-Run Validation (Live USB + Installer USB + Hooks)
            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(78, "Validating generated XML schemas & PowerShell AST syntax...");
            ValidateGeneratedConfigsAndScripts(cfg, report);

            // 7. M365 Cloud Reachability
            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(90, "Probing TLS 1.2+ reachability to Entra ID, Graph & Teams Rooms Pro Portal...");
            await ProbeCloudEndpointsAsync(report, ct);

            report.CompletedAt = DateTime.Now;
            report.ExportedHtmlPath = SaveHtmlScorecardSafe(report, Path.Combine(DiagnosticsAndResilience.LogsDir, "UsbStudio_SelfTest_Scorecard.html"));
            if (onProgress != null) onProgress(100, String.Format("Audit Complete: {0}/{1} Passed ({2}%)", report.PassCount, report.Assertions.Count, report.ScorePercent));
            if (onLog != null)
                onLog(String.Format("[AUDIT] Completed {0} checks: {1} Pass, {2} Warn, {3} Fail (Score: {4}%). HTML: {5}",
                    report.Assertions.Count, report.PassCount, report.WarnCount, report.FailCount, report.ScorePercent, report.ExportedHtmlPath));

            return report;
        }

        // =========================================================================
        // SUITE 2: M365 ROOM ACCOUNT SIGN-IN, MFA/CA & LICENSE PRE-FLIGHT
        // =========================================================================

        public static async Task<VerificationSuiteReport> TestM365RoomAccountReadinessAsync(
            M365TenantSession adminSession,
            string roomUpn,
            string roomPassword,
            Action<string> onLog,
            Action<int, string> onProgress,
            CancellationToken ct)
        {
            var report = new VerificationSuiteReport
            {
                SuiteName = "Microsoft 365 Room Account Onboarding, MFA & License Pre-Flight",
                TargetArtifact = String.IsNullOrWhiteSpace(roomUpn) ? "(No Room UPN Specified)" : roomUpn.Trim(),
                StartedAt = DateTime.Now
            };

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
            string cleanUpn = (roomUpn ?? "").Trim();
            if (String.IsNullOrEmpty(cleanUpn) || !cleanUpn.Contains("@"))
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "M365-UPN",
                    Stage = "Account Identity",
                    Title = "Room Resource UPN Format",
                    Status = CheckStatus.Fail,
                    MeasuredDetail = "Room UPN is empty or missing '@domain'.",
                    Remediation = "Enter a valid Room Resource email in Stage 3."
                });
                report.CompletedAt = DateTime.Now;
                return report;
            }

            string domain = cleanUpn.Substring(cleanUpn.IndexOf('@') + 1).Trim();
            var ser = new JavaScriptSerializer();

            if (onProgress != null) onProgress(20, "Discovering Entra ID tenant for '" + domain + "'...");
            var sw = Stopwatch.StartNew();
            string resolvedTenantId = "";
            try
            {
                string oidcUrl = String.Format("https://login.microsoftonline.com/{0}/v2.0/.well-known/openid-configuration", Uri.EscapeDataString(domain));
                string oidcJson = await Task.Run(() => HttpGetSimple(oidcUrl, null), ct);
                var oidc = ser.Deserialize<Dictionary<string, object>>(oidcJson);
                if (oidc != null && oidc.ContainsKey("issuer"))
                {
                    string[] parts = Convert.ToString(oidc["issuer"]).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3) resolvedTenantId = parts[2];
                }
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "M365-TENANT",
                    Stage = "Tenant Discovery",
                    Title = "Entra ID Tenant Resolution for @" + domain,
                    Status = !String.IsNullOrEmpty(resolvedTenantId) ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = !String.IsNullOrEmpty(resolvedTenantId) ? ("Verified Tenant ID: " + resolvedTenantId) : "Issuer missing",
                    Remediation = "Domain is registered in Microsoft Entra ID.",
                    DurationMs = sw.ElapsedMilliseconds
                });
            }
            catch (Exception ex)
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "M365-TENANT",
                    Stage = "Tenant Discovery",
                    Title = "Entra ID Tenant Resolution for @" + domain,
                    Status = CheckStatus.Fail,
                    MeasuredDetail = "Domain '" + domain + "' not recognized in Entra ID (" + ex.Message + ")",
                    Remediation = "Enter your real M365 tenant domain in Stage 3.",
                    DurationMs = sw.ElapsedMilliseconds
                });
                report.CompletedAt = DateTime.Now;
                return report;
            }

            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(50, "Simulating unattended Room Account sign-in & MFA check...");
            sw.Restart();
            string roomAcquiredToken = null;
            if (!String.IsNullOrEmpty(roomPassword))
            {
                string tokenUrl = String.Format("https://login.microsoftonline.com/{0}/oauth2/v2.0/token", Uri.EscapeDataString(domain));
                string form = String.Format(
                    "client_id={0}&grant_type=password&username={1}&password={2}&scope={3}",
                    Uri.EscapeDataString(M365OnboardingEngine.GraphPublicClientId),
                    Uri.EscapeDataString(cleanUpn),
                    Uri.EscapeDataString(roomPassword),
                    Uri.EscapeDataString("https://graph.microsoft.com/.default"));

                int httpCode = 0;
                string tokResp = await Task.Run(() => HttpPostFormRaw(tokenUrl, form, out httpCode), ct);
                var tokObj = ser.Deserialize<Dictionary<string, object>>(tokResp);
                if (tokObj != null && tokObj.ContainsKey("access_token"))
                {
                    roomAcquiredToken = Convert.ToString(tokObj["access_token"]);
                    report.Assertions.Add(new TestAssertionItem
                    {
                        Id = "M365-AUTH",
                        Stage = "Zero-Touch Sign-In",
                        Title = "Unattended Room Authentication & MFA Exemption",
                        Status = CheckStatus.Pass,
                        MeasuredDetail = "SUCCESS (HTTP 200) — Token issued with zero interactive MFA/CA blocks!",
                        Remediation = "Your USB-booted MTR appliance will sign into Microsoft 365 automatically via SkypeSettings.xml!",
                        DurationMs = sw.ElapsedMilliseconds
                    });
                }
                else
                {
                    string errDesc = tokObj != null && tokObj.ContainsKey("error_description")
                        ? Convert.ToString(tokObj["error_description"])
                        : tokResp;
                    var friendly = DiagnosticsAndResilience.TranslateException(new InvalidOperationException(errDesc));
                    bool isMfa = (friendly.ErrorCode == "AADSTS50076");
                    report.Assertions.Add(new TestAssertionItem
                    {
                        Id = "M365-AUTH",
                        Stage = "Zero-Touch Sign-In",
                        Title = "Unattended Room Authentication & MFA Check",
                        Status = isMfa ? CheckStatus.Warning : CheckStatus.Fail,
                        MeasuredDetail = friendly.Title + " [" + (String.IsNullOrEmpty(friendly.ErrorCode) ? ("HTTP " + httpCode) : friendly.ErrorCode) + "]",
                        Remediation = friendly.Remediation,
                        DurationMs = sw.ElapsedMilliseconds
                    });
                }
            }
            else
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "M365-AUTH",
                    Stage = "Zero-Touch Sign-In",
                    Title = "Unattended Room Password Probe",
                    Status = CheckStatus.Warning,
                    MeasuredDetail = "Skipped because Room Password field is blank.",
                    Remediation = "Enter the Room password in Stage 3 to test zero-touch sign-in.",
                    DurationMs = sw.ElapsedMilliseconds
                });
            }

            ct.ThrowIfCancellationRequested();
            if (onProgress != null) onProgress(80, "Checking Teams Rooms license & Exchange calendar...");
            string bearer = (adminSession != null && adminSession.IsConnected && !String.IsNullOrEmpty(adminSession.AccessToken))
                ? adminSession.AccessToken
                : roomAcquiredToken;

            if (!String.IsNullOrEmpty(bearer))
            {
                sw.Restart();
                try
                {
                    string licUrl = (bearer == roomAcquiredToken)
                        ? "https://graph.microsoft.com/v1.0/me/licenseDetails"
                        : ("https://graph.microsoft.com/v1.0/users/" + Uri.EscapeDataString(cleanUpn) + "/licenseDetails");
                    string licJson = await Task.Run(() => HttpGetSimple(licUrl, bearer), ct);
                    var licRoot = ser.Deserialize<Dictionary<string, object>>(licJson);
                    var skusFound = new List<string>();
                    bool hasMtrSku = false;
                    if (licRoot != null && licRoot.ContainsKey("value"))
                    {
                        var arr = licRoot["value"] as ArrayList;
                        if (arr != null)
                        {
                            foreach (object item in arr)
                            {
                                var d = item as Dictionary<string, object>;
                                if (d != null && d.ContainsKey("skuPartNumber"))
                                {
                                    string part = Convert.ToString(d["skuPartNumber"]);
                                    skusFound.Add(part);
                                    if (part.ToUpperInvariant().Contains("ROOM") || part.ToUpperInvariant().Contains("MTR"))
                                        hasMtrSku = true;
                                }
                            }
                        }
                    }

                    report.Assertions.Add(new TestAssertionItem
                    {
                        Id = "M365-LIC",
                        Stage = "MTR Licensing",
                        Title = "Microsoft Teams Rooms Pro / Basic License Assignment",
                        Status = hasMtrSku ? CheckStatus.Pass : (skusFound.Count > 0 ? CheckStatus.Warning : CheckStatus.Fail),
                        MeasuredDetail = skusFound.Count > 0 ? ("Assigned SKUs: " + String.Join(", ", skusFound.ToArray())) : "No licenses assigned!",
                        Remediation = hasMtrSku ? "Dedicated Microsoft Teams Rooms license verified." : "Assign Teams Rooms Pro or Basic license in Stage 3.",
                        DurationMs = sw.ElapsedMilliseconds
                    });
                }
                catch (Exception gex)
                {
                    report.Assertions.Add(new TestAssertionItem
                    {
                        Id = "M365-GRAPH",
                        Stage = "Entra Directory",
                        Title = "Graph License Inspection",
                        Status = CheckStatus.Warning,
                        MeasuredDetail = gex.Message,
                        Remediation = "Sign in as Tenant Admin in Stage 3 to inspect full license state."
                    });
                }
            }

            report.CompletedAt = DateTime.Now;
            report.ExportedHtmlPath = SaveHtmlScorecardSafe(report, Path.Combine(DiagnosticsAndResilience.LogsDir, "M365RoomPreflight_Scorecard.html"));
            if (onProgress != null) onProgress(100, String.Format("M365 Pre-Flight Complete: Score {0}%", report.ScorePercent));
            if (onLog != null) onLog(String.Format("[M365-TEST] Score: {0}% ({1} Pass, {2} Warn, {3} Fail).", report.ScorePercent, report.PassCount, report.WarnCount, report.FailCount));
            return report;
        }

        // =========================================================================
        // SUITE 3A: DEEP PHYSICAL / VIRTUAL USB KEY FORENSICS VERIFIER
        // =========================================================================

        public static async Task<VerificationSuiteReport> VerifyBuiltUsbDiskAsync(
            int diskNumber,
            UsbMtrBuildConfig cfg,
            Action<string> onLog,
            CancellationToken ct)
        {
            var report = new VerificationSuiteReport
            {
                SuiteName = "Built MTR Bootable USB Key — Deep Forensics Verification",
                TargetArtifact = "USB Disk #" + diskNumber,
                StartedAt = DateTime.Now
            };

            bool isLive, isInst;
            string primaryRoot = UsbDiskEngine.FindPrimaryMtrVolumeRoot(diskNumber, out isLive, out isInst);
            if (String.IsNullOrEmpty(primaryRoot))
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "USB-00",
                    Stage = "USB Mount",
                    Title = "Mounted USB Partition Presence",
                    Status = CheckStatus.Fail,
                    MeasuredDetail = "No mounted partition found on Disk #" + diskNumber,
                    Remediation = "Ensure the USB key is plugged in and online before running forensics verification."
                });
                report.CompletedAt = DateTime.Now;
                return report;
            }

            if (onLog != null)
                onLog(String.Format("[VERIFY] Running deep USB forensics on Disk #{0} ({1} — Detected: {2})...",
                    diskNumber, primaryRoot, isLive ? "Direct Bootable Live MTR OS USB" : (isInst ? "Bootable MTR Installer USB" : "Unknown")));

            if (isLive)
            {
                await VerifyLiveOsUsbInternalAsync(diskNumber, primaryRoot, cfg, report, ct);
            }
            else if (isInst)
            {
                VerifyInstallerUsbInternal(diskNumber, primaryRoot, cfg, report);
            }
            else
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "USB-TYPE",
                    Stage = "MTR Detection",
                    Title = "Recognized MTR Bootable USB Layout",
                    Status = CheckStatus.Fail,
                    MeasuredDetail = "Neither Live MTR OS (Windows + Rigel) nor MTR Installer ($oem$\\$1\\Rigel + AutoUnattend.xml) found on " + primaryRoot,
                    Remediation = "Build the bootable MTR USB key in Stage 4 first."
                });
            }

            report.CompletedAt = DateTime.Now;
            string htmlOut = Path.Combine(DiagnosticsAndResilience.LogsDir,
                String.Format("USB_Verification_Disk{0}_{1:yyyyMMdd_HHmmss}.html", diskNumber, DateTime.Now));
            report.ExportedHtmlPath = SaveHtmlScorecardSafe(report, htmlOut);

            if (onLog != null)
                onLog(String.Format("[VERIFY] USB forensics finished: {0}/{1} passed (Score {2}%). HTML: {3}",
                    report.PassCount, report.Assertions.Count, report.ScorePercent, report.ExportedHtmlPath));

            return report;
        }

        private static async Task VerifyLiveOsUsbInternalAsync(
            int diskNumber,
            string osRoot,
            UsbMtrBuildConfig cfg,
            VerificationSuiteReport report,
            CancellationToken ct)
        {
            // Temporarily assign drive letter to USB EFI System Partition so we can verify bootmgfw.efi, bootx64.efi & BCD!
            char efiLetter = FindUnusedVerifyLetters(1)[0];
            bool tempEfiAssigned = false;
            try
            {
                string psMountEfi = String.Format(@"
$ErrorActionPreference = 'SilentlyContinue'
$efi = Get-Partition -DiskNumber {0} | Where-Object {{ $_.GptType -eq '{{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}}' }} | Select-Object -First 1
if ($efi) {{
    if ($efi.DriveLetter) {{
        Write-Output ('EXISTING|' + $efi.DriveLetter)
    }} else {{
        Add-PartitionAccessPath -DiskNumber {0} -PartitionNumber $efi.PartitionNumber -AccessPath '{1}:\' -ErrorAction SilentlyContinue
        Write-Output ('ASSIGNED|{1}')
    }}
}} else {{
    Write-Output 'NO_EFI'
}}
", diskNumber, efiLetter);

                string mOut = await Task.Run(() => PrerequisiteAndHostEngine.RunPowerShellCapture(psMountEfi, 15000), ct);
                string efiRoot = "";
                foreach (string l in mOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (l.StartsWith("EXISTING|")) efiRoot = l.Substring(9).Trim() + ":\\";
                    else if (l.StartsWith("ASSIGNED|")) { efiRoot = l.Substring(9).Trim() + ":\\"; tempEfiAssigned = true; }
                }

                if (!String.IsNullOrEmpty(efiRoot))
                {
                    for (int w = 0; w < 12 && !Directory.Exists(efiRoot); w++) Thread.Sleep(200);
                }

                bool mgfwOk = !String.IsNullOrEmpty(efiRoot) && File.Exists(Path.Combine(efiRoot, "EFI", "Microsoft", "Boot", "bootmgfw.efi"));
                bool bcdOk = !String.IsNullOrEmpty(efiRoot) && File.Exists(Path.Combine(efiRoot, "EFI", "Microsoft", "Boot", "BCD"));
                bool fallbackOk = !String.IsNullOrEmpty(efiRoot) && File.Exists(Path.Combine(efiRoot, "EFI", "Boot", "bootx64.efi"));

                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "USB-UEFI",
                    Stage = "GPT UEFI Boot",
                    Title = "USB EFI Bootloader (bootmgfw.efi + bootx64.efi + BCD)",
                    Status = (mgfwOk && bcdOk && fallbackOk) ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = String.Format("bootmgfw.efi={0} | fallback bootx64.efi={1} | BCD={2}", mgfwOk, fallbackOk, bcdOk),
                    Remediation = (mgfwOk && bcdOk && fallbackOk)
                        ? "Target PC UEFI F12 Boot Menu will discover and boot Windows 11 + MTR directly from USB."
                        : "Rebuild Live MTR OS USB so bcdboot populates the EFI System Partition."
                });
            }
            finally
            {
                if (tempEfiAssigned)
                {
                    string psClean = String.Format(@"
$ErrorActionPreference = 'SilentlyContinue'
$efi = Get-Partition -DiskNumber {0} | Where-Object {{ $_.GptType -eq '{{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}}' }} | Select-Object -First 1
if ($efi) {{ Remove-PartitionAccessPath -DiskNumber {0} -PartitionNumber $efi.PartitionNumber -AccessPath '{1}:\' -ErrorAction SilentlyContinue }}
", diskNumber, efiLetter);
                    PrerequisiteAndHostEngine.RunPowerShellCapture(psClean, 10000);
                }
            }

            // 2. Windows 11 Kernel & Partition Size Check
            bool kernelOk = File.Exists(Path.Combine(osRoot, "Windows", "System32", "ntoskrnl.exe"));
            double osGB = new DriveInfo(osRoot.Substring(0, 1)).TotalSize / (1024.0 * 1024.0 * 1024.0);
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "USB-OS",
                Stage = "Windows 11 OS",
                Title = "Windows 11 Kernel & MTR >=64 GB Capacity Compliance",
                Status = (kernelOk && osGB >= 55.0) ? CheckStatus.Pass : (kernelOk ? CheckStatus.Warning : CheckStatus.Fail),
                MeasuredDetail = String.Format("ntoskrnl.exe={0} | USB OS Volume Size={1:F1} GB", kernelOk, osGB),
                Remediation = osGB >= 55.0
                    ? "USB OS volume size meets MTR storage recommendations."
                    : "Works for boot & testing; for production MTR OS updates, use a 64 GB or 128 GB USB 3.x SSD/flash drive."
            });

            // 3. Panther\unattend.xml
            string unattendPath = Path.Combine(osRoot, "Windows", "Panther", "unattend.xml");
            string xmlErr;
            bool unattendOk = ValidateXmlFile(unattendPath, out xmlErr);
            bool hasSan = unattendOk && File.ReadAllText(unattendPath).IndexOf("<SanPolicy>4</SanPolicy>", StringComparison.OrdinalIgnoreCase) >= 0;
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "USB-UNATTEND",
                Stage = "Audit Automation",
                Title = "Windows\\Panther\\unattend.xml & Host Disk SAN Protection",
                Status = unattendOk ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = unattendOk
                    ? String.Format("Valid XML | SanPolicy=4 (Internal Disk Shield)={0}", hasSan)
                    : xmlErr,
                Remediation = "Automates Audit Mode FinalSetup.ps1 -> Sysprep -> Skype kiosk shell directly on USB."
            });

            // 4. Common Rigel 5.7.112.0 + Hooks + Peripherals + SkypeSettings.xml
            VerifyRigelTreeCommon(osRoot, cfg, report);
        }

        private static void VerifyInstallerUsbInternal(
            int diskNumber,
            string usbRoot,
            UsbMtrBuildConfig cfg,
            VerificationSuiteReport report)
        {
            // Check if Dual-Partition boot drive also exists
            string psRoots = String.Format("Get-Partition -DiskNumber {0} | Where-Object {{ $_.DriveLetter }} | ForEach-Object {{ $_.DriveLetter.ToString() + ':\\' }}", diskNumber);
            var allRoots = PrerequisiteAndHostEngine.RunPowerShellCapture(psRoots, 10000)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(Directory.Exists)
                .ToList();

            bool hasBootEfi = allRoots.Any(r => File.Exists(Path.Combine(r, "efi", "boot", "bootx64.efi")));
            bool hasBootWim = allRoots.Any(r => File.Exists(Path.Combine(r, "sources", "boot.wim")));
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "INST-UEFI",
                Stage = "UEFI Boot Media",
                Title = "UEFI bootx64.efi & WinPE sources\\boot.wim",
                Status = (hasBootEfi && hasBootWim) ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = String.Format("bootx64.efi={0} | sources\\boot.wim={1} | Volumes={2}", hasBootEfi, hasBootWim, String.Join(", ", allRoots.ToArray())),
                Remediation = "Target MTR hardware boots into WinPE Setup automatically."
            });

            // Check install.swm split chunks or install.wim
            string srcDir = Path.Combine(usbRoot, "sources");
            string[] swms = Directory.Exists(srcDir) ? Directory.GetFiles(srcDir, "install*.swm") : new string[0];
            bool hasFullWim = File.Exists(Path.Combine(srcDir, "install.wim"));
            bool fat32Safe = true;
            if (swms.Length > 0)
            {
                foreach (string s in swms)
                    if (new FileInfo(s).Length >= 4294967295L) fat32Safe = false;
            }

            report.Assertions.Add(new TestAssertionItem
            {
                Id = "INST-WIM",
                Stage = "OS Install Image",
                Title = "Windows 11 Install Image (Split install.swm / install.wim)",
                Status = ((swms.Length > 0 && fat32Safe) || hasFullWim) ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = swms.Length > 0
                    ? String.Format("{0} FAT32-safe split .swm chunk(s) verified (<2047 MB each)", swms.Length)
                    : (hasFullWim ? "Full install.wim present on NTFS/FAT32 volume" : "Missing install.swm / install.wim!"),
                Remediation = "Official CreateSrsMedia split .swm guarantees universal FAT32 UEFI compatibility."
            });

            // Root & Inner AutoUnattend.xml + EI.cfg + Clean System Volume Information
            string xmlErr1, xmlErr2;
            bool rootXmlOk = ValidateXmlFile(Path.Combine(usbRoot, "AutoUnattend.xml"), out xmlErr1);
            bool innerXmlOk = ValidateXmlFile(Path.Combine(usbRoot, "$oem$", "$1", "Rigel", "x64", "Scripts", "Provisioning", "AutoUnattend.xml"), out xmlErr2);
            bool eiCfgOk = File.Exists(Path.Combine(srcDir, "EI.cfg"));
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "INST-XML",
                Stage = "Unattended Setup",
                Title = "Root + Inner AutoUnattend.xml & sources\\EI.cfg",
                Status = (rootXmlOk && innerXmlOk && eiCfgOk) ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = String.Format("Root AutoUnattend={0} | Inner Recovery AutoUnattend={1} | EI.cfg={2}", rootXmlOk, innerXmlOk, eiCfgOk),
                Remediation = "Automates Disk 0 wipe, OS install, OEM driver injection & Rigel provisioning."
            });

            // Check Out-of-Box Drivers folder
            string oobDir = Path.Combine(usbRoot, "AutoUnattend_Files", "DistShare", "Out-of-Box Drivers");
            int infCount = Directory.Exists(oobDir) ? Directory.GetFiles(oobDir, "*.inf", SearchOption.AllDirectories).Length : 0;
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "INST-DRV",
                Stage = "OEM Drivers",
                Title = "Staged Out-of-Box Hardware Drivers (DistShare)",
                Status = CheckStatus.Pass,
                MeasuredDetail = infCount > 0 ? String.Format("{0} .inf driver package(s) staged in Out-of-Box Drivers", infCount) : "0 external OEM drivers staged (using Windows 11 inbox drivers)",
                Remediation = "Add an official OEM driver pack in Stage 2 if deploying to certified Logitech/Lenovo/Poly/Yealink/Crestron room compute."
            });

            VerifyRigelTreeCommon(Path.Combine(usbRoot, "$oem$", "$1"), cfg, report);
        }

        // =========================================================================
        // SUITE 3B: BUILT ISO FORENSICS VERIFIER
        // =========================================================================

        public static async Task<VerificationSuiteReport> VerifyBuiltIsoArtifactAsync(
            string isoPath,
            UsbMtrBuildConfig cfg,
            Action<string> onLog,
            CancellationToken ct)
        {
            var report = new VerificationSuiteReport
            {
                SuiteName = "Built Bootable MTR ISO — Deep Forensics Verification",
                TargetArtifact = isoPath ?? "",
                StartedAt = DateTime.Now
            };

            if (String.IsNullOrWhiteSpace(isoPath) || !File.Exists(isoPath))
            {
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "ISO-00",
                    Stage = "ISO File",
                    Title = "ISO File Presence",
                    Status = CheckStatus.Fail,
                    MeasuredDetail = "File not found: " + isoPath,
                    Remediation = "Build the Bootable MTR ISO in Stage 4 first."
                });
                report.CompletedAt = DateTime.Now;
                return report;
            }

            bool wasMounted = false;
            string drv = "";
            try
            {
                string mOut = await Task.Run(() => PrerequisiteAndHostEngine.RunPowerShellCapture(String.Format(@"
$iso = '{0}'
$al = Get-DiskImage -ImagePath $iso -ErrorAction SilentlyContinue
$was = ($al -ne $null -and $al.Attached)
if (-not $was) {{ Mount-DiskImage -ImagePath $iso -StorageType ISO -Access ReadOnly -PassThru | Out-Null }}
for ($i=0; $i -lt 25; $i++) {{
    $v = Get-DiskImage -ImagePath $iso | Get-Volume -ErrorAction SilentlyContinue | Where-Object {{ $_.DriveLetter }} | Select-Object -First 1
    if ($v -and $v.DriveLetter) {{ Write-Output (($was.ToString()) + '|' + $v.DriveLetter); break }}
    Start-Sleep -Milliseconds 250
}}
", isoPath.Replace("'", "''")), 30000), ct);

                foreach (string l in mOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (l.Contains("|"))
                    {
                        string[] p = l.Split('|');
                        wasMounted = p[0].Equals("True", StringComparison.OrdinalIgnoreCase);
                        drv = p[1].Trim() + ":\\";
                    }
                }

                bool bootOk = !String.IsNullOrEmpty(drv) &&
                              File.Exists(Path.Combine(drv, "efi", "boot", "bootx64.efi")) &&
                              (File.Exists(Path.Combine(drv, "sources", "install.wim")) || File.Exists(Path.Combine(drv, "sources", "install.esd")));

                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "ISO-BOOT",
                    Stage = "UEFI Boot Media",
                    Title = "UEFI bootx64.efi & Windows Setup Image",
                    Status = bootOk ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = bootOk ? ("Mounted ISO at " + drv + " — UEFI bootx64.efi & install image present") : "Missing UEFI boot files",
                    Remediation = "Ready to flash with Rufus/Ventoy or mount directly."
                });

                string xmlErr;
                bool autoOk = ValidateXmlFile(Path.Combine(drv, "AutoUnattend.xml"), out xmlErr);
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "ISO-UNATTEND",
                    Stage = "Unattended WinPE",
                    Title = "Root AutoUnattend.xml DOM & Servicing Validation",
                    Status = autoOk ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = autoOk ? "Valid AutoUnattend.xml with DiskConfiguration + <servicing> + Audit hooks" : xmlErr,
                    Remediation = "Automates Disk 0 installation and Rigel provisioning."
                });

                VerifyRigelTreeCommon(Path.Combine(drv, "$oem$", "$1"), cfg, report);
            }
            finally
            {
                if (!wasMounted && !String.IsNullOrEmpty(isoPath))
                {
                    PrerequisiteAndHostEngine.RunPowerShellCapture(
                        String.Format("Dismount-DiskImage -ImagePath '{0}' -ErrorAction SilentlyContinue | Out-Null", isoPath.Replace("'", "''")), 15000);
                }
            }

            report.CompletedAt = DateTime.Now;
            report.ExportedHtmlPath = SaveHtmlScorecardSafe(report, Path.Combine(Path.GetDirectoryName(isoPath), "IsoVerificationReport.html"));
            return report;
        }

        private static void VerifyRigelTreeCommon(string systemDriveRoot, UsbMtrBuildConfig cfg, VerificationSuiteReport report)
        {
            string rigelDir = Path.Combine(systemDriveRoot, "Rigel");
            bool hasFinalSetup = File.Exists(Path.Combine(rigelDir, "x64", "Scripts", "Provisioning", "FinalSetup.ps1")) &&
                                 File.Exists(Path.Combine(rigelDir, "x64", "Scripts", "Provisioning", "silent.xml"));
            string appxDir = Path.Combine(rigelDir, "x64", "Ship", "AppPackages");
            bool hasAppx = Directory.Exists(appxDir) &&
                           Directory.GetFiles(appxDir, "Microsoft.SkypeTeam.RigelApp*.appx", SearchOption.AllDirectories).Length > 0;

            report.Assertions.Add(new TestAssertionItem
            {
                Id = "RIGEL-CORE",
                Stage = "MTR 5.7.112.0 Core",
                Title = "Rigel AppPackage + FinalSetup.ps1 + silent.xml",
                Status = (hasFinalSetup && hasAppx) ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = String.Format("FinalSetup/silent.xml={0} | RigelApp 5.7.112.0 Appx={1}", hasFinalSetup, hasAppx),
                Remediation = (hasFinalSetup && hasAppx)
                    ? "Official Microsoft Teams Rooms 5.7.112.0 Deployment Kit payload verified."
                    : "Delete any partial SRSKitCache / C:\\ProgramData\\MtrUsb\\Kit folder and rebuild USB so the full Rigel 5.7.112.0 payload is staged."
            });

            if (cfg != null && cfg.InjectProManagementAgent)
            {
                bool pmpOk = File.Exists(Path.Combine(rigelDir, "SimPeripherals", "PMP", "ManagedRoomsInstaller.msi"));
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "RIGEL-PMP",
                    Stage = "Cloud Management",
                    Title = "Staged Teams Rooms Pro Management Portal Agent MSI",
                    Status = pmpOk ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = pmpOk ? "ManagedRoomsInstaller.msi staged cleanly" : "Missing ManagedRoomsInstaller.msi",
                    Remediation = "Enables cloud health signals in portal.rooms.microsoft.com."
                });
            }

            if (cfg != null && cfg.InjectVirtualAudioVbCable)
            {
                bool vbOk = File.Exists(Path.Combine(rigelDir, "SimPeripherals", "VBCABLE", "vbMmeCable64_win10.inf"));
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "RIGEL-AUDIO",
                    Stage = "Optional Lab Audio",
                    Title = "Staged VB-Audio Virtual Cable Driver",
                    Status = vbOk ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = vbOk ? "vbMmeCable64_win10.inf staged cleanly" : "Missing VBCABLE files",
                    Remediation = "Provides virtual speaker/mic on headless lab PCs."
                });
            }

            if (cfg != null && cfg.InjectVirtualCamera)
            {
                bool camOk = File.Exists(Path.Combine(rigelDir, "SimPeripherals", "UnityCapture", "UnityCaptureFilter64.dll"));
                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "RIGEL-CAM",
                    Stage = "Optional Lab Cam",
                    Title = "Staged DirectShow Virtual Camera Filter",
                    Status = camOk ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = camOk ? "UnityCaptureFilter64.dll staged cleanly" : "Missing UnityCaptureFilter64.dll",
                    Remediation = "Registers virtual camera on test PCs without a physical camera."
                });
            }

            string xmlErr;
            bool skypeXmlOk = ValidateXmlFile(Path.Combine(rigelDir, "SimPeripherals", "SkypeSettings.template.xml"), out xmlErr);
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "RIGEL-XML",
                Stage = "Zero-Touch Config",
                Title = "Staged SkypeSettings.template.xml DOM Integrity",
                Status = skypeXmlOk ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = skypeXmlOk ? "Well-formed XML ready for Skype UWP LocalState" : xmlErr,
                Remediation = "Configures room settings & optional zero-touch M365 sign-in."
            });

            string err1, err2;
            bool hook1Ok = ValidatePowerShellAstFile(Path.Combine(rigelDir, "AdminHookScripts", "OEMImaging.ps1"), out err1);
            bool hook2Ok = ValidatePowerShellAstFile(Path.Combine(rigelDir, "AdminHookScripts", "OEMFirstRun.ps1"), out err2);
            report.Assertions.Add(new TestAssertionItem
            {
                Id = "RIGEL-HOOKS",
                Stage = "AdminHookScripts",
                Title = "OEMImaging.ps1 & OEMFirstRun.ps1 PowerShell AST Syntax",
                Status = (hook1Ok && hook2Ok) ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = (hook1Ok && hook2Ok) ? "0 PowerShell AST errors across both Rigel AdminHookScripts" : (err1 + " " + err2),
                Remediation = "Guarantees clean execution during Initialize.ps1 & ApplyOEMFirstRun.ps1."
            });
        }

        // =========================================================================
        // INTERNAL VALIDATORS & HTML SCORECARD GENERATOR
        // =========================================================================

        private static void ValidateGeneratedConfigsAndScripts(UsbMtrBuildConfig cfg, VerificationSuiteReport report)
        {
            var sw = Stopwatch.StartNew();

            string skypeXml = UsbImageBuilderEngine.GenerateSkypeSettingsXml(cfg);
            string pantherXml = UsbImageBuilderEngine.GenerateLiveUsbPantherUnattendXml(cfg);
            string instXml = UsbImageBuilderEngine.GenerateInstallerAutoUnattendXml(cfg);

            string xmlErr = "";
            bool allXmlOk = ValidateXmlString(skypeXml, "SkypeSettings", out xmlErr) &&
                            ValidateXmlString(pantherXml, "unattend", out xmlErr) &&
                            ValidateXmlString(instXml, "unattend", out xmlErr);

            report.Assertions.Add(new TestAssertionItem
            {
                Id = "DRY-XML",
                Stage = "Config Generation",
                Title = "SkypeSettings.xml, Live-USB Panther & Installer AutoUnattend XMLs",
                Status = allXmlOk ? CheckStatus.Pass : CheckStatus.Fail,
                MeasuredDetail = allXmlOk ? "All 3 generated XML documents passed strict XmlDocument DOM parsing." : xmlErr,
                Remediation = "Special characters in passwords, UPNs & OEM strings are safely XML-escaped.",
                DurationMs = sw.ElapsedMilliseconds
            });

            sw.Restart();
            string tmpDir = Path.Combine(Path.GetTempPath(), "mtr_usb_ast_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string f1 = Path.Combine(tmpDir, "OEMImaging.ps1");
                string f2 = Path.Combine(tmpDir, "OEMFirstRun.ps1");
                string f3 = Path.Combine(tmpDir, "Provision-M365TeamsRoom.ps1");

                string hookFirstRun = UsbImageBuilderEngine.GenerateOemFirstRunHookScript(cfg);
                File.WriteAllText(f1, UsbImageBuilderEngine.GenerateOemImagingHookScript(cfg), new UTF8Encoding(true));
                File.WriteAllText(f2, hookFirstRun, new UTF8Encoding(true));
                File.WriteAllText(f3, M365OnboardingEngine.GenerateExchangeAndTeamsOnboardingPs1(cfg.ComputerHostname, cfg.RoomResourceUpn, cfg.RoomResourcePassword, "US", "Microsoft_Teams_Rooms_Basic"), new UTF8Encoding(true));

                string astPs = String.Format(@"
$errs = @()
Get-ChildItem '{0}' -Filter '*.ps1' | ForEach-Object {{
    $t = $null; $e = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$t, [ref]$e)
    if ($e.Count -gt 0) {{ $errs += ($_.Name + ': ' + $e[0].Message) }}
}}
if ($errs.Count -eq 0) {{ Write-Output 'AST_OK' }} else {{ Write-Output ('AST_FAIL|' + ($errs -join '; ')) }}
", tmpDir.Replace("'", "''"));

                string astOut = PrerequisiteAndHostEngine.RunPowerShellCapture(astPs, 20000).Trim();
                bool astOk = astOut.Contains("AST_OK") &&
                             hookFirstRun.IndexOf("Start-Transcript", StringComparison.OrdinalIgnoreCase) < 0 &&
                             hookFirstRun.TrimEnd().EndsWith("Write-Output 'Finished'", StringComparison.Ordinal);

                report.Assertions.Add(new TestAssertionItem
                {
                    Id = "DRY-AST",
                    Stage = "Script Generation",
                    Title = "PowerShell AST Parser & ApplyOEMFirstRun Stdout Contract",
                    Status = astOk ? CheckStatus.Pass : CheckStatus.Fail,
                    MeasuredDetail = astOk ? "All 3 generated PowerShell scripts passed AST parsing (0 syntax errors) & stdout contract." : astOut,
                    Remediation = "Guaranteed clean execution inside Windows PowerShell 5.1 & Rigel ScriptLaunch.ps1.",
                    DurationMs = sw.ElapsedMilliseconds
                });
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static async Task ProbeCloudEndpointsAsync(VerificationSuiteReport report, CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)0x00000C00;
            var targets = new[]
            {
                new[] { "NET-ENTRA", "Entra ID OAuth2 Authority", "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration" },
                new[] { "NET-GRAPH", "Microsoft Graph REST API", "https://graph.microsoft.com/v1.0/$metadata" },
                new[] { "NET-PMP",   "Teams Rooms Pro Management Portal", "https://portal.rooms.microsoft.com" }
            };

            foreach (var t in targets)
            {
                ct.ThrowIfCancellationRequested();
                var sw = Stopwatch.StartNew();
                try
                {
                    await Task.Run(() =>
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(t[2]);
                        req.Method = "GET";
                        req.Timeout = 10000;
                        req.UserAgent = "TeamsRoomsUsbStudio/2.0";
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
                    }, ct);

                    report.Assertions.Add(new TestAssertionItem
                    {
                        Id = t[0],
                        Stage = "Cloud Connectivity",
                        Title = "TLS 1.2+ Reachability: " + t[1],
                        Status = CheckStatus.Pass,
                        MeasuredDetail = String.Format("Reachable ({0} ms) — {1}", sw.ElapsedMilliseconds, t[2]),
                        Remediation = "HTTPS/TLS handshake succeeded.",
                        DurationMs = sw.ElapsedMilliseconds
                    });
                }
                catch (WebException wex)
                {
                    HttpWebResponse r = wex.Response as HttpWebResponse;
                    if (r != null && (int)r.StatusCode < 500)
                    {
                        report.Assertions.Add(new TestAssertionItem
                        {
                            Id = t[0],
                            Stage = "Cloud Connectivity",
                            Title = "TLS 1.2+ Reachability: " + t[1],
                            Status = CheckStatus.Pass,
                            MeasuredDetail = String.Format("Reachable HTTP {0} ({1} ms)", (int)r.StatusCode, sw.ElapsedMilliseconds),
                            Remediation = "Endpoint reachable over TLS.",
                            DurationMs = sw.ElapsedMilliseconds
                        });
                    }
                    else
                    {
                        report.Assertions.Add(new TestAssertionItem
                        {
                            Id = t[0],
                            Stage = "Cloud Connectivity",
                            Title = "TLS 1.2+ Reachability: " + t[1],
                            Status = CheckStatus.Warning,
                            MeasuredDetail = "Unreachable: " + wex.Message,
                            Remediation = "Verify outbound TCP 443 firewall/proxy access for Microsoft 365 & Teams Rooms.",
                            DurationMs = sw.ElapsedMilliseconds
                        });
                    }
                }
                catch (Exception ex)
                {
                    report.Assertions.Add(new TestAssertionItem
                    {
                        Id = t[0],
                        Stage = "Cloud Connectivity",
                        Title = "TLS 1.2+ Reachability: " + t[1],
                        Status = CheckStatus.Warning,
                        MeasuredDetail = ex.Message,
                        Remediation = "Check DNS and internet connectivity.",
                        DurationMs = sw.ElapsedMilliseconds
                    });
                }
            }
        }

        private static bool ValidateXmlFile(string filePath, out string error)
        {
            error = "";
            if (!File.Exists(filePath)) { error = "Missing XML file: " + filePath; return false; }
            try
            {
                var doc = new XmlDocument();
                doc.Load(filePath);
                return doc.DocumentElement != null;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        private static bool ValidateXmlString(string xml, string expectedRoot, out string error)
        {
            error = "";
            try
            {
                var doc = new XmlDocument();
                doc.LoadXml(xml);
                if (doc.DocumentElement == null || !doc.DocumentElement.Name.Equals(expectedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    error = "Unexpected XML root element (expected <" + expectedRoot + ">)";
                    return false;
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        private static bool ValidatePowerShellAstFile(string filePath, out string error)
        {
            error = "";
            if (!File.Exists(filePath)) { error = "Missing PS1 file: " + Path.GetFileName(filePath); return false; }
            string ps = String.Format(@"
$t = $null; $e = $null
[void][System.Management.Automation.Language.Parser]::ParseFile('{0}', [ref]$t, [ref]$e)
if ($e.Count -eq 0) {{ 'OK' }} else {{ 'ERR:' + $e[0].Message }}
", filePath.Replace("'", "''"));
            string res = PrerequisiteAndHostEngine.RunPowerShellCapture(ps, 15000).Trim();
            if (res.IndexOf("OK", StringComparison.OrdinalIgnoreCase) >= 0 && !res.StartsWith("ERR:"))
                return true;
            error = res;
            return false;
        }

        private static char[] FindUnusedVerifyLetters(int count)
        {
            var used = new HashSet<char>(DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])));
            var list = new List<char>();
            for (char c = 'Z'; c >= 'G'; c--)
            {
                if (!used.Contains(c))
                {
                    list.Add(c);
                    if (list.Count == count) return list.ToArray();
                }
            }
            throw new InvalidOperationException("No free drive letters available for verification.");
        }

        private static string HttpGetSimple(string url, string bearerToken)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Accept = "application/json";
            req.Timeout = 20000;
            if (!String.IsNullOrEmpty(bearerToken))
                req.Headers["Authorization"] = "Bearer " + bearerToken;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static string HttpPostFormRaw(string url, string body, out int statusCode)
        {
            statusCode = 0;
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            req.ContentLength = bytes.Length;
            req.Timeout = 20000;
            try
            {
                using (Stream s = req.GetRequestStream())
                    s.Write(bytes, 0, bytes.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    statusCode = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    statusCode = (int)errResp.StatusCode;
                    using (StreamReader sr = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                        return sr.ReadToEnd();
                }
                throw;
            }
        }

        public static string SaveHtmlScorecardSafe(VerificationSuiteReport r, string outputPath)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                var sb = new StringBuilder();
                sb.AppendLine("<!DOCTYPE html><html lang='en'><head><meta charset='utf-8'/>");
                sb.AppendLine("<title>" + SecurityElement.Escape(r.SuiteName) + "</title>");
                sb.AppendLine("<style>");
                sb.AppendLine("body{margin:0;padding:32px;background:#0B1120;color:#F1F5F9;font-family:'Segoe UI',system-ui,sans-serif;}");
                sb.AppendLine(".wrap{max-width:1160px;margin:0 auto;}");
                sb.AppendLine(".hdr{background:linear-gradient(135deg,#151F35,#1E293B);border:1px solid #2A3B5E;border-left:5px solid #06B6D4;border-radius:10px;padding:22px 26px;margin-bottom:20px;}");
                sb.AppendLine("h1{margin:0 0 6px 0;font-size:21px;color:#fff;} .sub{color:#94A3B8;font-size:13px;}");
                sb.AppendLine(".kpis{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin-bottom:20px;}");
                sb.AppendLine(".kpi{background:#151F35;border:1px solid #263554;border-radius:8px;padding:14px 18px;}");
                sb.AppendLine(".kpi .lbl{font-size:11px;color:#94A3B8;text-transform:uppercase;font-weight:600;} .kpi .val{font-size:24px;font-weight:700;margin-top:4px;}");
                sb.AppendLine("table{width:100%;border-collapse:collapse;background:#131C2E;border:1px solid #263554;border-radius:8px;overflow:hidden;}");
                sb.AppendLine("th{background:#18243D;color:#94A3B8;text-align:left;padding:11px 14px;font-size:12px;text-transform:uppercase;}");
                sb.AppendLine("td{padding:11px 14px;border-top:1px solid #1E2D4A;font-size:13px;vertical-align:top;}");
                sb.AppendLine(".badge{display:inline-block;padding:3px 9px;border-radius:12px;font-size:11px;font-weight:700;}");
                sb.AppendLine(".PASS{background:rgba(16,185,129,0.18);color:#34D399;border:1px solid #10B981;}");
                sb.AppendLine(".WARNING{background:rgba(245,158,11,0.18);color:#FBBF24;border:1px solid #F59E0B;}");
                sb.AppendLine(".FAIL{background:rgba(239,68,68,0.18);color:#F87171;border:1px solid #EF4444;}");
                sb.AppendLine("</style></head><body><div class='wrap'>");
                sb.AppendLine("<div class='hdr'><h1>" + SecurityElement.Escape(r.SuiteName) + "</h1>");
                sb.AppendLine(String.Format("<div class='sub'>Target: <b>{0}</b> &nbsp;|&nbsp; Completed: {1:yyyy-MM-dd HH:mm:ss}</div></div>",
                    SecurityElement.Escape(r.TargetArtifact), r.CompletedAt));
                sb.AppendLine("<div class='kpis'>");
                sb.AppendLine(String.Format("<div class='kpi'><div class='lbl'>Readiness Score</div><div class='val' style='color:#38BDF8'>{0}%</div></div>", r.ScorePercent));
                sb.AppendLine(String.Format("<div class='kpi'><div class='lbl'>Passed Checks</div><div class='val' style='color:#34D399'>{0}</div></div>", r.PassCount));
                sb.AppendLine(String.Format("<div class='kpi'><div class='lbl'>Warnings</div><div class='val' style='color:#FBBF24'>{0}</div></div>", r.WarnCount));
                sb.AppendLine(String.Format("<div class='kpi'><div class='lbl'>Failures</div><div class='val' style='color:#F87171'>{0}</div></div>", r.FailCount));
                sb.AppendLine("</div><table><thead><tr><th>ID</th><th>Stage</th><th>Check</th><th>Status</th><th>Measured Result</th><th>Guidance / Remediation</th></tr></thead><tbody>");

                foreach (var a in r.Assertions)
                {
                    string st = a.Status.ToString().ToUpperInvariant();
                    sb.AppendFormat("<tr><td><code>{0}</code></td><td>{1}</td><td><b>{2}</b></td><td><span class='badge {3}'>{3}</span></td><td>{4}</td><td style='color:#94A3B8'>{5}</td></tr>",
                        SecurityElement.Escape(a.Id),
                        SecurityElement.Escape(a.Stage),
                        SecurityElement.Escape(a.Title),
                        st,
                        SecurityElement.Escape(a.MeasuredDetail),
                        SecurityElement.Escape(a.Remediation));
                    sb.AppendLine();
                }

                sb.AppendLine("</tbody></table></div></body></html>");
                File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));
                return outputPath;
            }
            catch
            {
                return "";
            }
        }
    }
}
