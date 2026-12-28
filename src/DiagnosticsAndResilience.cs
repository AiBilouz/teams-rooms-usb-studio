using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TeamsRoomsUsbStudio
{
    public class StudioFriendlyError
    {
        public string Title { get; set; }
        public string Summary { get; set; }
        public string Remediation { get; set; }
        public string TechnicalDetail { get; set; }
        public string ErrorCode { get; set; }

        public StudioFriendlyError()
        {
            Title = "Operation Error";
            Summary = "";
            Remediation = "";
            TechnicalDetail = "";
            ErrorCode = "";
        }
    }

    public static class DiagnosticsAndResilience
    {
        private static readonly object LogFileLock = new object();
        private static Action<string> _uiLogSink;

        public static string LogsDir
        {
            get
            {
                string dir = Path.Combine(PrerequisiteAndHostEngine.StudioRootDir, "Logs");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        public static string CurrentLogFilePath
        {
            get
            {
                return Path.Combine(LogsDir, String.Format("usb_studio_{0:yyyy-MM-dd}.log", DateTime.Now));
            }
        }

        public static void RegisterGlobalExceptionHandlers(Action<string> uiLogSink)
        {
            _uiLogSink = uiLogSink;

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            Application.ThreadException += (sender, e) =>
            {
                HandleUnhandledException("UI Thread", e.Exception, isTerminating: false);
            };

            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
            {
                Exception ex = e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject));
                HandleUnhandledException("AppDomain", ex, e.IsTerminating);
            };

            TaskScheduler.UnobservedTaskException += (sender, e) =>
            {
                e.SetObserved();
                LogExceptionToDisk("UnobservedTask", e.Exception);
                if (_uiLogSink != null && e.Exception != null)
                {
                    var flat = e.Exception.Flatten();
                    string msg = flat.InnerExceptions.Count > 0 ? flat.InnerExceptions[0].Message : e.Exception.Message;
                    _uiLogSink("[WARN] Background task warning recovered: " + msg);
                }
            };
        }

        public static void SetUiLogSink(Action<string> uiLogSink)
        {
            _uiLogSink = uiLogSink;
        }

        private static void HandleUnhandledException(string source, Exception ex, bool isTerminating)
        {
            LogExceptionToDisk(source, ex);
            StudioFriendlyError friendly = TranslateException(ex);

            if (_uiLogSink != null)
            {
                _uiLogSink(String.Format("[ERROR] ({0}) {1} — {2}", source, friendly.Title, friendly.Summary));
                if (!String.IsNullOrEmpty(friendly.Remediation))
                    _uiLogSink("[FIX] " + friendly.Remediation);
            }

            if (!isTerminating)
            {
                try
                {
                    MessageBox.Show(
                        String.Format("{0}\r\n\r\nRecommended Action:\r\n{1}\r\n\r\nDiagnostic log saved to:\r\n{2}",
                            friendly.Summary,
                            String.IsNullOrEmpty(friendly.Remediation) ? "Check the bottom activity console for full details." : friendly.Remediation,
                            CurrentLogFilePath),
                        friendly.Title,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        public static void LogToDisk(string level, string message)
        {
            try
            {
                string line = String.Format("{0:yyyy-MM-dd HH:mm:ss.fff} [{1,-5}] {2}{3}",
                    DateTime.Now, level ?? "INFO", message ?? "", Environment.NewLine);
                lock (LogFileLock)
                {
                    File.AppendAllText(CurrentLogFilePath, line, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void LogExceptionToDisk(string context, Exception ex)
        {
            if (ex == null) return;
            var sb = new StringBuilder();
            sb.AppendFormat("Context: {0} | Type: {1} | Message: {2}", context, ex.GetType().FullName, ex.Message);
            sb.AppendLine();
            sb.AppendLine(ex.StackTrace ?? "(no stack trace)");
            Exception inner = ex.InnerException;
            int depth = 1;
            while (inner != null && depth <= 5)
            {
                sb.AppendFormat("  ---> Inner[{0}] {1}: {2}", depth, inner.GetType().FullName, inner.Message);
                sb.AppendLine();
                sb.AppendLine(inner.StackTrace ?? "");
                inner = inner.InnerException;
                depth++;
            }
            LogToDisk("ERROR", sb.ToString());
        }

        public static StudioFriendlyError TranslateException(Exception ex)
        {
            if (ex == null)
            {
                return new StudioFriendlyError { Title = "Unknown Error", Summary = "An unspecified error occurred." };
            }

            AggregateException agg = ex as AggregateException;
            if (agg != null)
            {
                var flat = agg.Flatten();
                if (flat.InnerExceptions.Count > 0)
                    ex = flat.InnerExceptions[0];
            }

            var err = new StudioFriendlyError
            {
                TechnicalDetail = ex.ToString()
            };

            string msg = ex.Message ?? "";

            if (ex is OperationCanceledException)
            {
                err.Title = "Operation Cancelled";
                err.ErrorCode = "CANCELLED";
                err.Summary = "The USB imaging operation was safely cancelled and temporary mounts/files were cleaned up.";
                err.Remediation = "You can restart whenever ready.";
                return err;
            }

            // USB-specific safety & hardware errors
            if (msg.IndexOf("write protected", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("read-only", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "USB Key is Write-Protected / Read-Only";
                err.ErrorCode = "USB_READONLY";
                err.Summary = msg;
                err.Remediation = "Check the physical lock switch on the USB key/SD adapter, or clear read-only attribute via 'diskpart -> select disk N -> attributes disk clear readonly'. If the drive remains read-only, the flash controller may have failed.";
                return err;
            }

            if (msg.IndexOf("SAFETY BLOCK", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "USB Target Safety Protection Triggered";
                err.ErrorCode = "USB_SAFETY_GUARD";
                err.Summary = msg;
                err.Remediation = "Only non-system removable USB drives (or explicitly enabled Virtual Test USB disks) can be partitioned. Rescan USB drives in Stage 4 and select your target USB stick.";
                return err;
            }

            if (msg.IndexOf("exited with code 1603", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("exited with code 1618", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("exited with code 1619", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "Windows Installer (msiexec) Extraction Error";
                err.ErrorCode = "MSI_EXTRACT_ERR";
                err.Summary = msg;
                err.Remediation = "Code 1603/1619 is usually caused by a blocked ZIP/MSI file (Zone.Identifier), a busy Windows Installer service (1618), insufficient free space on C:\\ProgramData, or antivirus blocking msiexec /a. Ensure another MSI install isn't running, verify >=1.5 GB free on C:\\, and inspect C:\\ProgramData\\MtrUsb\\msi_extract.log.";
                return err;
            }

            if (msg.IndexOf("Virtual Disk Service error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("DiskPart reported an imaging error", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "USB Partitioning / DiskPart Error";
                err.ErrorCode = "DISKPART_ERR";
                err.Summary = msg;
                err.Remediation = "Close any File Explorer windows, antivirus scanners, or terminals holding files open on the USB drive, unplug/replug the USB key into a USB 3.0 port, click 'Rescan USB Drives', and retry.";
                return err;
            }

            // Entra ID / AADSTS codes
            if (msg.IndexOf("AADSTS50076", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("AADSTS50079", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("AADSTS50158", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "Interactive MFA Required on Room Account";
                err.ErrorCode = "AADSTS50076";
                err.Summary = "Microsoft Entra ID requires interactive MFA for this Room Resource Account.";
                err.Remediation = "Teams Rooms appliances sign in unattended. Exclude this Room Resource Account from interactive MFA in Entra Conditional Access (or use a Trusted Named Location).";
                return err;
            }

            if (msg.IndexOf("AADSTS53003", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "Blocked by Entra Conditional Access";
                err.ErrorCode = "AADSTS53003";
                err.Summary = "An Entra ID Conditional Access policy blocked sign-in for this Room Account.";
                err.Remediation = "Inspect Entra Sign-in logs for this Room UPN and exclude the Teams Rooms resource group from interactive-only CA blocks.";
                return err;
            }

            if (msg.IndexOf("AADSTS50034", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "Room Account Does Not Exist Yet";
                err.ErrorCode = "AADSTS50034";
                err.Summary = "The Room Resource UPN was not found in this Microsoft Entra ID tenant.";
                err.Remediation = "Go to Stage 3 (M365 Onboarding) and click '1-Click Create & License Room Account'.";
                return err;
            }

            if (msg.IndexOf("AADSTS50126", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "Invalid Room UPN or Password";
                err.ErrorCode = "AADSTS50126";
                err.Summary = "Microsoft Entra ID rejected the room account credentials.";
                err.Remediation = "Verify the Room email/UPN and password in Stage 3, or reset it via '1-Click Create & License Room Account'.";
                return err;
            }

            if (msg.IndexOf("AADSTS50055", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                err.Title = "Room Account Password Expired";
                err.ErrorCode = "AADSTS50055";
                err.Summary = "The Room Account password is expired or flagged ForceChangePasswordNextSignIn.";
                err.Remediation = "Click '1-Click Create & License Room Account' in Stage 3 to automatically disable password expiration.";
                return err;
            }

            Match aadMatch = Regex.Match(msg, @"(AADSTS\d+)\s*:\s*([^\r\n]+)", RegexOptions.IgnoreCase);
            if (aadMatch.Success)
            {
                string code = aadMatch.Groups[1].Value.ToUpperInvariant();
                err.Title = "Entra ID Authentication Response (" + code + ")";
                err.ErrorCode = code;
                err.Summary = aadMatch.Groups[2].Value.Trim();
                err.Remediation = "Verify the Room Account exists, uses cloud-managed credentials, and is excluded from interactive MFA.";
                return err;
            }

            if (ex is UnauthorizedAccessException)
            {
                err.Title = "Administrator Access Required";
                err.ErrorCode = "E_ACCESSDENIED";
                err.Summary = msg;
                err.Remediation = "Right-click TeamsRoomsUsbStudio.exe and select 'Run as administrator' so DISM, DiskPart, BCDBoot, and offline Registry servicing can write to the USB drive.";
                return err;
            }

            if (ex is WebException || ex is SocketException)
            {
                err.Title = "Network / Cloud Connectivity Error";
                err.ErrorCode = "NET_ERR";
                err.Summary = msg;
                err.Remediation = "Verify internet connectivity, DNS resolution, and proxy/TLS rules for *.microsoft.com and graph.microsoft.com.";
                return err;
            }

            IOException ioEx = ex as IOException;
            if (ioEx != null)
            {
                int hr = Marshal.GetHRForException(ioEx) & 0xFFFF;
                if (hr == 112)
                {
                    err.Title = "Insufficient Disk or USB Free Space";
                    err.ErrorCode = "ERROR_DISK_FULL";
                    err.Summary = "The host scratch drive or target USB key ran out of free space during imaging.";
                    err.Remediation = "Use a >=64 GB USB key for Direct Live MTR OS mode (or >=16 GB for Installer USB mode), and ensure at least 12 GB free on the host scratch drive.";
                    return err;
                }
                if (hr == 32 || hr == 33)
                {
                    err.Title = "File or Drive Locked by Another Process";
                    err.ErrorCode = "ERROR_SHARING_VIOLATION";
                    err.Summary = msg;
                    err.Remediation = "Close File Explorer windows or tools accessing the USB drive or ISO file, then retry.";
                    return err;
                }
            }

            err.Title = "USB Studio Operation Error";
            err.Summary = msg;
            err.Remediation = "Review the activity console or open Logs\\usb_studio_" + DateTime.Now.ToString("yyyy-MM-dd") + ".log.";
            return err;
        }

        public static void ValidateSpaceForBuild(UsbMtrBuildConfig cfg, UsbDiskInfo targetUsb)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");

            string scratchDir = String.IsNullOrWhiteSpace(cfg.OutputDirectory) ? @"C:\MTR-USB-Media" : cfg.OutputDirectory;
            string scratchRoot = Path.GetPathRoot(Path.GetFullPath(scratchDir));
            double hostFreeGB = new DriveInfo(scratchRoot).AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);

            double hostRequiredGB = 1.5; // For kit cache + staging
            if (cfg.BuildMode == UsbBuildModeType.BootableInstallerUsb && cfg.InstallerLayout == InstallerUsbLayoutType.SingleFat32SplitSwm)
                hostRequiredGB = 8.5; // Temp exported install.wim before DISM /Split-Image if multi-index/ESD
            else if (cfg.BuildMode == UsbBuildModeType.BootableUnattendedIso)
                hostRequiredGB = 16.5; // ISO staging + output ISO

            if (hostFreeGB < hostRequiredGB)
            {
                throw new InvalidOperationException(String.Format(
                    "Insufficient free space on host scratch drive {0}: {1:F1} GB free, but '{2}' requires at least {3:F1} GB free.",
                    scratchRoot, hostFreeGB, cfg.BuildMode, hostRequiredGB));
            }

            if (cfg.BuildMode != UsbBuildModeType.BootableUnattendedIso)
            {
                if (targetUsb == null)
                    throw new InvalidOperationException("No target USB drive selected. Plug in a USB drive, click 'Rescan USB Drives', and select it in Stage 4.");

                double minUsbGB = (cfg.BuildMode == UsbBuildModeType.DirectBootableUsbOs) ? 28.0 : 14.0;
                if (targetUsb.SizeGB < minUsbGB)
                {
                    throw new InvalidOperationException(String.Format(
                        "Selected USB drive '{0}' is only {1:F1} GB. '{2}' requires at least {3:F0} GB (64 GB+ recommended for Direct Live MTR OS to satisfy MTR HardwareReadiness >=64 GB).",
                        targetUsb.FriendlyName, targetUsb.SizeGB, cfg.BuildMode,
                        cfg.BuildMode == UsbBuildModeType.DirectBootableUsbOs ? 32.0 : 16.0));
                }
            }
        }

        public static async Task<T> ExecuteWithRetryAsync<T>(
            string operationName,
            int maxAttempts,
            int initialDelayMs,
            Func<int, Task<T>> action,
            Action<string> onLog,
            CancellationToken ct)
        {
            Exception lastEx = null;
            int delay = Math.Max(200, initialDelayMs);

            for (int attempt = 1; attempt <= Math.Max(1, maxAttempts); attempt++)
            {
                ct.ThrowIfCancellationRequested();
                bool shouldRetry = false;
                try
                {
                    return await action(attempt);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    LogExceptionToDisk(operationName + " (Attempt " + attempt + ")", ex);
                    if (attempt >= maxAttempts) break;

                    if (onLog != null)
                        onLog(String.Format("[RETRY] {0} transient issue (attempt {1}/{2}): {3} — retrying in {4}ms...",
                            operationName, attempt, maxAttempts, ex.Message, delay));
                    shouldRetry = true;
                }

                if (shouldRetry)
                {
                    await Task.Delay(delay, ct);
                    delay = Math.Min(8000, delay * 2);
                }
            }

            throw lastEx ?? new InvalidOperationException(operationName + " failed after retries.");
        }
    }
}
