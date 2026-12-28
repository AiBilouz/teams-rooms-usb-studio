using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TeamsRoomsUsbStudio
{
    internal sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            this.DoubleBuffered = true;
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.UpdateStyles();
        }
    }

    public class StudioMainForm : Form
    {
        // Fluent Dark Microsoft Teams v2.0 Palette
        private static readonly Color BgCanvas = Color.FromArgb(11, 17, 32);
        private static readonly Color BgHeader = Color.FromArgb(16, 24, 42);
        private static readonly Color BgCard = Color.FromArgb(21, 31, 51);
        private static readonly Color BgInput = Color.FromArgb(13, 20, 35);
        private static readonly Color BorderSubtle = Color.FromArgb(39, 56, 88);
        private static readonly Color TeamsIndigo = Color.FromArgb(91, 95, 199);
        private static readonly Color TeamsIndigoLight = Color.FromArgb(129, 134, 242);
        private static readonly Color AccentCyan = Color.FromArgb(6, 182, 212);
        private static readonly Color AccentGreen = Color.FromArgb(16, 185, 129);
        private static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
        private static readonly Color AccentRed = Color.FromArgb(239, 68, 68);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextMuted = Color.FromArgb(148, 163, 184);

        private readonly Font FontTitle = new Font("Segoe UI Semibold", 13.8f, FontStyle.Bold);
        private readonly Font FontSubtitle = new Font("Segoe UI", 8.7f, FontStyle.Regular);
        private readonly Font FontKpiLabel = new Font("Segoe UI Semibold", 7.6f, FontStyle.Bold);
        private readonly Font FontBody = new Font("Segoe UI", 9.0f, FontStyle.Regular);
        private readonly Font FontBold = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold);
        private readonly Font FontMono = new Font("Consolas", 9.0f, FontStyle.Regular);
        private readonly Font FontDeviceCode = new Font("Consolas", 16.0f, FontStyle.Bold);

        private static int S(int px) { return UiScale.Px(px); }

        // State
        private UsbMtrBuildConfig _config = new UsbMtrBuildConfig();
        private HostReadinessReport _lastHostReport = new HostReadinessReport();
        private List<PrerequisiteItem> _lastPrereqs = new List<PrerequisiteItem>();
        private List<OemDriverPackEntry> _driverPacks = new List<OemDriverPackEntry>();
        private List<UsbDiskInfo> _lastUsbDisks = new List<UsbDiskInfo>();
        private List<WimEditionInfo> _lastWimEditions = new List<WimEditionInfo>();
        private M365TenantSession _m365Session = new M365TenantSession();
        private VerificationSuiteReport _lastVerificationReport;
        private CancellationTokenSource _activeCts;
        private CancellationTokenSource _m365LoginCts;
        private Stopwatch _busyStopwatch;
        private System.Windows.Forms.Timer _elapsedUiTimer;
        private ToolTip _toolTip;
        private bool _suppressUiEvents;
        private string _lastMeetingJoinUrl = "";
        private string _lastBuiltIsoPath = "";

        // Top KPI Tiles
        private KpiMetricTile _kpiHost;
        private KpiMetricTile _kpiPrereq;
        private KpiMetricTile _kpiIso;
        private KpiMetricTile _kpiUsb;
        private KpiMetricTile _kpiM365;
        private KpiMetricTile _kpiVerify;

        // Navigation & Toast
        private WorkflowStepperBar _stepperBar;
        private ToastNotificationBanner _toastBanner;
        private readonly List<Panel> _pages = new List<Panel>();
        private Panel _pageContainer;
        private int _activePageIndex = -1;

        // Bottom Console & Progress
        private Panel _bottomConsolePanel;
        private Panel _consoleLogBoxWrapper;
        private FluentButton _btnToggleConsoleLog;
        private bool _consoleLogCollapsed;
        private int _expandedConsoleHeight;
        private FluentProgressBar _progressBar;
        private Label _lblElapsedTimer;
        private Label _lblProgressStatus;
        private FluentButton _btnCancelActive;
        private RichTextBox _rtbLog;

        // Stage 1 Controls
        private FluentCard _cardHostChecks;
        private FluentCard _cardPrereqs;
        private DataGridView _gridHostChecks;
        private DataGridView _gridPrereqs;
        private ComboBox _cmbIsoCatalog;
        private Label _lblSharedKitBanner;

        // Stage 2 Controls (Room Hardware & Official OEM Drivers)
        private ComboBox _cmbOemPreset;
        private TextBox _txtOemManufacturer;
        private TextBox _txtOemModel;
        private ComboBox _cmbDriverPack;
        private TextBox _txtCustomDriversDir;
        private TextBox _txtAdminPassword;
        private TextBox _txtProMgmtKey;
        private TextBox _txtVirtualCamName;
        private FluentToggle _tglProMgmtAgent;
        private FluentToggle _tglOfflineLockdown;
        private FluentToggle _tglVbCable;
        private FluentToggle _tglVirtualCam;
        private FluentToggle _tglDualScreen;
        private FluentToggle _tglAutoScreenShare;
        private FluentToggle _tglHideMeetingNames;
        private FluentToggle _tglDisableBtBeacon;
        private FluentToggle _tglThirdPartyMeetings;
        private TextBox _txtSkypeXmlPreview;

        // Stage 3 Controls (M365 Onboarding)
        private FluentCard _cardM365Login;
        private TextBox _txtTenantHint;
        private FluentButton _btnM365Connect;
        private FluentButton _btnM365Cancel;
        private Label _lblDeviceCodeValue;
        private Label _lblM365ConnectionSummary;
        private FluentButton _btnOpenDeviceLogin;
        private TextBox _txtRoomDisplayName;
        private TextBox _txtRoomAlias;
        private ComboBox _cmbTenantDomains;
        private TextBox _txtRoomPassword;
        private CheckBox _chkShowRoomPwd;
        private TextBox _txtUsageLocation;
        private ComboBox _cmbLicenseSkus;
        private FluentToggle _tglEnableZeroTouchSignIn;

        // Stage 4 Controls (USB Key Builder)
        private DataGridView _gridUsbTargets;
        private CheckBox _chkShowVirtualTestUsbs;
        private ComboBox _cmbBuildMode;
        private ComboBox _cmbInstallerLayout;
        private ComboBox _cmbSysprepPolicy;
        private TextBox _txtHostname;
        private TextBox _txtProductKey;
        private TextBox _txtIsoPath;
        private ComboBox _cmbWimEdition;
        private TextBox _txtOutputDir;
        private FluentToggle _tglSanProtect;
        private FluentToggle _tglPortablePostSysprep;
        private FluentToggle _tglBypassHwCheck;
        private FluentToggle _tglLegacyBios;
        private FluentToggle _tglOemChannel;
        private FluentToggle _tglPostBuildVerify;
        private FluentToggle _tglSafeEject;
        private TextBox _txtBuildPreflightSummary;
        private FluentButton _btnStartBuild;

        // Stage 5 Controls (Verification Lab)
        private FluentCard _cardTestResults;
        private Label _lblVerifyScoreVal;
        private Label _lblVerifyPassVal;
        private Label _lblVerifyWarnVal;
        private Label _lblVerifyFailVal;
        private DataGridView _gridTestAssertions;
        private TextBox _txtAssertionInspector;
        private FluentButton _btnOpenHtmlReport;

        // Stage 6 Controls (USB Manage & Boot Deck)
        private DataGridView _gridUsbFleet;

        // Stage 7 Controls (Cloud & Live Call)
        private TextBox _txtTestMeetingRoomUpn;
        private TextBox _txtTestMeetingSubject;
        private FluentButton _btnJoinHostTestMeeting;

        public StudioMainForm()
        {
            this.Text = "Microsoft Teams Rooms — Bootable USB OS & Recovery Media Studio v2.0";

            Rectangle workArea = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1600, 1000);
            int minW = Math.Min(S(980), Math.Max(800, workArea.Width - S(16)));
            int minH = Math.Min(S(600), Math.Max(520, workArea.Height - S(16)));
            this.MinimumSize = new Size(minW, minH);

            int targetW = Math.Min(Math.Max(minW, workArea.Width - S(28)), S(1520));
            int targetH = Math.Min(Math.Max(minH, workArea.Height - S(24)), S(940));
            this.Size = new Size(targetW, targetH);

            this.StartPosition = FormStartPosition.CenterScreen;
            if (workArea.Width <= S(1380) || workArea.Height <= S(780))
                this.WindowState = FormWindowState.Maximized;

            this.BackColor = BgCanvas;
            this.ForeColor = TextPrimary;
            this.Font = FontBody;
            this.KeyPreview = true;

            _toolTip = new ToolTip { AutoPopDelay = 9000, InitialDelay = 300, ReshowDelay = 150, ShowAlways = true };

            try
            {
                string icoPath = Path.Combine(PrerequisiteAndHostEngine.StudioRootDir, "TeamsRoomsUsbStudio.ico");
                if (File.Exists(icoPath))
                    this.Icon = new Icon(icoPath);
            }
            catch { }

            DiagnosticsAndResilience.SetUiLogSink(AppendLog);

            _elapsedUiTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _elapsedUiTimer.Tick += (s, e) =>
            {
                if (_busyStopwatch != null && _busyStopwatch.IsRunning && _lblElapsedTimer != null)
                {
                    TimeSpan ts = _busyStopwatch.Elapsed;
                    _lblElapsedTimer.Text = String.Format("{0:00}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
                }
            };

            LoadSavedConfigSafe();
            BuildUiHierarchy();
            BindConfigToControls();

            this.KeyDown += OnFormKeyDown;
            this.Shown += async (s, e) =>
            {
                SelectPage(0);
                AppendLog("[STUDIO] TeamsRoomsUsbStudio v2.0 ready (SRSDeploymentKit 5.7.112.0 Direct Bootable USB OS & CreateSrsMedia Installer Engine).");
                await RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: true);
            };
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                e.Handled = true;
                var _ = RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: false);
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                e.Handled = true;
                SaveConfigSafe();
                ShowToast(ToastTone.Success, "Configuration saved to usb_studio_config.json.");
            }
            else if (e.Control && e.KeyCode == Keys.T)
            {
                e.Handled = true;
                SelectPage(4);
                var _ = RunFullSelfTestClickedAsync();
            }
            else if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7)
            {
                e.Handled = true;
                SelectPage((int)(e.KeyCode - Keys.D1));
            }
        }

        private string SettingsFilePath
        {
            get { return Path.Combine(PrerequisiteAndHostEngine.StudioRootDir, "usb_studio_config.json"); }
        }

        private void LoadSavedConfigSafe()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var loaded = ser.Deserialize<UsbMtrBuildConfig>(json);
                    if (loaded != null)
                        _config = loaded;
                }
            }
            catch (Exception ex)
            {
                DiagnosticsAndResilience.LogExceptionToDisk("LoadSavedConfigSafe", ex);
            }

            if (String.IsNullOrWhiteSpace(_config.WindowsIsoPath) || !File.Exists(_config.WindowsIsoPath))
            {
                string defaultIso = PrerequisiteAndHostEngine.FindDefaultWindowsIso();
                if (!String.IsNullOrEmpty(defaultIso))
                    _config.WindowsIsoPath = defaultIso;
            }
        }

        private void SaveConfigSafe()
        {
            try
            {
                SyncControlsToConfig();
                var ser = new JavaScriptSerializer();
                File.WriteAllText(SettingsFilePath, ser.Serialize(_config), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                DiagnosticsAndResilience.LogExceptionToDisk("SaveConfigSafe", ex);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveConfigSafe();
            if (_elapsedUiTimer != null) _elapsedUiTimer.Stop();
            if (_activeCts != null) { try { _activeCts.Cancel(); } catch { } }
            if (_m365LoginCts != null) { try { _m365LoginCts.Cancel(); } catch { } }
            base.OnFormClosing(e);
        }

        // =========================================================================
        // UI HIERARCHY CONSTRUCTION
        // =========================================================================

        private void BuildUiHierarchy()
        {
            _pageContainer = new BufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgCanvas,
                Padding = UiScale.Pad(16, 10, 16, 10)
            };

            _toastBanner = new ToastNotificationBanner();

            Panel bottomConsole = BuildBottomConsolePanel();
            _stepperBar = BuildWorkflowStepperBar();
            Panel kpiStrip = BuildKpiStripPanel();
            Panel topHeader = BuildTopHeaderPanel();

            _pages.Add(BuildPage1HostAndKit());
            _pages.Add(BuildPage2HardwareAndDrivers());
            _pages.Add(BuildPage3M365Onboarding());
            _pages.Add(BuildPage4UsbBuilder());
            _pages.Add(BuildPage5VerificationLab());
            _pages.Add(BuildPage6UsbFleetAndBoot());
            _pages.Add(BuildPage7PortalsAndLiveTest());

            foreach (Panel p in _pages)
            {
                p.Dock = DockStyle.Fill;
                p.Visible = false;
                _pageContainer.Controls.Add(p);
            }

            this.Controls.Add(_pageContainer);
            this.Controls.Add(_toastBanner);
            this.Controls.Add(bottomConsole);
            this.Controls.Add(_stepperBar);
            this.Controls.Add(kpiStrip);
            this.Controls.Add(topHeader);
        }

        private Panel BuildTopHeaderPanel()
        {
            var header = new BufferedPanel { Dock = DockStyle.Top, Height = S(62), BackColor = BgHeader };

            var rightActions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = BgHeader,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            var btnRescan = CreateFluentBtn("Re-Scan", ButtonTone.Surface, 86, 32, "Re-scan host tools, shared MTR kit & attached USB keys (F5)");
            btnRescan.Margin = new Padding(0, 0, S(8), 0);
            btnRescan.Click += async (s, e) => await RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: false);

            var btnLogs = CreateFluentBtn("Logs", ButtonTone.Surface, 70, 32, "Open diagnostic logs & HTML scorecards folder");
            btnLogs.Margin = new Padding(0, 0, S(8), 0);
            btnLogs.Click += (s, e) => OpenExplorerPath(DiagnosticsAndResilience.LogsDir);

            var btnSelfTest = CreateFluentBtn("Self-Test", ButtonTone.Success, 94, 32, "Run full Authenticode, WIM, XML/AST & cloud readiness audit (Ctrl+T)");
            btnSelfTest.Margin = new Padding(0, 0, S(8), 0);
            btnSelfTest.Click += async (s, e) => { SelectPage(4); await RunFullSelfTestClickedAsync(); };

            var btnBuildQuick = CreateFluentBtn("Build USB  →", ButtonTone.Cyan, 122, 32, "Jump to Stage 4 to flash your bootable MTR USB key");
            btnBuildQuick.Margin = new Padding(0);
            btnBuildQuick.Click += (s, e) => SelectPage(3);

            rightActions.Controls.AddRange(new Control[] { btnRescan, btnLogs, btnSelfTest, btnBuildQuick });

            Action layoutHeaderActions = () =>
            {
                int rx = Math.Max(S(220), header.ClientSize.Width - S(16) - rightActions.PreferredSize.Width);
                int ry = Math.Max(S(4), (header.ClientSize.Height - rightActions.PreferredSize.Height) / 2);
                rightActions.Location = new Point(rx, ry);
            };
            header.Resize += (s, e) => { layoutHeaderActions(); header.Invalidate(); };

            header.Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                using (var brush = new LinearGradientBrush(new Rectangle(0, 0, S(5), Math.Max(10, header.Height)), AccentCyan, TeamsIndigo, LinearGradientMode.Vertical))
                    g.FillRectangle(brush, 0, 0, S(5), header.Height);
                using (var pen = new Pen(BorderSubtle, 1))
                    g.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);

                int leftX = S(18);
                int maxTextW = Math.Max(S(180), rightActions.Left - leftX - S(14));

                string titleTxt = "Microsoft Teams Rooms — Bootable USB OS & Recovery Studio";
                string subTxt = "v2.0 Enterprise  •  MTRoW 5.7.112.0 Direct Live USB OS + CreateSrsMedia Installer  •  17 OEM Driver Packs  •  M365 & Forensics";

                int hTitle = TextRenderer.MeasureText(g, "Ag", FontTitle).Height;
                int hSub = TextRenderer.MeasureText(g, "Ag", FontSubtitle).Height;
                int topY = Math.Max(S(4), (header.Height - (hTitle + hSub + S(2))) / 2);

                TextRenderer.DrawText(g, titleTxt, FontTitle, new Rectangle(leftX, topY, maxTextW, hTitle + 2), TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, subTxt, FontSubtitle, new Rectangle(leftX + S(1), topY + hTitle + S(1), maxTextW, hSub + 2), TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            };

            header.Controls.Add(rightActions);
            layoutHeaderActions();
            return header;
        }

        private Panel BuildKpiStripPanel()
        {
            var outer = new BufferedPanel { Dock = DockStyle.Top, Height = S(76), BackColor = BgCanvas, Padding = UiScale.Pad(16, 6, 16, 6) };
            var tlp = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, BackColor = BgCanvas, Margin = new Padding(0) };
            for (int i = 0; i < 6; i++)
                tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.666f));

            _kpiHost = CreateKpiTile("HOST & IMAGING", "Scanning...", "DISM, DiskPart, BCDBoot", TeamsIndigo, 0, true, false);
            _kpiPrereq = CreateKpiTile("MTR 5.7 KIT", "Scanning...", "Shared / Local Kit", AccentGreen, 0, false, false);
            _kpiIso = CreateKpiTile("WINDOWS 11 ISO", "Checking...", "Enterprise x64 Media", AccentCyan, 3, false, false);
            _kpiUsb = CreateKpiTile("TARGET USB KEY", "Scanning...", "Physical USB Bus", AccentAmber, 3, false, false);
            _kpiM365 = CreateKpiTile("M365 TENANT", "Not Connected", "Click to Configure", TeamsIndigoLight, 2, false, false);
            _kpiVerify = CreateKpiTile("VERIFICATION LAB", "Ready to Audit", "Click to Run Checks", AccentGreen, 4, false, true);

            tlp.Controls.Add(_kpiHost, 0, 0);
            tlp.Controls.Add(_kpiPrereq, 1, 0);
            tlp.Controls.Add(_kpiIso, 2, 0);
            tlp.Controls.Add(_kpiUsb, 3, 0);
            tlp.Controls.Add(_kpiM365, 4, 0);
            tlp.Controls.Add(_kpiVerify, 5, 0);

            outer.Controls.Add(tlp);
            return outer;
        }

        private KpiMetricTile CreateKpiTile(string title, string val, string sub, Color topAccent, int targetPage, bool isFirst, bool isLast)
        {
            int halfGap = S(4);
            var tile = new KpiMetricTile
            {
                Dock = DockStyle.Fill,
                Category = title,
                ValueText = val,
                SubText = sub,
                AccentColor = topAccent,
                ValueColor = TextPrimary,
                Margin = new Padding(isFirst ? 0 : halfGap, 0, isLast ? 0 : halfGap, 0)
            };
            tile.Click += (s, e) => SelectPage(targetPage);
            _toolTip.SetToolTip(tile, "Click to open " + title);
            return tile;
        }

        private WorkflowStepperBar BuildWorkflowStepperBar()
        {
            var bar = new WorkflowStepperBar { Dock = DockStyle.Top };
            bar.SetSteps(
                new[] { "Readiness & Kit", "Room & Drivers", "M365 Onboarding", "Build USB Key", "Verify & Test", "USB Manage & Boot", "Cloud & Call" },
                new[] { "Host & Kit", "OEM Drivers", "M365 Sign-In", "Build USB", "Verify Lab", "USB Fleet", "Cloud & Call" });
            bar.StepSelected += SelectPage;
            return bar;
        }

        private void SelectPage(int index)
        {
            if (index < 0 || index >= _pages.Count) return;
            _activePageIndex = index;
            _stepperBar.SelectedIndex = index;
            for (int i = 0; i < _pages.Count; i++)
                _pages[i].Visible = (i == index);

            if (index == 1) RefreshSkypeXmlPreview();
            if (index == 3 || index == 5)
            {
                var _ = RefreshUsbDisksAsync();
                if (index == 3) RefreshBuildPreflightSummary();
            }
        }

        private void ShowToast(ToastTone tone, string message, int autoHideMs = 6000)
        {
            SafeUi(() =>
            {
                if (_toastBanner != null) _toastBanner.ShowToast(tone, message, autoHideMs);
            });
        }

        private Panel BuildBottomConsolePanel()
        {
            Rectangle workArea = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1600, 1000);
            _expandedConsoleHeight = workArea.Height <= S(740) ? S(100) : S(128);

            _bottomConsolePanel = new BufferedPanel { Dock = DockStyle.Bottom, Height = _expandedConsoleHeight, BackColor = BgHeader, Padding = UiScale.Pad(16, 4, 16, 6) };
            _bottomConsolePanel.Paint += (s, e) => { using (var pen = new Pen(BorderSubtle, 1)) e.Graphics.DrawLine(pen, 0, 0, _bottomConsolePanel.Width, 0); };

            var topBar = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(32), ColumnCount = 4, RowCount = 1, BackColor = BgHeader, Margin = new Padding(0) };
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _progressBar = new FluentProgressBar { Size = UiScale.Sz(210, 18), Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, S(8), 0), Value = 0 };
            _lblElapsedTimer = new Label { Text = "00:00", Font = FontMono, ForeColor = TextMuted, UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, S(10), 0) };
            _lblProgressStatus = new Label { Text = "Ready.", Font = FontBold, ForeColor = AccentCyan, UseMnemonic = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };

            var rightBtns = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };

            _btnCancelActive = CreateFluentBtn("Cancel", ButtonTone.Danger, 74, 25, "Safely cancel the active USB imaging operation");
            _btnCancelActive.Margin = new Padding(0, 0, S(6), 0);
            _btnCancelActive.Enabled = false;
            _btnCancelActive.Click += (s, e) =>
            {
                if (_activeCts != null) { try { _activeCts.Cancel(); AppendLog("[CANCEL] Cancellation requested — cleaning up safely..."); } catch { } }
            };

            var btnCopyLog = CreateFluentBtn("Copy Log", ButtonTone.Surface, 82, 25, "Copy activity log to clipboard");
            btnCopyLog.Margin = new Padding(0, 0, S(6), 0);
            btnCopyLog.Click += (s, e) => { if (!String.IsNullOrEmpty(_rtbLog.Text)) { Clipboard.SetText(_rtbLog.Text); ShowToast(ToastTone.Info, "Activity log copied to clipboard."); } };

            var btnClear = CreateFluentBtn("Clear", ButtonTone.Surface, 62, 25, "Clear activity console");
            btnClear.Margin = new Padding(0, 0, S(6), 0);
            btnClear.Click += (s, e) => _rtbLog.Clear();

            _btnToggleConsoleLog = CreateFluentBtn("Hide Log", ButtonTone.Surface, 78, 25, "Collapse or expand the live console");
            _btnToggleConsoleLog.Margin = new Padding(0);
            _btnToggleConsoleLog.Click += (s, e) =>
            {
                _consoleLogCollapsed = !_consoleLogCollapsed;
                _consoleLogBoxWrapper.Visible = !_consoleLogCollapsed;
                _bottomConsolePanel.Height = _consoleLogCollapsed ? S(42) : _expandedConsoleHeight;
                _btnToggleConsoleLog.Text = _consoleLogCollapsed ? "Show Log" : "Hide Log";
                _btnToggleConsoleLog.EnsureTextFits();
            };

            rightBtns.Controls.AddRange(new Control[] { _btnCancelActive, btnCopyLog, btnClear, _btnToggleConsoleLog });
            topBar.Controls.Add(_progressBar, 0, 0);
            topBar.Controls.Add(_lblElapsedTimer, 1, 0);
            topBar.Controls.Add(_lblProgressStatus, 2, 0);
            topBar.Controls.Add(rightBtns, 3, 0);

            _consoleLogBoxWrapper = new BufferedPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(9, 13, 24), Padding = UiScale.Pad(6, 4, 4, 4) };
            _consoleLogBoxWrapper.Paint += (s, e) => { using (var pen = new Pen(Color.FromArgb(32, 46, 74), 1)) e.Graphics.DrawRectangle(pen, 0, 0, _consoleLogBoxWrapper.Width - 1, _consoleLogBoxWrapper.Height - 1); };

            _rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(9, 13, 24),
                ForeColor = Color.FromArgb(203, 213, 225),
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = FontMono,
                DetectUrls = true
            };
            _rtbLog.LinkClicked += (s, e) => OpenUrlSafe(e.LinkText);
            _consoleLogBoxWrapper.Controls.Add(_rtbLog);

            _bottomConsolePanel.Controls.Add(_consoleLogBoxWrapper);
            _bottomConsolePanel.Controls.Add(topBar);
            return _bottomConsolePanel;
        }

        // =========================================================================
        // STAGE 1: HOST READINESS & SHARED/LOCAL MTR 5.7.112.0 KIT
        // =========================================================================

        private Panel BuildPage1HostAndKit()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };
            var split = CreateTwoColumnSplit(48f, 52f);

            _cardHostChecks = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, S(6), 0),
                Title = "Host Servicing Tools & USB Bus Readiness",
                Subtitle = "DISM, DiskPart, BCDBoot, BCDEdit & Kit Link",
                AccentColor = AccentCyan,
                BadgeText = "SCANNING",
                BadgeColor = AccentCyan
            };

            var hostBtnBar = CreateActionToolbar();
            var btnRescanHost = CreateFluentBtn("Re-Scan Host & USB", ButtonTone.Primary, 152, 32, "Re-scan host tools and detect newly plugged-in USB drives");
            btnRescanHost.Click += async (s, e) => await RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: false);

            var btnNextDrivers = CreateFluentBtn("Room & Drivers  →", ButtonTone.Cyan, 146, 32, "Proceed to Stage 2: OEM Hardware & Driver Packs");
            btnNextDrivers.Click += (s, e) => SelectPage(1);

            hostBtnBar.Controls.AddRange(new Control[] { btnRescanHost, btnNextDrivers });

            var sharedBannerPanel = new BufferedPanel { Dock = DockStyle.Bottom, Height = S(54), BackColor = Color.FromArgb(14, 34, 42), Padding = UiScale.Pad(10, 6, 10, 6) };
            sharedBannerPanel.Paint += (s, e) => { using (var pen = new Pen(AccentCyan, 1)) e.Graphics.DrawRectangle(pen, 0, 0, sharedBannerPanel.Width - 1, sharedBannerPanel.Height - 1); };
            _lblSharedKitBanner = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(186, 230, 253),
                UseMnemonic = false,
                Text = "Scanning sibling TeamsRoomsVMStudio\\Prerequisites to reuse SRSDeploymentKit 5.7.112.0 & Windows 11 ISO without duplicating disk space..."
            };
            sharedBannerPanel.Controls.Add(_lblSharedKitBanner);

            _gridHostChecks = CreateDarkGrid();
            _gridHostChecks.Columns.Add("Category", "Area");
            _gridHostChecks.Columns.Add("Name", "Readiness Check");
            _gridHostChecks.Columns.Add("Status", "Status");
            _gridHostChecks.Columns.Add("Value", "Detected State");
            _gridHostChecks.Columns.Add("Notes", "Guidance");
            _gridHostChecks.Columns[0].Width = S(72);
            _gridHostChecks.Columns[1].Width = S(148);
            _gridHostChecks.Columns[2].Width = S(64);
            _gridHostChecks.Columns[3].Width = S(124);
            _gridHostChecks.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            _cardHostChecks.Controls.Add(_gridHostChecks);
            _cardHostChecks.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = S(6), BackColor = Color.Transparent });
            _cardHostChecks.Controls.Add(sharedBannerPanel);
            _cardHostChecks.Controls.Add(hostBtnBar);

            // RIGHT CARD: Prerequisites
            _cardPrereqs = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(S(6), 0, 0, 0),
                Title = "Official MTR 5.7.112.0 Kit & Windows 11 Media",
                Subtitle = "Auto-shares TeamsRoomsVMStudio Kit + Direct ISO Downloader",
                AccentColor = AccentGreen,
                BadgeText = "CHECKING",
                BadgeColor = AccentGreen
            };

            var prereqTopBar = CreateActionToolbar();
            var btnDlMissing = CreateFluentBtn("Download Missing", ButtonTone.Success, 134, 32, "Download all missing required MTR packages");
            btnDlMissing.Click += async (s, e) => await DownloadAllMissingPrereqsAsync();

            var btnDlSelected = CreateFluentBtn("Download / Repair", ButtonTone.Primary, 134, 32, "Download or re-stage the selected prerequisite locally");
            btnDlSelected.Click += async (s, e) => await DownloadSelectedPrereqAsync();

            var btnHash = CreateFluentBtn("Verify SHA-256", ButtonTone.Surface, 112, 32, "Compute SHA-256 hash of selected file");
            btnHash.Click += async (s, e) => await VerifySelectedPrereqHashAsync();

            var btnOpenPrereqFolder = CreateFluentBtn("Folder", ButtonTone.Surface, 72, 32, "Open local Prerequisites folder");
            btnOpenPrereqFolder.Click += (s, e) => OpenExplorerPath(PrerequisiteAndHostEngine.PrerequisitesDir);

            prereqTopBar.Controls.AddRange(new Control[] { btnDlMissing, btnDlSelected, btnHash, btnOpenPrereqFolder });

            var isoDlPanel = new BufferedPanel { Dock = DockStyle.Bottom, Height = S(64), BackColor = BgInput, Padding = UiScale.Pad(10, 5, 10, 5) };
            isoDlPanel.Paint += (s, e) => { using (var pen = new Pen(BorderSubtle, 1)) e.Graphics.DrawRectangle(pen, 0, 0, isoDlPanel.Width - 1, isoDlPanel.Height - 1); };
            var isoGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = BgInput };
            isoGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            isoGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            isoGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            isoGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var lblIsoCat = new Label
            {
                Text = "Microsoft Evaluation Center — Direct Windows 11 Enterprise x64 ISO Downloader:",
                Font = new Font("Segoe UI Semibold", 8.3f, FontStyle.Bold),
                ForeColor = AccentCyan,
                UseMnemonic = false,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, S(3))
            };
            isoGrid.SetColumnSpan(lblIsoCat, 2);

            _cmbIsoCatalog = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = BgCard, ForeColor = TextPrimary, FlatStyle = FlatStyle.Flat, Font = FontBody, Margin = new Padding(0, S(1), S(8), 0) };
            foreach (var entry in PrerequisiteAndHostEngine.GetOfficialIsoCatalog())
                _cmbIsoCatalog.Items.Add(entry);
            if (_cmbIsoCatalog.Items.Count > 0) _cmbIsoCatalog.SelectedIndex = 0;

            var btnDlIso = CreateFluentBtn("Download ISO", ButtonTone.Primary, 118, 27);
            btnDlIso.Margin = new Padding(0);
            btnDlIso.Anchor = AnchorStyles.Right;
            btnDlIso.Click += async (s, e) => await DownloadCatalogIsoAsync();

            isoGrid.Controls.Add(lblIsoCat, 0, 0);
            isoGrid.Controls.Add(_cmbIsoCatalog, 0, 1);
            isoGrid.Controls.Add(btnDlIso, 1, 1);
            isoDlPanel.Controls.Add(isoGrid);

            _gridPrereqs = CreateDarkGrid();
            _gridPrereqs.Columns.Add("Name", "Component / Package");
            _gridPrereqs.Columns.Add("Category", "Category");
            _gridPrereqs.Columns.Add("Version", "Version");
            _gridPrereqs.Columns.Add("Status", "Resolved Status");
            _gridPrereqs.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridPrereqs.Columns[1].Width = S(118);
            _gridPrereqs.Columns[2].Width = S(92);
            _gridPrereqs.Columns[3].Width = S(150);

            _cardPrereqs.Controls.Add(_gridPrereqs);
            _cardPrereqs.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = S(6), BackColor = Color.Transparent });
            _cardPrereqs.Controls.Add(isoDlPanel);
            _cardPrereqs.Controls.Add(prereqTopBar);

            split.Controls.Add(_cardHostChecks, 0, 0);
            split.Controls.Add(_cardPrereqs, 1, 0);
            page.Controls.Add(split);
            return page;
        }

        // =========================================================================
        // STAGE 2: OEM ROOM HARDWARE, 17 OFFICIAL DRIVER PACKS & SKYPESETTINGS.XML
        // =========================================================================

        private Panel BuildPage2HardwareAndDrivers()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };
            var split = CreateTwoColumnSplit(56f, 44f);

            var leftCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, S(6), 0),
                Title = "Target Room Hardware, Official OEM Driver Packs & Policies",
                Subtitle = "17 SRSDeploymentKit 5.7.112.0 OEM Packs + Custom Drivers + PMP Agent",
                AccentColor = TeamsIndigo,
                BadgeText = "OEM & DRIVERS",
                BadgeColor = TeamsIndigoLight
            };

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = UiScale.Pad(2, 0, 6, 4) };
            var formGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = UiScale.Pad(0, 0, 4, 8) };
            formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            formGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));

            int r = 0;
            AddGridSpanControl(formGrid, CreateFieldCaption("Target Physical Hardware Preset:"), ref r);
            _cmbOemPreset = CreateStretchCombo(ComboBoxStyle.DropDownList);
            foreach (var p in PrerequisiteAndHostEngine.GetOemHardwarePresets())
                _cmbOemPreset.Items.Add(p);
            _cmbOemPreset.SelectedIndexChanged += OnOemPresetChanged;
            AddGridSpanControl(formGrid, _cmbOemPreset, ref r);

            AddGridPair(formGrid,
                CreateLabeledPanel("OEM Manufacturer (Windows OEMInformation):", out _txtOemManufacturer),
                CreateLabeledPanel("OEM Model Name:", out _txtOemModel),
                ref r);
            _txtOemManufacturer.TextChanged += OnAnySettingChanged;
            _txtOemModel.TextChanged += OnAnySettingChanged;

            AddGridSpanControl(formGrid, CreateSectionDivider("OFFICIAL MICROSOFT MTR OEM DRIVER PACK (Injected Offline via DISM / Out-of-Box Drivers)"), ref r);

            var drvPackRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(48), ColumnCount = 2, Margin = new Padding(0) };
            drvPackRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            drvPackRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _cmbDriverPack = CreateStretchCombo(ComboBoxStyle.DropDownList);
            ReloadDriverPackCombo();
            _cmbDriverPack.SelectedIndexChanged += OnAnySettingChanged;

            var btnDlDriverPack = CreateFluentBtn("Download Pack", ButtonTone.Success, 122, 27, "Download, Authenticode-verify & extract the selected official Microsoft OEM driver pack now");
            btnDlDriverPack.Margin = UiScale.Pad(6, 19, 2, 0);
            btnDlDriverPack.Click += async (s, e) => await DownloadSelectedDriverPackClickedAsync();

            drvPackRow.Controls.Add(WrapWithCaption("SRSDeploymentKit 5.7.112.0 Certified OEM Driver Pack:", _cmbDriverPack), 0, 0);
            drvPackRow.Controls.Add(btnDlDriverPack, 1, 0);
            AddGridSpanControl(formGrid, drvPackRow, ref r);

            var customDrvRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(48), ColumnCount = 2, Margin = new Padding(0) };
            customDrvRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            customDrvRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var customDrvField = CreateLabeledPanel("Optional Custom Local Hardware Drivers Folder (.inf — NIC/Wi-Fi/Chipset/Audio):", out _txtCustomDriversDir);
            _txtCustomDriversDir.TextChanged += OnAnySettingChanged;
            var btnBrowseDrv = CreateFluentBtn("Browse...", ButtonTone.Surface, 84, 27);
            btnBrowseDrv.Margin = UiScale.Pad(4, 19, 2, 0);
            btnBrowseDrv.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog { Description = "Select folder containing extracted .inf drivers for target hardware" })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _txtCustomDriversDir.Text = fbd.SelectedPath;
                }
            };
            customDrvRow.Controls.Add(customDrvField, 0, 0);
            customDrvRow.Controls.Add(btnBrowseDrv, 1, 0);
            AddGridSpanControl(formGrid, customDrvRow, ref r);

            AddGridPair(formGrid,
                CreateLabeledPanel("Local 'Admin' Password (default: sfb):", out _txtAdminPassword),
                CreateLabeledPanel("Optional Pro Mgmt Enrollment Key:", out _txtProMgmtKey),
                ref r);
            _txtAdminPassword.TextChanged += OnAnySettingChanged;
            _txtProMgmtKey.TextChanged += OnAnySettingChanged;

            AddGridSpanControl(formGrid, CreateSectionDivider("APPLIANCE AGENTS & OPTIONAL LAB PERIPHERALS (Rigel OEMImaging.ps1)"), ref r);

            _tglProMgmtAgent = CreateSleekToggle("Pre-Install Teams Rooms Pro Management Agent (ManagedRoomsInstaller.msi)", true, AccentCyan);
            AddGridSpanControl(formGrid, _tglProMgmtAgent, ref r);

            _tglOfflineLockdown = CreateSleekToggle("Apply MTR 25H2 Kiosk Lockdown & Prune 9 Non-Appliance Features Offline", true, TeamsIndigo);
            AddGridSpanControl(formGrid, _tglOfflineLockdown, ref r);

            _tglVbCable = CreateSleekToggle("Inject VB-Audio Virtual Mic/Speaker (Optional — leave OFF for real room AV hardware)", false, AccentGreen);
            AddGridSpanControl(formGrid, _tglVbCable, ref r);

            _tglVirtualCam = CreateSleekToggle("Inject UnityCapture Virtual Camera (Optional — leave OFF for real USB webcams)", false, AccentGreen);
            AddGridSpanControl(formGrid, _tglVirtualCam, ref r);

            AddGridSpanControl(formGrid, CreateLabeledPanel("Optional Virtual Camera Name (used only if Virtual Camera enabled above):", out _txtVirtualCamName), ref r);
            _txtVirtualCamName.TextChanged += OnAnySettingChanged;

            AddGridSpanControl(formGrid, CreateSectionDivider("TEAMS ROOMS CONSOLE POLICIES (SkypeSettings.xml)"), ref r);

            _tglDualScreen = CreateSleekToggle("Dual-Screen Display Mode", false, TeamsIndigo);
            _tglAutoScreenShare = CreateSleekToggle("Auto-Share Content Ingest", true, TeamsIndigo);
            AddGridPair(formGrid, _tglDualScreen, _tglAutoScreenShare, ref r);

            _tglHideMeetingNames = CreateSleekToggle("Hide Meeting Titles on Console", false, TeamsIndigo);
            _tglDisableBtBeacon = CreateSleekToggle("Disable Bluetooth Beaconing", false, TeamsIndigo);
            AddGridPair(formGrid, _tglHideMeetingNames, _tglDisableBtBeacon, ref r);

            _tglThirdPartyMeetings = CreateSleekToggle("Enable Direct Guest Join for Zoom & Cisco Webex Meetings", true, TeamsIndigo);
            AddGridSpanControl(formGrid, _tglThirdPartyMeetings, ref r);

            scroll.Controls.Add(formGrid);
            leftCard.Controls.Add(scroll);

            // RIGHT CARD: Live SkypeSettings.xml
            var rightCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(S(6), 0, 0, 0),
                Title = "Live Zero-Touch SkypeSettings.xml",
                Subtitle = "Auto-applied via OEMFirstRun.ps1 on first USB boot",
                AccentColor = AccentCyan,
                BadgeText = "LIVE XML",
                BadgeColor = AccentCyan
            };

            var xmlBtnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Padding = UiScale.Pad(0, 8, 0, 0) };

            var btnCopyXml = CreateFluentBtn("Copy XML", ButtonTone.Primary, 102, 32);
            btnCopyXml.Click += (s, e) => { RefreshSkypeXmlPreview(); Clipboard.SetText(_txtSkypeXmlPreview.Text); ShowToast(ToastTone.Success, "SkypeSettings.xml copied to clipboard."); };

            var btnExportAll = CreateFluentBtn("Export All 7 Scripts", ButtonTone.Surface, 148, 32, "Export SkypeSettings.xml, Live/Installer Unattend XMLs, EI.cfg & PowerShell hooks");
            btnExportAll.Click += (s, e) => ExportProvisioningScriptsInteractive();

            var btnNextM365 = CreateFluentBtn("M365 Onboarding  →", ButtonTone.Cyan, 160, 32);
            btnNextM365.Click += (s, e) => SelectPage(2);

            xmlBtnBar.Controls.AddRange(new Control[] { btnCopyXml, btnExportAll, btnNextM365 });

            _txtSkypeXmlPreview = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BackColor = Color.FromArgb(10, 15, 28),
                ForeColor = Color.FromArgb(165, 243, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Font = FontMono
            };

            rightCard.Controls.Add(_txtSkypeXmlPreview);
            rightCard.Controls.Add(xmlBtnBar);

            split.Controls.Add(leftCard, 0, 0);
            split.Controls.Add(rightCard, 1, 0);
            page.Controls.Add(split);
            return page;
        }

        // =========================================================================
        // STAGE 3: MICROSOFT 365 TENANT ONBOARDING
        // =========================================================================

        private Panel BuildPage3M365Onboarding()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };
            var split = CreateTwoColumnSplit(47f, 53f);

            _cardM365Login = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, S(6), 0),
                Title = "Step A — Connect to Microsoft 365",
                Subtitle = "Entra ID OAuth2 Device-Code Sign-In",
                AccentColor = TeamsIndigo,
                BadgeText = "OAUTH2",
                BadgeColor = AccentAmber
            };

            var leftGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true };
            leftGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            int lr = 0;

            AddGridSpanControl(leftGrid, CreateLabeledPanel("Tenant Domain or ID (Optional — leave blank for standard M365 login):", out _txtTenantHint), ref lr, 1);

            var loginBtnRow = CreateActionToolbar();
            _btnM365Connect = CreateFluentBtn("Sign In with Device Code", ButtonTone.Primary, 200, 34);
            _btnM365Connect.Click += async (s, e) => await StartM365DeviceCodeSignInAsync();
            _btnM365Cancel = CreateFluentBtn("Cancel", ButtonTone.Surface, 86, 34);
            _btnM365Cancel.Enabled = false;
            _btnM365Cancel.Click += (s, e) => { if (_m365LoginCts != null) { try { _m365LoginCts.Cancel(); } catch { } } };
            loginBtnRow.Controls.AddRange(new Control[] { _btnM365Connect, _btnM365Cancel });
            AddGridSpanControl(leftGrid, loginBtnRow, ref lr, 1);

            var codeBox = new BufferedPanel { Dock = DockStyle.Top, Height = S(108), BackColor = BgInput, Margin = UiScale.Pad(2, 2, 2, 4), Padding = UiScale.Pad(12, 8, 12, 8) };
            codeBox.Paint += (s, e) => { using (var pen = new Pen(TeamsIndigo, 1)) e.Graphics.DrawRectangle(pen, 0, 0, codeBox.Width - 1, codeBox.Height - 1); };
            var codeStack = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = BgInput };
            codeStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            codeStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            codeStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            codeStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            codeStack.Controls.Add(new Label { Text = "ENTRA ID DEVICE VERIFICATION CODE:", Font = FontKpiLabel, ForeColor = TextMuted, UseMnemonic = false, AutoSize = true }, 0, 0);
            _lblDeviceCodeValue = new Label { Text = "— — — — — — — —", Font = FontDeviceCode, ForeColor = AccentCyan, UseMnemonic = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            codeStack.Controls.Add(_lblDeviceCodeValue, 0, 1);

            _btnOpenDeviceLogin = CreateFluentBtn("Copy Code & Open Browser", ButtonTone.Surface, 198, 28);
            _btnOpenDeviceLogin.Enabled = false;
            _btnOpenDeviceLogin.Margin = new Padding(0);
            _btnOpenDeviceLogin.Click += (s, e) =>
            {
                if (!String.IsNullOrEmpty(_lblDeviceCodeValue.Text) && !_lblDeviceCodeValue.Text.Contains("—"))
                {
                    Clipboard.SetText(_lblDeviceCodeValue.Text.Trim());
                    ShowToast(ToastTone.Success, "Device code copied! Paste it at https://microsoft.com/devicelogin.");
                }
                OpenUrlSafe("https://microsoft.com/devicelogin");
            };
            codeStack.Controls.Add(_btnOpenDeviceLogin, 0, 2);
            codeBox.Controls.Add(codeStack);
            AddGridSpanControl(leftGrid, codeBox, ref lr, 1);

            _lblM365ConnectionSummary = new Label
            {
                Dock = DockStyle.Top,
                Height = S(78),
                UseMnemonic = false,
                Font = FontBody,
                ForeColor = TextMuted,
                Text = "Not connected yet. Sign in to auto-load your verified domains and Teams Rooms Pro/Basic licenses, or manually type your existing Room Resource UPN & Password on the right."
            };
            AddGridSpanControl(leftGrid, _lblM365ConnectionSummary, ref lr, 1);
            _cardM365Login.Controls.Add(leftGrid);

            // RIGHT CARD: Room Resource Provisioning
            var rightCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(S(6), 0, 0, 0),
                Title = "Step B — Room Resource Account & Zero-Touch Sign-In",
                Subtitle = "Provision via Graph + Embed in USB SkypeSettings.xml",
                AccentColor = AccentCyan,
                BadgeText = "ZERO-TOUCH",
                BadgeColor = AccentCyan
            };

            var rGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true };
            rGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            rGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            int rr = 0;

            AddGridPair(rGrid,
                CreateLabeledPanel("Room Display Name:", out _txtRoomDisplayName),
                CreateLabeledPanel("Room Email Alias (before @):", out _txtRoomAlias),
                ref rr);
            _txtRoomDisplayName.Text = "USB Teams Room 01";
            _txtRoomAlias.Text = "mtr-usbroom-01";
            _txtRoomAlias.TextChanged += OnRoomAccountFieldsChanged;

            _cmbTenantDomains = CreateStretchCombo(ComboBoxStyle.DropDown);
            _cmbTenantDomains.Items.Add("yourdomain.onmicrosoft.com");
            _cmbTenantDomains.Text = "yourdomain.onmicrosoft.com";
            _cmbTenantDomains.TextChanged += OnRoomAccountFieldsChanged;

            AddGridPair(rGrid,
                WrapWithCaption("Microsoft 365 Tenant Domain:", _cmbTenantDomains),
                CreateLabeledPanel("Usage Location (2-Letter Country):", out _txtUsageLocation),
                ref rr);
            _txtUsageLocation.Text = "US";

            var pwdPanel = CreateLabeledPanel("Room Resource Account Password:", out _txtRoomPassword);
            _txtRoomPassword.UseSystemPasswordChar = true;
            _txtRoomPassword.Text = "P@ssw0rdMTR!2026";
            _txtRoomPassword.TextChanged += OnRoomAccountFieldsChanged;

            _chkShowRoomPwd = new CheckBox { Text = "Show Password", ForeColor = TextMuted, UseMnemonic = false, AutoSize = true, Padding = UiScale.Pad(4, 22, 0, 0) };
            _chkShowRoomPwd.CheckedChanged += (s, e) => _txtRoomPassword.UseSystemPasswordChar = !_chkShowRoomPwd.Checked;
            AddGridPair(rGrid, pwdPanel, _chkShowRoomPwd, ref rr);

            _cmbLicenseSkus = CreateStretchCombo(ComboBoxStyle.DropDownList);
            _cmbLicenseSkus.Items.Add("(Sign in on the left to load Tenant Teams Rooms Pro / Basic SKUs)");
            _cmbLicenseSkus.SelectedIndex = 0;
            AddGridSpanControl(rGrid, WrapWithCaption("Teams Rooms License SKU to Assign:", _cmbLicenseSkus), ref rr);

            var provBtnRow = CreateActionToolbar();
            var btnProvRoom = CreateFluentBtn("1-Click Create & License Room", ButtonTone.Success, 212, 33);
            btnProvRoom.Click += async (s, e) => await ProvisionM365RoomClickedAsync();

            var btnTestRoom = CreateFluentBtn("Test MFA & License", ButtonTone.Cyan, 146, 33);
            btnTestRoom.Click += async (s, e) => { SelectPage(4); await RunM365RoomPreflightClickedAsync(); };

            var btnExportExo = CreateFluentBtn("Export Exchange AutoAccept PS1", ButtonTone.Surface, 208, 33);
            btnExportExo.Click += (s, e) => ExportExchangeOnboardingScriptInteractive();

            provBtnRow.Controls.AddRange(new Control[] { btnProvRoom, btnTestRoom, btnExportExo });
            AddGridSpanControl(rGrid, provBtnRow, ref rr);

            var zeroTouchPanel = new BufferedPanel { Dock = DockStyle.Top, Height = S(74), BackColor = Color.FromArgb(16, 33, 44), Margin = UiScale.Pad(2, 4, 2, 2), Padding = UiScale.Pad(10, 6, 10, 6) };
            zeroTouchPanel.Paint += (s, e) => { using (var pen = new Pen(AccentCyan, 1)) e.Graphics.DrawRectangle(pen, 0, 0, zeroTouchPanel.Width - 1, zeroTouchPanel.Height - 1); };
            _tglEnableZeroTouchSignIn = new FluentToggle
            {
                Dock = DockStyle.Fill,
                Text = "Inject Room Credentials into USB Zero-Touch SkypeSettings.xml",
                Subtitle = "Auto-signs the USB-booted Teams Room into Microsoft 365 on first boot.",
                ActiveColor = AccentCyan,
                Checked = _config.EnableZeroTouchM365SignIn
            };
            _tglEnableZeroTouchSignIn.CheckedChanged += OnAnySettingChanged;
            zeroTouchPanel.Controls.Add(_tglEnableZeroTouchSignIn);
            AddGridSpanControl(rGrid, zeroTouchPanel, ref rr);

            rightCard.Controls.Add(rGrid);
            split.Controls.Add(_cardM365Login, 0, 0);
            split.Controls.Add(rightCard, 1, 0);
            page.Controls.Add(split);
            return page;
        }

        // =========================================================================
        // STAGE 4: BUILD BOOTABLE MTR USB KEY (TARGET PICKER + OPTIONS + 1-CLICK)
        // =========================================================================

        private Panel BuildPage4UsbBuilder()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };
            var split = CreateTwoColumnSplit(56f, 44f);

            var leftCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, S(6), 0),
                Title = "Target USB Drive, Boot Mode & Windows 11 Media",
                Subtitle = "System & Internal Disks Automatically Blocked by Safety Guard",
                AccentColor = AccentCyan,
                BadgeText = "USB TARGET",
                BadgeColor = AccentCyan
            };

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = UiScale.Pad(2, 0, 6, 4) };
            var lGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = UiScale.Pad(0, 0, 4, 8) };
            lGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            lGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            int lr = 0;

            var usbBar = CreateActionToolbar();
            var btnScanUsb = CreateFluentBtn("Rescan USB Drives", ButtonTone.Cyan, 140, 28, "Scan physical USB bus for inserted USB keys");
            btnScanUsb.Click += async (s, e) => await RefreshUsbDisksAsync();

            var btnEjectUsb = CreateFluentBtn("Safe Eject", ButtonTone.Surface, 94, 28, "Flush buffers and safely eject selected USB key");
            btnEjectUsb.Click += (s, e) => SafeEjectSelectedUsbFromGrid(_gridUsbTargets);

            _chkShowVirtualTestUsbs = new CheckBox
            {
                Text = "Lab Mode: Include Virtual Test USB (.vhdx)",
                ForeColor = AccentAmber,
                UseMnemonic = false,
                AutoSize = true,
                Padding = UiScale.Pad(8, 6, 0, 0)
            };
            _chkShowVirtualTestUsbs.CheckedChanged += async (s, e) =>
            {
                _config.AllowVirtualTestDisks = _chkShowVirtualTestUsbs.Checked;
                await RefreshUsbDisksAsync();
            };

            usbBar.Controls.AddRange(new Control[] { btnScanUsb, btnEjectUsb, _chkShowVirtualTestUsbs });
            AddGridSpanControl(lGrid, usbBar, ref lr);

            _gridUsbTargets = CreateDarkGrid();
            _gridUsbTargets.Dock = DockStyle.Top;
            _gridUsbTargets.Height = S(124);
            _gridUsbTargets.Columns.Add("Disk", "Disk #");
            _gridUsbTargets.Columns.Add("Model", "USB Drive Model");
            _gridUsbTargets.Columns.Add("Bus", "Bus");
            _gridUsbTargets.Columns.Add("Size", "Capacity");
            _gridUsbTargets.Columns.Add("Vols", "Letters / Labels");
            _gridUsbTargets.Columns.Add("Role", "Detected MTR");
            _gridUsbTargets.Columns[0].Width = S(58);
            _gridUsbTargets.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridUsbTargets.Columns[2].Width = S(78);
            _gridUsbTargets.Columns[3].Width = S(76);
            _gridUsbTargets.Columns[4].Width = S(116);
            _gridUsbTargets.Columns[5].Width = S(114);
            _gridUsbTargets.SelectionChanged += (s, e) =>
            {
                var sel = GetSelectedUsbFromGrid(_gridUsbTargets);
                if (sel != null)
                {
                    _config.TargetUsbDiskNumber = sel.DiskNumber;
                    RefreshBuildPreflightSummary();
                }
            };
            AddGridSpanControl(lGrid, _gridUsbTargets, ref lr);

            _cmbBuildMode = CreateStretchCombo(ComboBoxStyle.DropDownList);
            _cmbBuildMode.Items.Add("Direct Bootable MTR OS on USB (Live Portable Windows-To-Go — Boots From USB!)");
            _cmbBuildMode.Items.Add("Bootable Unattended MTR Installer USB (Official CreateSrsMedia — Wipes Target PC Disk 0)");
            _cmbBuildMode.Items.Add("Bootable Unattended MTR ISO Only (For Ventoy / Rufus / Archival)");
            _cmbBuildMode.SelectedIndex = 0;
            _cmbBuildMode.SelectedIndexChanged += OnBuildModeChanged;
            AddGridSpanControl(lGrid, WrapWithCaption("USB Deployment Mode:", _cmbBuildMode), ref lr);

            _cmbInstallerLayout = CreateStretchCombo(ComboBoxStyle.DropDownList);
            _cmbInstallerLayout.Items.Add("Single FAT32 (<=32GB) + 2047MB Split .swm (Official CreateSrsMedia)");
            _cmbInstallerLayout.Items.Add("Dual-Partition GPT (1GB FAT32 Boot + NTFS Full WIM — Fast)");
            _cmbInstallerLayout.SelectedIndex = 0;
            _cmbInstallerLayout.SelectedIndexChanged += OnAnySettingChanged;

            _cmbSysprepPolicy = CreateStretchCombo(ComboBoxStyle.DropDownList);
            _cmbSysprepPolicy.Items.Add("OOBE + Reboot (Recommended for Live USB — Keeps USB3 Drivers)");
            _cmbSysprepPolicy.Items.Add("Generalize + OOBE + Reboot (Official Single-Unit Live MTR)");
            _cmbSysprepPolicy.Items.Add("Generalize + OOBE + Shutdown (OEM Reference Image Capture)");
            _cmbSysprepPolicy.SelectedIndex = 0;
            _cmbSysprepPolicy.SelectedIndexChanged += OnAnySettingChanged;

            AddGridPair(lGrid,
                WrapWithCaption("Installer USB Partition Layout:", _cmbInstallerLayout),
                WrapWithCaption("First-Boot Sysprep Policy:", _cmbSysprepPolicy),
                ref lr);

            AddGridPair(lGrid,
                CreateLabeledPanel("MTR Windows Hostname (<=15 chars):", out _txtHostname),
                CreateLabeledPanel("Optional Windows Product Key (Blank = OA3 / Eval):", out _txtProductKey),
                ref lr);
            _txtHostname.TextChanged += OnAnySettingChanged;
            _txtProductKey.TextChanged += OnAnySettingChanged;

            var isoPickerRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(48), ColumnCount = 3, Margin = new Padding(0) };
            isoPickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            isoPickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            isoPickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var isoField = CreateLabeledPanel("Windows 11 Enterprise x64 ISO Path:", out _txtIsoPath);
            _txtIsoPath.TextChanged += OnAnySettingChanged;

            var btnBrowseIso = CreateFluentBtn("Browse...", ButtonTone.Surface, 82, 27);
            btnBrowseIso.Margin = UiScale.Pad(4, 19, 4, 0);
            btnBrowseIso.Click += async (s, e) =>
            {
                using (var ofd = new OpenFileDialog { Filter = "ISO Images (*.iso)|*.iso|All Files (*.*)|*.*", Title = "Select Windows 11 Enterprise x64 ISO" })
                {
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtIsoPath.Text = ofd.FileName;
                        await InspectSelectedIsoAsync(ofd.FileName);
                    }
                }
            };

            var btnInspectIso = CreateFluentBtn("Inspect WIM", ButtonTone.Primary, 98, 27);
            btnInspectIso.Margin = UiScale.Pad(0, 19, 2, 0);
            btnInspectIso.Click += async (s, e) => await InspectSelectedIsoAsync(_txtIsoPath.Text);

            isoPickerRow.Controls.Add(isoField, 0, 0);
            isoPickerRow.Controls.Add(btnBrowseIso, 1, 0);
            isoPickerRow.Controls.Add(btnInspectIso, 2, 0);
            AddGridSpanControl(lGrid, isoPickerRow, ref lr);

            _cmbWimEdition = CreateStretchCombo(ComboBoxStyle.DropDownList);
            _cmbWimEdition.Items.Add("[Index 1] Windows 11 Enterprise (Click 'Inspect WIM' to verify)");
            _cmbWimEdition.SelectedIndex = 0;
            _cmbWimEdition.SelectedIndexChanged += OnAnySettingChanged;
            AddGridSpanControl(lGrid, WrapWithCaption("Windows WIM/ESD Image Edition:", _cmbWimEdition), ref lr);

            var outDirRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(48), ColumnCount = 2, Margin = new Padding(0) };
            outDirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            outDirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var outDirField = CreateLabeledPanel("Scratch / ISO Output Folder (NTFS drive with 12+ GB free):", out _txtOutputDir);
            _txtOutputDir.TextChanged += OnAnySettingChanged;
            var btnBrowseOut = CreateFluentBtn("Browse...", ButtonTone.Surface, 84, 27);
            btnBrowseOut.Margin = UiScale.Pad(4, 19, 2, 0);
            btnBrowseOut.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog { SelectedPath = _txtOutputDir.Text })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK) _txtOutputDir.Text = fbd.SelectedPath;
                }
            };
            outDirRow.Controls.Add(outDirField, 0, 0);
            outDirRow.Controls.Add(btnBrowseOut, 1, 0);
            AddGridSpanControl(lGrid, outDirRow, ref lr);

            scroll.Controls.Add(lGrid);
            leftCard.Controls.Add(scroll);

            // RIGHT CARD: Hardening Toggles, Pre-Flight & 1-Click Flash CTA
            var rightCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(S(6), 0, 0, 0),
                Title = "USB Boot Hardening, Pre-Flight & 1-Click Builder",
                Subtitle = "Host-Safe BCDBoot (/nofirmwaresync) + Forensics",
                AccentColor = AccentGreen,
                BadgeText = "READY",
                BadgeColor = AccentGreen
            };

            var topToggles = new Panel { Dock = DockStyle.Top, Height = S(196), Padding = new Padding(0, 0, 0, S(4)) };
            _tglSanProtect = CreateSleekToggle("Protect Host Internal Drives (SAN Policy 4 — Offline Internal Disks)", true, AccentCyan);
            _tglPortablePostSysprep = CreateSleekToggle("Enable PortableOperatingSystem + BootDriverFlags=0x14 Post-Sysprep", true, AccentCyan);
            _tglBypassHwCheck = CreateSleekToggle("Bypass Win11 TPM/SecureBoot/RAM Checks in WinPE (Lab PCs Only)", false, AccentAmber);
            _tglLegacyBios = CreateSleekToggle("Legacy BIOS MBR Partitioning in Installer Mode (Default OFF = UEFI GPT)", false, TeamsIndigo);
            _tglOemChannel = CreateSleekToggle("Use OEM IoT Channel EI.cfg (Default OFF = Enterprise Volume/Eval)", false, TeamsIndigo);
            _tglPostBuildVerify = CreateSleekToggle("Run Deep Forensics Verification & HTML Scorecard After Flashing", true, AccentGreen);
            _tglSafeEject = CreateSleekToggle("Safely Flush & Eject USB Key Automatically When Complete", false, AccentGreen);

            topToggles.Controls.Add(_tglSafeEject);
            topToggles.Controls.Add(_tglPostBuildVerify);
            topToggles.Controls.Add(_tglOemChannel);
            topToggles.Controls.Add(_tglLegacyBios);
            topToggles.Controls.Add(_tglBypassHwCheck);
            topToggles.Controls.Add(_tglPortablePostSysprep);
            topToggles.Controls.Add(_tglSanProtect);

            var buildCtaPanel = new Panel { Dock = DockStyle.Bottom, Height = S(84), Padding = UiScale.Pad(0, 6, 0, 0) };
            _btnStartBuild = CreateFluentBtn("CREATE & VERIFY BOOTABLE MTR USB KEY", ButtonTone.Primary, 320, 40);
            _btnStartBuild.Dock = DockStyle.Top;
            _btnStartBuild.Font = new Font("Segoe UI Semibold", 10.2f, FontStyle.Bold);
            _btnStartBuild.Click += async (s, e) => await StartUsbBuildClickedAsync();

            var subBtnRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Padding = UiScale.Pad(0, 4, 0, 0) };
            var btnOpenOutDir = CreateFluentBtn("Open Scratch / Output", ButtonTone.Surface, 156, 28);
            btnOpenOutDir.Margin = new Padding(0, 0, S(8), 0);
            btnOpenOutDir.Click += (s, e) =>
            {
                string dir = _txtOutputDir.Text.Trim();
                if (!Directory.Exists(dir)) { try { Directory.CreateDirectory(dir); } catch { } }
                OpenExplorerPath(dir);
            };
            var btnCreateVirtQuick = CreateFluentBtn("Create Virtual Test USB...", ButtonTone.Surface, 174, 28, "Create a safe 72 GB virtual .vhdx test USB disk to dry-run the entire USB imaging pipeline");
            btnCreateVirtQuick.Margin = new Padding(0);
            btnCreateVirtQuick.Click += async (s, e) => await CreateVirtualTestUsbClickedAsync();

            subBtnRow.Controls.AddRange(new Control[] { btnOpenOutDir, btnCreateVirtQuick });
            buildCtaPanel.Controls.Add(subBtnRow);
            buildCtaPanel.Controls.Add(_btnStartBuild);

            var rightMiddle = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = UiScale.Pad(0, 0, 2, 4) };

            _txtBuildPreflightSummary = new TextBox
            {
                Dock = DockStyle.Fill,
                MinimumSize = new Size(0, S(116)),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(10, 15, 28),
                ForeColor = Color.FromArgb(226, 232, 240),
                BorderStyle = BorderStyle.FixedSingle,
                Font = FontMono
            };

            rightMiddle.Controls.Add(_txtBuildPreflightSummary);
            rightMiddle.Controls.Add(topToggles);

            rightCard.Controls.Add(rightMiddle);
            rightCard.Controls.Add(buildCtaPanel);

            split.Controls.Add(leftCard, 0, 0);
            split.Controls.Add(rightCard, 1, 0);
            page.Controls.Add(split);
            return page;
        }

        // =========================================================================
        // STAGE 5: VERIFICATION & FORENSICS LAB
        // =========================================================================

        private Panel BuildPage5VerificationLab()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };

            _cardTestResults = new FluentCard
            {
                Dock = DockStyle.Fill,
                Title = "Verification Lab — Kit Signatures, M365 MFA & USB Boot Forensics",
                Subtitle = "Validate Authenticode certs, XML/AST syntax, EFI/BCD bootloaders & Rigel 5.7.112.0",
                AccentColor = AccentGreen,
                BadgeText = "TEST LAB",
                BadgeColor = AccentGreen
            };

            var topToolbar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 0, S(8)) };
            topToolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            topToolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            topToolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var btnBar = CreateActionToolbar();

            var btnFullAudit = CreateFluentBtn("1. System & Kit Audit", ButtonTone.Success, 184, 34);
            btnFullAudit.Click += async (s, e) => await RunFullSelfTestClickedAsync();

            var btnM365Audit = CreateFluentBtn("2. Test M365 Sign-In & MFA", ButtonTone.Cyan, 200, 34);
            btnM365Audit.Click += async (s, e) => await RunM365RoomPreflightClickedAsync();

            var btnVerifyUsb = CreateFluentBtn("3. Verify Selected USB Key", ButtonTone.Primary, 198, 34, "Inspect EFI bootx64.efi + BCD, OS/SWM image, AutoUnattend, Rigel 5.7.112.0 & PowerShell hooks on target USB");
            btnVerifyUsb.Click += async (s, e) => await RunUsbForensicsClickedAsync();

            var btnVerifyIso = CreateFluentBtn("Verify ISO...", ButtonTone.Surface, 108, 34);
            btnVerifyIso.Click += async (s, e) => await RunIsoForensicsInteractiveAsync();

            _btnOpenHtmlReport = CreateFluentBtn("Open HTML Scorecard", ButtonTone.Surface, 162, 34);
            _btnOpenHtmlReport.Enabled = false;
            _btnOpenHtmlReport.Click += (s, e) =>
            {
                if (_lastVerificationReport != null && File.Exists(_lastVerificationReport.ExportedHtmlPath))
                    OpenUrlSafe(_lastVerificationReport.ExportedHtmlPath);
            };

            btnBar.Controls.AddRange(new Control[] { btnFullAudit, btnM365Audit, btnVerifyUsb, btnVerifyIso, _btnOpenHtmlReport });

            var scoreRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(44), ColumnCount = 4, BackColor = BgInput, Margin = UiScale.Pad(0, 2, 0, 6) };
            for (int i = 0; i < 4; i++) scoreRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            scoreRow.Controls.Add(CreateMiniMetricBox("OVERALL SCORE", "—", AccentCyan, out _lblVerifyScoreVal), 0, 0);
            scoreRow.Controls.Add(CreateMiniMetricBox("PASSED CHECKS", "0", AccentGreen, out _lblVerifyPassVal), 1, 0);
            scoreRow.Controls.Add(CreateMiniMetricBox("WARNINGS", "0", AccentAmber, out _lblVerifyWarnVal), 2, 0);
            scoreRow.Controls.Add(CreateMiniMetricBox("FAILURES", "0", AccentRed, out _lblVerifyFailVal), 3, 0);

            topToolbar.Controls.Add(btnBar, 0, 0);
            topToolbar.Controls.Add(scoreRow, 0, 1);

            _txtAssertionInspector = new TextBox
            {
                Dock = DockStyle.Bottom,
                Height = S(80),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(10, 15, 28),
                ForeColor = Color.FromArgb(203, 213, 225),
                BorderStyle = BorderStyle.FixedSingle,
                Font = FontMono,
                Text = "Select any assertion row above after running an audit to inspect measured telemetry and remediation."
            };

            _gridTestAssertions = CreateDarkGrid();
            _gridTestAssertions.Columns.Add("Id", "Check ID");
            _gridTestAssertions.Columns.Add("Stage", "Stage");
            _gridTestAssertions.Columns.Add("Title", "Assertion / Verification Check");
            _gridTestAssertions.Columns.Add("Status", "Result");
            _gridTestAssertions.Columns.Add("Detail", "Measured Result");
            _gridTestAssertions.Columns.Add("Fix", "Remediation / Notes");
            _gridTestAssertions.Columns[0].Width = S(96);
            _gridTestAssertions.Columns[1].Width = S(136);
            _gridTestAssertions.Columns[2].Width = S(276);
            _gridTestAssertions.Columns[3].Width = S(84);
            _gridTestAssertions.Columns[4].Width = S(300);
            _gridTestAssertions.Columns[5].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _gridTestAssertions.SelectionChanged += (s, e) =>
            {
                if (_gridTestAssertions.SelectedRows.Count > 0)
                {
                    var item = _gridTestAssertions.SelectedRows[0].Tag as TestAssertionItem;
                    if (item != null)
                        _txtAssertionInspector.Text = String.Format("[{0}] {1} — {2}\r\nMeasured : {3}\r\nGuidance : {4}",
                            item.Id, item.Title, item.Status.ToString().ToUpperInvariant(), item.MeasuredDetail, item.Remediation);
                }
            };

            _cardTestResults.Controls.Add(_gridTestAssertions);
            _cardTestResults.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = S(8), BackColor = Color.Transparent });
            _cardTestResults.Controls.Add(_txtAssertionInspector);
            _cardTestResults.Controls.Add(topToolbar);
            page.Controls.Add(_cardTestResults);
            return page;
        }

        private Panel CreateMiniMetricBox(string label, string initial, Color col, out Label valLbl)
        {
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = UiScale.Pad(10, 8, 10, 4), BackColor = BgInput };
            flow.Controls.Add(new Label { Text = label + ":", Font = FontKpiLabel, ForeColor = TextMuted, UseMnemonic = false, AutoSize = true, Margin = UiScale.Pad(0, 5, 6, 0) });
            valLbl = new Label { Text = initial, Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold), ForeColor = col, UseMnemonic = false, AutoSize = true, Margin = new Padding(0) };
            flow.Controls.Add(valLbl);
            return flow;
        }

        // =========================================================================
        // STAGE 6: USB KEY MANAGEMENT, HOT-UPDATE, DRIVER INJECT & BOOT GUIDE
        // =========================================================================

        private Panel BuildPage6UsbFleetAndBoot()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };
            var card = new FluentCard
            {
                Dock = DockStyle.Fill,
                Title = "USB Key Post-Flash Manager & Physical Boot Deck",
                Subtitle = "Hot-Update SkypeSettings.xml, Inject Drivers, Pull Boot Logs & Safe Eject",
                AccentColor = AccentCyan,
                BadgeText = "USB FLEET",
                BadgeColor = AccentCyan
            };

            var toolbar = CreateActionToolbar();

            var btnRefresh = CreateFluentBtn("Refresh USBs", ButtonTone.Cyan, 118, 32);
            btnRefresh.Click += async (s, e) => await RefreshUsbDisksAsync();

            var btnHotXml = CreateFluentBtn("Hot-Update SkypeSettings.xml", ButtonTone.Primary, 206, 32, "Push updated Room UPN/Password & settings directly onto selected MTR USB key in 1 second without re-flashing!");
            btnHotXml.Click += (s, e) => HotUpdateSkypeSettingsClicked();

            var btnHotDrv = CreateFluentBtn("Inject Extra Drivers...", ButtonTone.Success, 160, 32, "Inject additional .inf NIC/Audio/Chipset drivers into selected MTR USB key");
            btnHotDrv.Click += async (s, e) => await HotInjectDriversClickedAsync();

            var btnPullLogs = CreateFluentBtn("Pull Boot Logs", ButtonTone.Surface, 120, 32, "Collect OEMImaging.log, OEMFirstRun.log & Sysprep logs off a Live MTR USB key after booting on target PC");
            btnPullLogs.Click += (s, e) => PullBootLogsClicked();

            var btnVerifySel = CreateFluentBtn("Verify USB Forensics", ButtonTone.Surface, 148, 32);
            btnVerifySel.Click += async (s, e) => { SelectPage(4); await RunUsbForensicsClickedAsync(); };

            var btnCreateVirt = CreateFluentBtn("Create Virtual Test USB", ButtonTone.Warning, 168, 32, "Create & attach a 72 GB virtual .vhdx test USB disk for zero-hardware dry-run testing");
            btnCreateVirt.Click += async (s, e) => await CreateVirtualTestUsbClickedAsync();

            var btnEject = CreateFluentBtn("Safe Eject / Detach", ButtonTone.Danger, 144, 32);
            btnEject.Click += (s, e) => SafeEjectSelectedUsbFromGrid(_gridUsbFleet);

            toolbar.Controls.AddRange(new Control[] { btnRefresh, btnHotXml, btnHotDrv, btnPullLogs, btnVerifySel, btnCreateVirt, btnEject });

            var bootGuide = new BufferedPanel { Dock = DockStyle.Bottom, Height = S(112), BackColor = BgInput, Padding = UiScale.Pad(12, 8, 12, 8) };
            bootGuide.Paint += (s, e) => { using (var pen = new Pen(BorderSubtle, 1)) e.Graphics.DrawRectangle(pen, 0, 0, bootGuide.Width - 1, bootGuide.Height - 1); };
            bootGuide.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(203, 213, 225),
                Text = "PHYSICAL HARDWARE USB BOOT TIMELINE (~6-10 MINUTES HANDS-FREE):\r\n"
                     + "  • MODE 1 (Direct Bootable MTR OS on USB): Plug USB key into a USB 3.0+ port on any x64 UEFI PC/NUC -> Press F12 / F8 / F10 / Del for UEFI Boot Menu -> Select your USB drive.\r\n"
                     + "    1) Audit Boot: Auto-logs into 'Admin' -> FinalSetup.ps1 + OEMImaging.ps1 install MTR 5.7.112.0 & Pro Agent -> Sysprep /oobe /reboot (internal PC SSD stays untouched via SAN Policy 4!).\r\n"
                     + "    2) Live MTR Boot: Reboots from USB into passwordless 'Skype' kiosk shell -> OEMFirstRun.ps1 injects SkypeSettings.xml & locks USB BootDriverFlags -> Teams Rooms launches full-screen!\r\n"
                     + "  • MODE 2 (Bootable Unattended MTR Installer USB): Boot certified MTR compute unit from USB -> WinPE wipes internal Disk 0, installs Windows 11 + OEM Drivers + MTR 5.7.112.0 automatically!"
            });

            _gridUsbFleet = CreateDarkGrid();
            _gridUsbFleet.Columns.Add("Disk", "Disk #");
            _gridUsbFleet.Columns.Add("Model", "USB Key / Drive Model");
            _gridUsbFleet.Columns.Add("Bus", "Bus Type");
            _gridUsbFleet.Columns.Add("PartStyle", "Partition");
            _gridUsbFleet.Columns.Add("Size", "Capacity");
            _gridUsbFleet.Columns.Add("Vols", "Drive Letters");
            _gridUsbFleet.Columns.Add("Labels", "Volume Labels");
            _gridUsbFleet.Columns.Add("Role", "Detected MTR Image Role");
            _gridUsbFleet.Columns[0].Width = S(64);
            _gridUsbFleet.Columns[1].Width = S(230);
            _gridUsbFleet.Columns[2].Width = S(116);
            _gridUsbFleet.Columns[3].Width = S(78);
            _gridUsbFleet.Columns[4].Width = S(84);
            _gridUsbFleet.Columns[5].Width = S(98);
            _gridUsbFleet.Columns[6].Width = S(136);
            _gridUsbFleet.Columns[7].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            card.Controls.Add(_gridUsbFleet);
            card.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = S(8), BackColor = Color.Transparent });
            card.Controls.Add(bootGuide);
            card.Controls.Add(toolbar);
            page.Controls.Add(card);
            return page;
        }

        // =========================================================================
        // STAGE 7: CLOUD PORTALS & LIVE ONE-TOUCH JOIN TEST MEETING
        // =========================================================================

        private Panel BuildPage7PortalsAndLiveTest()
        {
            var page = new BufferedPanel { BackColor = BgCanvas };
            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 56f));
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, 44f));

            var portalsCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, S(6)),
                Title = "Manage Your USB-Provisioned Teams Room in Microsoft 365 Cloud Portals",
                Subtitle = "Live health, peripherals, updates & Entra device attestation",
                AccentColor = TeamsIndigo,
                BadgeText = "CLOUD MGMT",
                BadgeColor = TeamsIndigoLight
            };

            var portalsGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            portalsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            portalsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            portalsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            portalsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            portalsGrid.Controls.Add(BuildPortalTile("Teams Admin Center — Teams Rooms on Windows",
                "Monitor room health, peripherals, MTR app version & remotely restart or update settings.",
                "https://admin.teams.microsoft.com/devices/teamsrooms", "admin.teams.microsoft.com/devices/teamsrooms", TeamsIndigo), 0, 0);
            portalsGrid.Controls.Add(BuildPortalTile("Teams Rooms Pro Management Portal",
                "AI-driven room signals, update rings & incident tickets powered by ManagedRoomsInstaller.msi.",
                "https://portal.rooms.microsoft.com", "portal.rooms.microsoft.com", AccentCyan), 1, 0);
            portalsGrid.Controls.Add(BuildPortalTile("Microsoft Intune & Entra ID Devices",
                "Verify Entra ID join, compliance policies & sign-in diagnostics for your booted MTR unit.",
                "https://intune.microsoft.com/#view/Microsoft_Intune_DeviceSettings/DevicesWindowsMenu/~/windowsDevices", "intune.microsoft.com -> Windows Devices", AccentGreen), 0, 1);
            portalsGrid.Controls.Add(BuildPortalTile("Microsoft 365 Admin — Resource Accounts & Licensing",
                "Manage Room Mailboxes, delegates, and Teams Rooms Basic / Pro licenses.",
                "https://admin.microsoft.com/#/ResourceAccounts", "admin.microsoft.com/#/ResourceAccounts", AccentAmber), 1, 1);
            portalsCard.Controls.Add(portalsGrid);

            var testCard = new FluentCard
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, S(6), 0, 0),
                Title = "Live End-to-End One-Touch Join Meeting Test",
                Subtitle = "Schedule an instant Teams Online Meeting inviting your USB-booted room",
                AccentColor = AccentGreen,
                BadgeText = "LIVE CALL",
                BadgeColor = AccentGreen
            };

            var testGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true };
            testGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
            testGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
            int tr = 0;

            AddGridPair(testGrid,
                CreateLabeledPanel("Target Teams Room Email / UPN:", out _txtTestMeetingRoomUpn),
                CreateLabeledPanel("Test Meeting Subject:", out _txtTestMeetingSubject),
                ref tr);
            _txtTestMeetingSubject.Text = "USB Booted Microsoft Teams Room — Live Verification Call";

            var callBtnRow = CreateActionToolbar();
            var btnSendInvite = CreateFluentBtn("Send Live Teams Meeting Invite", ButtonTone.Primary, 232, 34);
            btnSendInvite.Click += async (s, e) => await SendLiveTestMeetingClickedAsync();

            _btnJoinHostTestMeeting = CreateFluentBtn("Join Meeting From Host Browser", ButtonTone.Success, 228, 34);
            _btnJoinHostTestMeeting.Enabled = false;
            _btnJoinHostTestMeeting.Click += (s, e) => { if (!String.IsNullOrEmpty(_lastMeetingJoinUrl)) OpenUrlSafe(_lastMeetingJoinUrl); };

            callBtnRow.Controls.AddRange(new Control[] { btnSendInvite, _btnJoinHostTestMeeting });
            AddGridSpanControl(testGrid, callBtnRow, ref tr);

            AddGridSpanControl(testGrid, new Label
            {
                Dock = DockStyle.Top,
                Height = S(38),
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = TextMuted,
                Text = "Within ~15 seconds of sending, Exchange AutoAccept accepts the invite and lights up the purple 'Join' button on your USB-booted Teams Room console!"
            }, ref tr);

            testCard.Controls.Add(testGrid);
            rows.Controls.Add(portalsCard, 0, 0);
            rows.Controls.Add(testCard, 0, 1);
            page.Controls.Add(rows);
            return page;
        }

        private Control BuildPortalTile(string title, string desc, string url, string urlShort, Color accent)
        {
            var tile = new PortalLaunchTile { Dock = DockStyle.Fill, Margin = UiScale.Pad(4, 3, 4, 3), Title = title, Description = desc, UrlLabel = urlShort, AccentColor = accent, ActionBadge = "Open  ↗" };
            tile.Click += (s, e) => OpenUrlSafe(url);
            if (_toolTip != null) _toolTip.SetToolTip(tile, "Click to open " + url);
            return tile;
        }

        // =========================================================================
        // DATA BINDING & CONFIGURATION SYNC
        // =========================================================================

        private void ReloadDriverPackCombo()
        {
            _driverPacks = PrerequisiteAndHostEngine.GetOfficialDriverPackCatalog();
            string prevId = _config != null ? _config.SelectedDriverPackId : "none";
            _cmbDriverPack.Items.Clear();
            int selIdx = 0;
            for (int i = 0; i < _driverPacks.Count; i++)
            {
                _cmbDriverPack.Items.Add(_driverPacks[i]);
                if (_driverPacks[i].Id.Equals(prevId, StringComparison.OrdinalIgnoreCase))
                    selIdx = i;
            }
            if (_cmbDriverPack.Items.Count > 0) _cmbDriverPack.SelectedIndex = selIdx;
        }

        private void BindConfigToControls()
        {
            _suppressUiEvents = true;
            try
            {
                if (_cmbOemPreset.Items.Count > 0) _cmbOemPreset.SelectedIndex = 0;
                _txtOemManufacturer.Text = _config.OemManufacturer;
                _txtOemModel.Text = _config.OemModel;
                _txtCustomDriversDir.Text = _config.CustomDriverFolderPath;
                _txtAdminPassword.Text = _config.LocalAdminPassword;
                _txtProMgmtKey.Text = _config.ProManagementEnrollmentKey;
                _txtVirtualCamName.Text = _config.VirtualCameraName;

                for (int i = 0; i < _cmbDriverPack.Items.Count; i++)
                {
                    var dp = _cmbDriverPack.Items[i] as OemDriverPackEntry;
                    if (dp != null && dp.Id.Equals(_config.SelectedDriverPackId, StringComparison.OrdinalIgnoreCase))
                    {
                        _cmbDriverPack.SelectedIndex = i;
                        break;
                    }
                }

                _tglProMgmtAgent.Checked = _config.InjectProManagementAgent;
                _tglOfflineLockdown.Checked = _config.EnableLockdownFeaturesOffline;
                _tglVbCable.Checked = _config.InjectVirtualAudioVbCable;
                _tglVirtualCam.Checked = _config.InjectVirtualCamera;
                _tglDualScreen.Checked = _config.DualScreenMode;
                _tglAutoScreenShare.Checked = _config.AutoScreenShare;
                _tglHideMeetingNames.Checked = _config.HideMeetingNames;
                _tglDisableBtBeacon.Checked = _config.DisableBluetoothBeaconing;
                _tglThirdPartyMeetings.Checked = _config.EnableThirdPartyMeetingsZoomWebex;

                if (!String.IsNullOrWhiteSpace(_config.RoomResourceUpn) && _config.RoomResourceUpn.Contains("@"))
                {
                    int at = _config.RoomResourceUpn.IndexOf('@');
                    _txtRoomAlias.Text = _config.RoomResourceUpn.Substring(0, at);
                    _cmbTenantDomains.Text = _config.RoomResourceUpn.Substring(at + 1);
                    _txtTestMeetingRoomUpn.Text = _config.RoomResourceUpn;
                }
                if (!String.IsNullOrEmpty(_config.RoomResourcePassword))
                    _txtRoomPassword.Text = _config.RoomResourcePassword;
                _tglEnableZeroTouchSignIn.Checked = _config.EnableZeroTouchM365SignIn;

                _chkShowVirtualTestUsbs.Checked = _config.AllowVirtualTestDisks;
                _cmbBuildMode.SelectedIndex = Math.Max(0, Math.Min(2, (int)_config.BuildMode));
                _cmbInstallerLayout.SelectedIndex = Math.Max(0, Math.Min(1, (int)_config.InstallerLayout));
                _cmbSysprepPolicy.SelectedIndex = Math.Max(0, Math.Min(2, (int)_config.SysprepPolicy));
                _txtHostname.Text = _config.ComputerHostname;
                _txtProductKey.Text = _config.OptionalProductKey;
                _txtIsoPath.Text = _config.WindowsIsoPath;
                _txtOutputDir.Text = _config.OutputDirectory;

                _tglSanProtect.Checked = _config.ProtectHostInternalDisksSanPolicy;
                _tglPortablePostSysprep.Checked = _config.EnablePortableOsPostSysprep;
                _tglBypassHwCheck.Checked = _config.BypassWin11HardwareChecks;
                _tglLegacyBios.Checked = _config.UseLegacyBiosPartitioning;
                _tglOemChannel.Checked = _config.IsOemLicensingChannel;
                _tglPostBuildVerify.Checked = _config.RunPostBuildVerification;
                _tglSafeEject.Checked = _config.SafeEjectAfterBuild;
            }
            finally
            {
                _suppressUiEvents = false;
            }

            UpdateModeControlStates();
            RefreshSkypeXmlPreview();
            RefreshBuildPreflightSummary();
        }

        private void SyncControlsToConfig()
        {
            _config.OemManufacturer = _txtOemManufacturer.Text.Trim();
            _config.OemModel = _txtOemModel.Text.Trim();
            var dp = _cmbDriverPack.SelectedItem as OemDriverPackEntry;
            if (dp != null) _config.SelectedDriverPackId = dp.Id;
            _config.CustomDriverFolderPath = _txtCustomDriversDir.Text.Trim();
            _config.LocalAdminPassword = String.IsNullOrEmpty(_txtAdminPassword.Text) ? "sfb" : _txtAdminPassword.Text;
            _config.ProManagementEnrollmentKey = _txtProMgmtKey.Text.Trim();
            _config.VirtualCameraName = _txtVirtualCamName.Text.Trim();

            _config.InjectProManagementAgent = _tglProMgmtAgent.Checked;
            _config.EnableLockdownFeaturesOffline = _tglOfflineLockdown.Checked;
            _config.InjectVirtualAudioVbCable = _tglVbCable.Checked;
            _config.InjectVirtualCamera = _tglVirtualCam.Checked;
            _config.DualScreenMode = _tglDualScreen.Checked;
            _config.AutoScreenShare = _tglAutoScreenShare.Checked;
            _config.HideMeetingNames = _tglHideMeetingNames.Checked;
            _config.DisableBluetoothBeaconing = _tglDisableBtBeacon.Checked;
            _config.EnableThirdPartyMeetingsZoomWebex = _tglThirdPartyMeetings.Checked;

            string alias = _txtRoomAlias.Text.Trim();
            string dom = _cmbTenantDomains.Text.Trim();
            string fullUpn = (!String.IsNullOrEmpty(alias) && !String.IsNullOrEmpty(dom))
                ? (alias.Contains("@") ? alias : (alias + "@" + dom))
                : "";
            _config.RoomResourceUpn = fullUpn;
            _config.ExchangeAddress = fullUpn;
            _config.DomainUsername = fullUpn;
            _config.RoomResourcePassword = _txtRoomPassword.Text;
            _config.EnableZeroTouchM365SignIn = _tglEnableZeroTouchSignIn.Checked;

            _config.AllowVirtualTestDisks = _chkShowVirtualTestUsbs.Checked;
            _config.BuildMode = (UsbBuildModeType)Math.Max(0, _cmbBuildMode.SelectedIndex);
            _config.InstallerLayout = (InstallerUsbLayoutType)Math.Max(0, _cmbInstallerLayout.SelectedIndex);
            _config.SysprepPolicy = (SysprepUsbPolicyType)Math.Max(0, _cmbSysprepPolicy.SelectedIndex);
            _config.ComputerHostname = UsbImageBuilderEngine.SanitizeHostname(_txtHostname.Text);
            _config.OptionalProductKey = _txtProductKey.Text.Trim();
            _config.WindowsIsoPath = _txtIsoPath.Text.Trim();

            var wimSel = _cmbWimEdition.SelectedItem as WimEditionInfo;
            if (wimSel != null) _config.WimEditionIndex = wimSel.Index;

            _config.OutputDirectory = String.IsNullOrWhiteSpace(_txtOutputDir.Text) ? @"C:\MTR-USB-Media" : _txtOutputDir.Text.Trim();
            _config.ProtectHostInternalDisksSanPolicy = _tglSanProtect.Checked;
            _config.EnablePortableOsPostSysprep = _tglPortablePostSysprep.Checked;
            _config.BypassWin11HardwareChecks = _tglBypassHwCheck.Checked;
            _config.UseLegacyBiosPartitioning = _tglLegacyBios.Checked;
            _config.IsOemLicensingChannel = _tglOemChannel.Checked;
            _config.RunPostBuildVerification = _tglPostBuildVerify.Checked;
            _config.SafeEjectAfterBuild = _tglSafeEject.Checked;

            var selUsb = GetSelectedUsbFromGrid(_gridUsbTargets);
            if (selUsb != null) _config.TargetUsbDiskNumber = selUsb.DiskNumber;
        }

        private void OnOemPresetChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents) return;
            var preset = _cmbOemPreset.SelectedItem as OemHardwarePreset;
            if (preset == null) return;

            _suppressUiEvents = true;
            _txtOemManufacturer.Text = preset.Manufacturer;
            _txtOemModel.Text = preset.Model;
            _txtVirtualCamName.Text = preset.VirtualCameraName;
            _tglDualScreen.Checked = preset.DualScreenDefault;
            for (int i = 0; i < _cmbDriverPack.Items.Count; i++)
            {
                var dp = _cmbDriverPack.Items[i] as OemDriverPackEntry;
                if (dp != null && dp.Id.Equals(preset.DefaultDriverPackId, StringComparison.OrdinalIgnoreCase))
                {
                    _cmbDriverPack.SelectedIndex = i;
                    break;
                }
            }
            _suppressUiEvents = false;
            OnAnySettingChanged(sender, e);
        }

        private void OnBuildModeChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents) return;
            UpdateModeControlStates();
            OnAnySettingChanged(sender, e);
        }

        private void UpdateModeControlStates()
        {
            UsbBuildModeType mode = (UsbBuildModeType)Math.Max(0, _cmbBuildMode.SelectedIndex);
            bool isLive = (mode == UsbBuildModeType.DirectBootableUsbOs);
            bool isInst = (mode == UsbBuildModeType.BootableInstallerUsb);

            _cmbInstallerLayout.Enabled = isInst;
            _tglSanProtect.Enabled = isLive;
            _tglPortablePostSysprep.Enabled = isLive;
            _tglBypassHwCheck.Enabled = !isLive;
            _tglLegacyBios.Enabled = !isLive;
            _tglOemChannel.Enabled = !isLive;
            _tglSafeEject.Enabled = (mode != UsbBuildModeType.BootableUnattendedIso);

            if (isLive)
                _btnStartBuild.Text = "INSTALL BOOTABLE MTR OS ONTO USB KEY";
            else if (isInst)
                _btnStartBuild.Text = "CREATE UNATTENDED MTR INSTALLER USB KEY";
            else
                _btnStartBuild.Text = "BUILD BOOTABLE UNATTENDED MTR ISO";
        }

        private void OnRoomAccountFieldsChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents) return;
            SyncControlsToConfig();
            _txtTestMeetingRoomUpn.Text = _config.RoomResourceUpn;
            RefreshSkypeXmlPreview();
            RefreshBuildPreflightSummary();
        }

        private void OnAnySettingChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents) return;
            SyncControlsToConfig();
            RefreshSkypeXmlPreview();
            RefreshBuildPreflightSummary();
        }

        private void RefreshSkypeXmlPreview()
        {
            if (_txtSkypeXmlPreview == null) return;
            SyncControlsToConfig();
            _txtSkypeXmlPreview.Text = UsbImageBuilderEngine.GenerateSkypeSettingsXml(_config);
        }

        private void RefreshBuildPreflightSummary()
        {
            if (_txtBuildPreflightSummary == null) return;
            SyncControlsToConfig();

            var sb = new StringBuilder();
            sb.AppendLine("=== PRE-FLIGHT MTR BOOTABLE USB BUILD SUMMARY ===");
            sb.AppendLine("Build Mode   : " + _config.BuildMode);
            if (_config.BuildMode != UsbBuildModeType.BootableUnattendedIso)
            {
                var selUsb = GetSelectedUsbFromGrid(_gridUsbTargets);
                sb.AppendLine("Target USB   : " + (selUsb != null ? selUsb.ToString() : "(NO USB SELECTED — Plug in USB & Rescan!)"));
                if (_config.BuildMode == UsbBuildModeType.DirectBootableUsbOs)
                {
                    sb.AppendLine("USB Layout   : GPT UEFI -> 300MB FAT32 EFI + 128MB MSR + NTFS TeamsRoomOS");
                    sb.AppendLine("Host Shield  : BCDBoot /nofirmwaresync + SAN Policy 4=" + _config.ProtectHostInternalDisksSanPolicy);
                }
                else
                {
                    sb.AppendLine("USB Layout   : " + _config.InstallerLayout + " | Target Disk 0: " + (_config.UseLegacyBiosPartitioning ? "BIOS MBR" : "UEFI GPT"));
                }
            }
            else
            {
                sb.AppendLine("ISO Output   : " + Path.Combine(_config.OutputDirectory, _config.ComputerHostname + "_BootableMTR.iso"));
            }

            sb.AppendLine("Hostname     : " + _config.ComputerHostname + " | Local Admin: Admin / " + _config.LocalAdminPassword);
            sb.AppendLine("OEM Identity : " + _config.OemManufacturer + " — " + _config.OemModel);
            sb.AppendLine("Driver Pack  : " + _config.SelectedDriverPackId + (String.IsNullOrEmpty(_config.CustomDriverFolderPath) ? "" : (" + " + _config.CustomDriverFolderPath)));
            sb.AppendLine("MTR Kit      : SRSDeploymentKit 5.7.112.0 (11_25H2) | PMP Agent=" + _config.InjectProManagementAgent);
            sb.AppendLine("Windows ISO  : " + (String.IsNullOrEmpty(_config.WindowsIsoPath) ? "(NOT SELECTED)" : Path.GetFileName(_config.WindowsIsoPath)) + " (Index " + _config.WimEditionIndex + ")");
            sb.AppendLine("Sysprep Flow : " + _config.SysprepPolicy);
            sb.AppendLine("Zero-Touch   : " + (_config.EnableZeroTouchM365SignIn ? ("ENABLED (" + _config.RoomResourceUpn + ")") : "Manual console sign-in on first boot"));
            _txtBuildPreflightSummary.Text = sb.ToString();
        }

        // =========================================================================
        // ASYNC OPERATIONS (SCANNING, DOWNLOADS, M365, USB BUILD, VERIFY, MANAGE)
        // =========================================================================

        private async Task RefreshAllDiagnosticsAsync(bool inspectDefaultIsoIfNeeded)
        {
            try
            {
                HostReadinessReport hostRep = null;
                List<PrerequisiteItem> prereqs = null;
                List<UsbDiskInfo> usbs = null;

                await Task.Run(() =>
                {
                    hostRep = PrerequisiteAndHostEngine.ScanHostReadiness();
                    prereqs = PrerequisiteAndHostEngine.ScanPrerequisites();
                    usbs = UsbDiskEngine.ListEligibleUsbDisks(_config.AllowVirtualTestDisks);
                });

                _lastHostReport = hostRep;
                _lastPrereqs = prereqs;
                _lastUsbDisks = usbs;

                SafeUi(() =>
                {
                    PopulateHostGrid(hostRep);
                    PopulatePrereqGrid(prereqs);
                    PopulateUsbGrids(usbs);
                    UpdateTopKpisAndStepper();

                    if (String.IsNullOrWhiteSpace(_txtIsoPath.Text) || !File.Exists(_txtIsoPath.Text))
                    {
                        string autoIso = PrerequisiteAndHostEngine.FindDefaultWindowsIso();
                        if (!String.IsNullOrEmpty(autoIso))
                        {
                            _txtIsoPath.Text = autoIso;
                            _config.WindowsIsoPath = autoIso;
                        }
                    }
                    RefreshBuildPreflightSummary();
                });

                if (inspectDefaultIsoIfNeeded && !String.IsNullOrWhiteSpace(_config.WindowsIsoPath) && File.Exists(_config.WindowsIsoPath) && _lastWimEditions.Count == 0)
                {
                    await InspectSelectedIsoAsync(_config.WindowsIsoPath);
                }
            }
            catch (Exception ex)
            {
                DiagnosticsAndResilience.LogExceptionToDisk("RefreshAllDiagnosticsAsync", ex);
                AppendLog("[ERROR] Diagnostics scan failed: " + ex.Message);
            }
        }

        private async Task RefreshUsbDisksAsync()
        {
            var usbs = await Task.Run(() => UsbDiskEngine.ListEligibleUsbDisks(_config.AllowVirtualTestDisks));
            _lastUsbDisks = usbs;
            SafeUi(() =>
            {
                PopulateUsbGrids(usbs);
                UpdateTopKpisAndStepper();
                RefreshBuildPreflightSummary();
            });
        }

        private void PopulateHostGrid(HostReadinessReport r)
        {
            _gridHostChecks.Rows.Clear();
            foreach (var c in r.Checks)
            {
                int rowIdx = _gridHostChecks.Rows.Add(c.Category, c.Name, c.Status.ToString().ToUpperInvariant(), c.CurrentValue, c.Recommendation);
                var cell = _gridHostChecks.Rows[rowIdx].Cells[2];
                cell.Style.Font = FontBold;
                cell.Style.ForeColor = c.Status == CheckStatus.Pass ? AccentGreen : (c.Status == CheckStatus.Warning ? AccentAmber : AccentRed);
            }

            if (r.SharedVmStudioKitFound)
            {
                _lblSharedKitBanner.Text = "SHARED KIT ACTIVE: Automatically linked to sibling TeamsRoomsVMStudio\\Prerequisites (" + r.SharedVmStudioPrereqPath + ") — SRSDeploymentKit 5.7.112.0 & Windows 11 ISO are ready with zero duplication!";
            }
            else
            {
                _lblSharedKitBanner.Text = "STANDALONE MODE: Using local Prerequisites folder (" + PrerequisiteAndHostEngine.PrerequisitesDir + "). Click 'Download Missing' on the right to fetch official Microsoft MTR packages.";
            }

            bool allGood = r.IsAdministrator && r.DismAndBcdbootAvailable;
            _cardHostChecks.BadgeText = allGood ? "READY" : "CHECK ADMIN";
            _cardHostChecks.BadgeColor = allGood ? AccentGreen : AccentRed;
        }

        private void PopulatePrereqGrid(List<PrerequisiteItem> items)
        {
            _gridPrereqs.Rows.Clear();
            int reqReady = 0, reqTotal = 0;
            foreach (var p in items)
            {
                if (!p.IsOptionalIso && !p.IsOptionalComponent)
                {
                    reqTotal++;
                    if (p.IsPresent) reqReady++;
                }
                int rowIdx = _gridPrereqs.Rows.Add(p.Name, p.Category, p.Version, p.StatusText);
                _gridPrereqs.Rows[rowIdx].Tag = p;
                var cell = _gridPrereqs.Rows[rowIdx].Cells[3];
                cell.Style.Font = FontBold;
                cell.Style.ForeColor = p.IsPresent ? AccentGreen : ((p.IsOptionalIso || p.IsOptionalComponent) ? AccentAmber : AccentRed);
            }
            _cardPrereqs.BadgeText = String.Format("{0}/{1} CORE READY", reqReady, reqTotal);
            _cardPrereqs.BadgeColor = (reqReady == reqTotal) ? AccentGreen : AccentAmber;
        }

        private void PopulateUsbGrids(List<UsbDiskInfo> usbs)
        {
            _gridUsbTargets.Rows.Clear();
            _gridUsbFleet.Rows.Clear();

            if (usbs == null || usbs.Count == 0)
            {
                _gridUsbTargets.Rows.Add("—", "No removable USB key detected (plug in a USB drive & click Rescan, or enable Lab Mode)", "—", "—", "—", "—");
                _gridUsbFleet.Rows.Add("—", "No USB keys attached — plug in a USB drive or click 'Create Virtual Test USB' above", "—", "—", "—", "—", "—", "—");
                return;
            }

            int selectIdx = 0;
            for (int i = 0; i < usbs.Count; i++)
            {
                var u = usbs[i];
                string busLabel = u.IsVirtualTestDisk ? "VIRTUAL-USB" : u.BusType;
                string vols = String.IsNullOrEmpty(u.DriveLetters) ? "(unformatted)" : u.DriveLetters;
                string role = String.IsNullOrEmpty(u.DetectedMtrRole) ? "Ready to Flash" : u.DetectedMtrRole;

                int r1 = _gridUsbTargets.Rows.Add("Disk #" + u.DiskNumber, u.FriendlyName, busLabel, u.SizeLabel, vols, role);
                _gridUsbTargets.Rows[r1].Tag = u;
                if (!String.IsNullOrEmpty(u.DetectedMtrRole))
                    _gridUsbTargets.Rows[r1].Cells[5].Style.ForeColor = AccentGreen;

                int r2 = _gridUsbFleet.Rows.Add("Disk #" + u.DiskNumber, u.FriendlyName, busLabel, u.PartitionStyle, u.SizeLabel, vols, u.VolumeLabels, role);
                _gridUsbFleet.Rows[r2].Tag = u;
                if (!String.IsNullOrEmpty(u.DetectedMtrRole))
                {
                    _gridUsbFleet.Rows[r2].Cells[7].Style.ForeColor = AccentGreen;
                    _gridUsbFleet.Rows[r2].Cells[7].Style.Font = FontBold;
                }

                if (u.DiskNumber == _config.TargetUsbDiskNumber)
                    selectIdx = i;
            }

            if (_gridUsbTargets.Rows.Count > selectIdx)
            {
                _gridUsbTargets.ClearSelection();
                _gridUsbTargets.Rows[selectIdx].Selected = true;
                var sel = _gridUsbTargets.Rows[selectIdx].Tag as UsbDiskInfo;
                if (sel != null) _config.TargetUsbDiskNumber = sel.DiskNumber;
            }
            if (_gridUsbFleet.Rows.Count > selectIdx)
            {
                _gridUsbFleet.ClearSelection();
                _gridUsbFleet.Rows[selectIdx].Selected = true;
            }
        }

        private UsbDiskInfo GetSelectedUsbFromGrid(DataGridView grid)
        {
            if (grid == null || grid.SelectedRows.Count == 0) return null;
            return grid.SelectedRows[0].Tag as UsbDiskInfo;
        }

        private void UpdateTopKpisAndStepper()
        {
            bool hostReady = _lastHostReport.IsAdministrator && _lastHostReport.DismAndBcdbootAvailable;
            _kpiHost.ValueText = hostReady ? "Tools Ready" : "Check Admin";
            _kpiHost.ValueColor = hostReady ? AccentGreen : AccentRed;
            _kpiHost.SubText = String.Format("{0:F0} GB Free | Build {1}", _lastHostReport.SystemDriveFreeGB, _lastHostReport.OsBuild);

            int coreReady = _lastPrereqs.Count(p => !p.IsOptionalIso && !p.IsOptionalComponent && p.IsPresent);
            int coreTotal = Math.Max(1, _lastPrereqs.Count(p => !p.IsOptionalIso && !p.IsOptionalComponent));
            _kpiPrereq.ValueText = String.Format("{0}/{1} Ready", coreReady, coreTotal);
            _kpiPrereq.ValueColor = coreReady == coreTotal ? AccentGreen : AccentAmber;
            _kpiPrereq.SubText = _lastHostReport.SharedVmStudioKitFound ? "Shared VM Studio Kit" : "Local Prerequisites";

            bool isoReady = !String.IsNullOrWhiteSpace(_config.WindowsIsoPath) && File.Exists(_config.WindowsIsoPath);
            _kpiIso.ValueText = isoReady ? "ISO Ready" : "Select ISO";
            _kpiIso.ValueColor = isoReady ? AccentGreen : AccentAmber;
            _kpiIso.SubText = isoReady ? Path.GetFileName(_config.WindowsIsoPath) : "Download in Stage 1";

            int usbCount = _lastUsbDisks != null ? _lastUsbDisks.Count : 0;
            if (usbCount > 0)
            {
                var first = _lastUsbDisks.FirstOrDefault(u => u.DiskNumber == _config.TargetUsbDiskNumber) ?? _lastUsbDisks[0];
                _kpiUsb.ValueText = String.Format("Disk #{0} ({1:F0} GB)", first.DiskNumber, first.SizeGB);
                _kpiUsb.ValueColor = AccentGreen;
                _kpiUsb.SubText = first.FriendlyName;
            }
            else
            {
                _kpiUsb.ValueText = "No USB Key";
                _kpiUsb.ValueColor = AccentAmber;
                _kpiUsb.SubText = "Insert 16-64+ GB USB";
            }

            if (_m365Session.IsConnected)
            {
                _kpiM365.ValueText = "Connected";
                _kpiM365.ValueColor = AccentGreen;
                _kpiM365.SubText = _m365Session.OrganizationDisplayName;
            }
            else if (_config.EnableZeroTouchM365SignIn && !String.IsNullOrWhiteSpace(_config.RoomResourceUpn))
            {
                _kpiM365.ValueText = "Zero-Touch Set";
                _kpiM365.ValueColor = AccentCyan;
                _kpiM365.SubText = _config.RoomResourceUpn;
            }
            else
            {
                _kpiM365.ValueText = "Optional";
                _kpiM365.ValueColor = AccentAmber;
                _kpiM365.SubText = "Click to Onboard Room";
            }

            if (_lastVerificationReport != null)
            {
                _kpiVerify.ValueText = _lastVerificationReport.ScorePercent + "% Score";
                _kpiVerify.ValueColor = _lastVerificationReport.FailCount == 0 ? AccentGreen : AccentRed;
                _kpiVerify.SubText = String.Format("{0} Pass | {1} Warn | {2} Fail", _lastVerificationReport.PassCount, _lastVerificationReport.WarnCount, _lastVerificationReport.FailCount);
            }

            _stepperBar.SetStepState(0, hostReady && coreReady == coreTotal, "");
            _stepperBar.SetStepState(1, true, "");
            _stepperBar.SetStepState(2, _m365Session.IsConnected || _config.EnableZeroTouchM365SignIn, "");
            _stepperBar.SetStepState(3, usbCount > 0 && isoReady, "");
            _stepperBar.SetStepState(4, _lastVerificationReport != null && _lastVerificationReport.FailCount == 0, "");
        }

        private async Task DownloadAllMissingPrereqsAsync()
        {
            var missing = _lastPrereqs.Where(p => !p.IsPresent && !p.IsOptionalIso && !p.IsOptionalComponent).ToList();
            if (missing.Count == 0)
            {
                ShowToast(ToastTone.Success, "All core MTR 5.7.112.0 prerequisites are already present and ready!");
                return;
            }
            await RunBusyOperationAsync("Downloading missing official MTR prerequisites...", async ct =>
            {
                foreach (var item in missing)
                    await PrerequisiteAndHostEngine.DownloadPrerequisiteAsync(item, AppendLog, SetProgress, ct);
                ShowToast(ToastTone.Success, "All missing MTR prerequisites downloaded and staged!");
                await RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: false);
            });
        }

        private async Task DownloadSelectedPrereqAsync()
        {
            if (_gridPrereqs.SelectedRows.Count == 0) { ShowToast(ToastTone.Warning, "Select a prerequisite row first."); return; }
            var item = _gridPrereqs.SelectedRows[0].Tag as PrerequisiteItem;
            if (item == null) return;
            await RunBusyOperationAsync("Downloading " + item.Name + "...", async ct =>
            {
                await PrerequisiteAndHostEngine.DownloadPrerequisiteAsync(item, AppendLog, SetProgress, ct);
                ShowToast(ToastTone.Success, item.Name + " downloaded and verified.");
                await RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: false);
            });
        }

        private async Task VerifySelectedPrereqHashAsync()
        {
            if (_gridPrereqs.SelectedRows.Count == 0) return;
            var item = _gridPrereqs.SelectedRows[0].Tag as PrerequisiteItem;
            if (item == null || !File.Exists(item.FullLocalPath)) { ShowToast(ToastTone.Warning, "Selected package is not present locally yet."); return; }
            await RunBusyOperationAsync("Computing SHA-256 for " + Path.GetFileName(item.FullLocalPath) + "...", async ct =>
            {
                string hash = await Task.Run(() => PrerequisiteAndHostEngine.ComputeSha256(item.FullLocalPath), ct);
                AppendLog(String.Format("[SHA256] {0} -> {1}", Path.GetFileName(item.FullLocalPath), hash));
                ShowToast(ToastTone.Success, "SHA-256 logged for " + Path.GetFileName(item.FullLocalPath));
            });
        }

        private async Task DownloadCatalogIsoAsync()
        {
            var entry = _cmbIsoCatalog.SelectedItem as IsoCatalogEntry;
            if (entry == null) return;
            string dest = Path.Combine(PrerequisiteAndHostEngine.PrerequisitesDir, entry.SuggestedFileName);
            await RunBusyOperationAsync("Downloading " + entry.DisplayName + "...", async ct =>
            {
                await PrerequisiteAndHostEngine.DownloadFileStreamingAsync(entry.FwLinkUrl, dest, AppendLog, SetProgress, ct);
                SafeUi(() => { _txtIsoPath.Text = dest; _config.WindowsIsoPath = dest; });
                ShowToast(ToastTone.Success, "Downloaded " + entry.SuggestedFileName + "!");
                await InspectSelectedIsoAsync(dest);
                await RefreshAllDiagnosticsAsync(inspectDefaultIsoIfNeeded: false);
            });
        }

        private async Task DownloadSelectedDriverPackClickedAsync()
        {
            var pack = _cmbDriverPack.SelectedItem as OemDriverPackEntry;
            if (pack == null || pack.IsNoneOption)
            {
                ShowToast(ToastTone.Info, "Select a specific OEM Hardware Driver Pack from the dropdown first.");
                return;
            }
            await RunBusyOperationAsync("Downloading & verifying OEM Driver Pack: " + pack.DisplayName + "...", async ct =>
            {
                await PrerequisiteAndHostEngine.DownloadAndExtractOemDriverPackAsync(pack, AppendLog, SetProgress, ct);
                SafeUi(() => ReloadDriverPackCombo());
                ShowToast(ToastTone.Success, "OEM Driver Pack '" + pack.DisplayName + "' cached & ready for USB injection!");
            });
        }

        private async Task InspectSelectedIsoAsync(string isoPath)
        {
            if (String.IsNullOrWhiteSpace(isoPath) || !File.Exists(isoPath)) return;
            var editions = await Task.Run(() => PrerequisiteAndHostEngine.InspectIsoEditions(isoPath, AppendLog));
            _lastWimEditions = editions;
            SafeUi(() =>
            {
                _cmbWimEdition.Items.Clear();
                if (editions.Count == 0)
                {
                    _cmbWimEdition.Items.Add("[Index 1] Default Edition (Mount/Inspect returned 0 entries)");
                    _cmbWimEdition.SelectedIndex = 0;
                    return;
                }
                int preferred = 0;
                for (int i = 0; i < editions.Count; i++)
                {
                    _cmbWimEdition.Items.Add(editions[i]);
                    if (editions[i].Index == _config.WimEditionIndex) preferred = i;
                    else if (editions[i].Name.IndexOf("Enterprise", StringComparison.OrdinalIgnoreCase) >= 0 && preferred == 0) preferred = i;
                }
                _cmbWimEdition.SelectedIndex = preferred;
                RefreshBuildPreflightSummary();
            });
        }

        private void ExportProvisioningScriptsInteractive()
        {
            SyncControlsToConfig();
            using (var fbd = new FolderBrowserDialog { Description = "Choose folder to export all 7 MTR USB XML & PowerShell scripts" })
            {
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    string dir = fbd.SelectedPath;
                    File.WriteAllText(Path.Combine(dir, "SkypeSettings.xml"), UsbImageBuilderEngine.GenerateSkypeSettingsXml(_config), new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(dir, "Panther_unattend.xml"), UsbImageBuilderEngine.GenerateLiveUsbPantherUnattendXml(_config), new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(dir, "AutoUnattend.xml"), UsbImageBuilderEngine.GenerateInstallerAutoUnattendXml(_config), new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(dir, "EI.cfg"), UsbImageBuilderEngine.GenerateEiCfg(_config.IsOemLicensingChannel), Encoding.ASCII);
                    File.WriteAllText(Path.Combine(dir, "OEMImaging.ps1"), UsbImageBuilderEngine.GenerateOemImagingHookScript(_config), new UTF8Encoding(true));
                    File.WriteAllText(Path.Combine(dir, "OEMFirstRun.ps1"), UsbImageBuilderEngine.GenerateOemFirstRunHookScript(_config), new UTF8Encoding(true));
                    File.WriteAllText(Path.Combine(dir, "Provision-M365TeamsRoom.ps1"),
                        M365OnboardingEngine.GenerateExchangeAndTeamsOnboardingPs1(_config.ComputerHostname, _config.RoomResourceUpn, _config.RoomResourcePassword, _txtUsageLocation.Text, "Microsoft_Teams_Rooms_Basic"),
                        new UTF8Encoding(true));
                    ShowToast(ToastTone.Success, "Exported all 7 MTR USB XML & PowerShell scripts to " + dir);
                    OpenExplorerPath(dir);
                }
            }
        }

        private async Task StartM365DeviceCodeSignInAsync()
        {
            if (_m365LoginCts != null) { try { _m365LoginCts.Cancel(); } catch { } }
            _m365LoginCts = new CancellationTokenSource();
            _btnM365Connect.Enabled = false;
            _btnM365Cancel.Enabled = true;

            try
            {
                AppendLog("[M365] Initiating Entra ID Device-Code OAuth2 sign-in...");
                var prompt = await M365OnboardingEngine.StartDeviceCodeLoginAsync(_txtTenantHint.Text);
                SafeUi(() =>
                {
                    _lblDeviceCodeValue.Text = prompt.UserCode;
                    _btnOpenDeviceLogin.Enabled = true;
                    _lblM365ConnectionSummary.Text = prompt.Message;
                    Clipboard.SetText(prompt.UserCode);
                    ShowToast(ToastTone.Info, "Code " + prompt.UserCode + " copied! Complete sign-in at https://microsoft.com/devicelogin.");
                });

                var session = await M365OnboardingEngine.PollTokenAndLoadTenantAsync(prompt, _txtTenantHint.Text, AppendLog, _m365LoginCts.Token);
                _m365Session = session;

                SafeUi(() =>
                {
                    _cardM365Login.BadgeText = "CONNECTED";
                    _cardM365Login.BadgeColor = AccentGreen;
                    _lblM365ConnectionSummary.ForeColor = AccentGreen;
                    _lblM365ConnectionSummary.Text = String.Format("Connected to: {0}\r\nTenant ID: {1}\r\nSigned in as: {2}",
                        session.OrganizationDisplayName, session.TenantId, session.SignedInAdminUpn);

                    if (session.VerifiedDomains.Count > 0)
                    {
                        _cmbTenantDomains.Items.Clear();
                        foreach (string d in session.VerifiedDomains) _cmbTenantDomains.Items.Add(d);
                        _cmbTenantDomains.SelectedIndex = 0;
                    }
                    if (!String.IsNullOrEmpty(session.DefaultCountryCode))
                        _txtUsageLocation.Text = session.DefaultCountryCode;

                    _cmbLicenseSkus.Items.Clear();
                    foreach (var sku in session.LicenseSkus) _cmbLicenseSkus.Items.Add(sku);
                    if (_cmbLicenseSkus.Items.Count > 0) _cmbLicenseSkus.SelectedIndex = 0;

                    UpdateTopKpisAndStepper();
                    ShowToast(ToastTone.Success, "Connected to Microsoft 365 tenant '" + session.OrganizationDisplayName + "'!");
                });
            }
            catch (OperationCanceledException)
            {
                AppendLog("[M365] Device-code login cancelled.");
            }
            catch (Exception ex)
            {
                var f = DiagnosticsAndResilience.TranslateException(ex);
                AppendLog("[ERROR] M365 Sign-In: " + f.Summary);
                ShowToast(ToastTone.Error, f.Title + ": " + f.Summary);
            }
            finally
            {
                _btnM365Connect.Enabled = true;
                _btnM365Cancel.Enabled = false;
            }
        }

        private async Task ProvisionM365RoomClickedAsync()
        {
            await RunBusyOperationAsync("Creating & licensing Microsoft 365 Teams Room Resource Account...", async ct =>
            {
                var sku = _cmbLicenseSkus.SelectedItem as M365LicenseSku;
                string skuId = sku != null ? sku.SkuId : "";
                string upn = await M365OnboardingEngine.ProvisionRoomAccountViaGraphAsync(
                    _m365Session,
                    _txtRoomDisplayName.Text,
                    _txtRoomAlias.Text,
                    _cmbTenantDomains.Text,
                    _txtRoomPassword.Text,
                    _txtUsageLocation.Text,
                    skuId,
                    AppendLog);

                SafeUi(() =>
                {
                    _tglEnableZeroTouchSignIn.Checked = true;
                    _txtTestMeetingRoomUpn.Text = upn;
                    SyncControlsToConfig();
                    RefreshSkypeXmlPreview();
                    ShowToast(ToastTone.Success, "Room account " + upn + " created/licensed & enabled for Zero-Touch USB Sign-In!");
                });
            });
        }

        private void ExportExchangeOnboardingScriptInteractive()
        {
            SyncControlsToConfig();
            var sku = _cmbLicenseSkus.SelectedItem as M365LicenseSku;
            string script = M365OnboardingEngine.GenerateExchangeAndTeamsOnboardingPs1(
                _txtRoomDisplayName.Text, _config.RoomResourceUpn, _config.RoomResourcePassword,
                _txtUsageLocation.Text, sku != null ? sku.SkuPartNumber : "Microsoft_Teams_Rooms_Basic");

            using (var sfd = new SaveFileDialog { Filter = "PowerShell Script (*.ps1)|*.ps1", FileName = "Provision-M365TeamsRoom.ps1" })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, script, new UTF8Encoding(true));
                    ShowToast(ToastTone.Success, "Saved Exchange Online AutoAccept script to " + sfd.FileName);
                }
            }
        }

        private async Task StartUsbBuildClickedAsync()
        {
            SyncControlsToConfig();
            SaveConfigSafe();

            if (_config.BuildMode != UsbBuildModeType.BootableUnattendedIso)
            {
                var selUsb = GetSelectedUsbFromGrid(_gridUsbTargets);
                if (selUsb == null)
                {
                    ShowToast(ToastTone.Warning, "No target USB drive selected! Plug in a USB drive and click 'Rescan USB Drives'.");
                    return;
                }
                _config.TargetUsbDiskNumber = selUsb.DiskNumber;

                string modeTitle = (_config.BuildMode == UsbBuildModeType.DirectBootableUsbOs)
                    ? "DIRECT BOOTABLE MTR OS ON USB (Live Portable Windows-To-Go)"
                    : "BOOTABLE UNATTENDED MTR INSTALLER USB (CreateSrsMedia Recovery Stick)";

                string confirmMsg = String.Format(
                    "CONFIRM DESTRUCTIVE USB FORMAT & MTR OS INSTALLATION\r\n\r\n" +
                    "Mode         : {0}\r\n" +
                    "Target Drive : Disk #{1} — {2}\r\n" +
                    "Bus / Size   : {3} ({4:F1} GB)\r\n" +
                    "Volumes      : {5}\r\n" +
                    "Windows ISO  : {6} (Index {7})\r\n" +
                    "MTR Kit      : SRSDeploymentKit 5.7.112.0\r\n\r\n" +
                    "WARNING: ALL EXISTING DATA ON DISK #{1} WILL BE PERMANENTLY ERASED!\r\n" +
                    "(Your PC's internal system drives are protected and will NOT be touched.)\r\n\r\n" +
                    "Proceed with flashing Disk #{1}?",
                    modeTitle,
                    selUsb.DiskNumber, selUsb.FriendlyName,
                    selUsb.IsVirtualTestDisk ? "VIRTUAL-USB (.vhdx)" : selUsb.BusType,
                    selUsb.SizeGB,
                    String.IsNullOrEmpty(selUsb.DriveLetters) ? "(None)" : selUsb.DriveLetters,
                    Path.GetFileName(_config.WindowsIsoPath ?? ""), _config.WimEditionIndex);

                if (MessageBox.Show(this, confirmMsg, "Confirm Erase & Flash USB Disk #" + selUsb.DiskNumber,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }
            }

            await RunBusyOperationAsync("Building Bootable Microsoft Teams Rooms USB Media...", async ct =>
            {
                var res = await UsbImageBuilderEngine.ExecuteUsbBuildAsync(_config, AppendLog, SetProgress, ct);
                SafeUi(() =>
                {
                    if (!String.IsNullOrEmpty(res.IsoPath)) _lastBuiltIsoPath = res.IsoPath;
                    if (res.PostBuildVerification != null) DisplayVerificationReport(res.PostBuildVerification);
                    ShowToast(ToastTone.Success, res.SummaryMessage, 10000);
                    MessageBox.Show(this, res.SummaryMessage, "MTR Bootable USB Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
                await RefreshUsbDisksAsync();
            });
        }

        private async Task RunFullSelfTestClickedAsync()
        {
            SyncControlsToConfig();
            await RunBusyOperationAsync("Running System, Authenticode Signature, WIM, XML/AST & Cloud Audit...", async ct =>
            {
                var rep = await VerificationAndTestingEngine.RunFullSystemAndPrereqSelfTestAsync(_config, AppendLog, SetProgress, ct);
                SafeUi(() => DisplayVerificationReport(rep));
            });
        }

        private async Task RunM365RoomPreflightClickedAsync()
        {
            SyncControlsToConfig();
            await RunBusyOperationAsync("Testing Microsoft 365 Room Account Sign-In, MFA/CA & MTR License...", async ct =>
            {
                var rep = await VerificationAndTestingEngine.TestM365RoomAccountReadinessAsync(
                    _m365Session, _config.RoomResourceUpn, _config.RoomResourcePassword, AppendLog, SetProgress, ct);
                SafeUi(() => DisplayVerificationReport(rep));
            });
        }

        private async Task RunUsbForensicsClickedAsync()
        {
            SyncControlsToConfig();
            var sel = GetSelectedUsbFromGrid(_gridUsbFleet) ?? GetSelectedUsbFromGrid(_gridUsbTargets);
            if (sel == null)
            {
                ShowToast(ToastTone.Warning, "Select a USB drive in Stage 4 or Stage 6 first to verify its boot & MTR layout.");
                return;
            }
            await RunBusyOperationAsync("Running Deep Boot, EFI/BCD & Rigel Forensics on USB Disk #" + sel.DiskNumber + "...", async ct =>
            {
                var rep = await VerificationAndTestingEngine.VerifyBuiltUsbDiskAsync(sel.DiskNumber, _config, AppendLog, ct);
                SafeUi(() => DisplayVerificationReport(rep));
            });
        }

        private async Task RunIsoForensicsInteractiveAsync()
        {
            SyncControlsToConfig();
            using (var ofd = new OpenFileDialog { Filter = "ISO Images (*.iso)|*.iso", FileName = _lastBuiltIsoPath })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                await RunBusyOperationAsync("Verifying Bootable MTR ISO Forensics...", async ct =>
                {
                    var rep = await VerificationAndTestingEngine.VerifyBuiltIsoArtifactAsync(ofd.FileName, _config, AppendLog, ct);
                    SafeUi(() => DisplayVerificationReport(rep));
                });
            }
        }

        private void DisplayVerificationReport(VerificationSuiteReport rep)
        {
            _lastVerificationReport = rep;
            _lblVerifyScoreVal.Text = rep.ScorePercent + "%";
            _lblVerifyScoreVal.ForeColor = rep.FailCount == 0 ? AccentGreen : AccentRed;
            _lblVerifyPassVal.Text = rep.PassCount.ToString();
            _lblVerifyWarnVal.Text = rep.WarnCount.ToString();
            _lblVerifyFailVal.Text = rep.FailCount.ToString();
            _btnOpenHtmlReport.Enabled = !String.IsNullOrEmpty(rep.ExportedHtmlPath) && File.Exists(rep.ExportedHtmlPath);

            _cardTestResults.BadgeText = String.Format("{0}% ({1}/{2})", rep.ScorePercent, rep.PassCount, rep.Assertions.Count);
            _cardTestResults.BadgeColor = rep.FailCount == 0 ? AccentGreen : AccentRed;

            _gridTestAssertions.Rows.Clear();
            foreach (var a in rep.Assertions)
            {
                int rowIdx = _gridTestAssertions.Rows.Add(a.Id, a.Stage, a.Title, a.Status.ToString().ToUpperInvariant(), a.MeasuredDetail, a.Remediation);
                _gridTestAssertions.Rows[rowIdx].Tag = a;
                var cell = _gridTestAssertions.Rows[rowIdx].Cells[3];
                cell.Style.Font = FontBold;
                cell.Style.ForeColor = a.Status == CheckStatus.Pass ? AccentGreen : (a.Status == CheckStatus.Warning ? AccentAmber : AccentRed);
            }
            UpdateTopKpisAndStepper();
        }

        private void HotUpdateSkypeSettingsClicked()
        {
            var sel = GetSelectedUsbFromGrid(_gridUsbFleet);
            if (sel == null) { ShowToast(ToastTone.Warning, "Select an attached MTR USB drive in the grid first."); return; }
            SyncControlsToConfig();
            try
            {
                string xml = UsbImageBuilderEngine.GenerateSkypeSettingsXml(_config);
                string msg = UsbDiskEngine.HotUpdateSkypeSettingsOnUsb(sel.DiskNumber, xml, AppendLog);
                ShowToast(ToastTone.Success, msg, 7000);
            }
            catch (Exception ex)
            {
                var f = DiagnosticsAndResilience.TranslateException(ex);
                ShowToast(ToastTone.Error, f.Summary);
            }
        }

        private async Task HotInjectDriversClickedAsync()
        {
            var sel = GetSelectedUsbFromGrid(_gridUsbFleet);
            if (sel == null) { ShowToast(ToastTone.Warning, "Select an attached MTR USB drive in the grid first."); return; }
            using (var fbd = new FolderBrowserDialog { Description = "Select folder containing .inf drivers to inject into USB Disk #" + sel.DiskNumber })
            {
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                await RunBusyOperationAsync("Injecting hardware drivers into MTR USB Disk #" + sel.DiskNumber + "...", async ct =>
                {
                    string res = await UsbDiskEngine.HotInjectDriversIntoUsbAsync(sel.DiskNumber, fbd.SelectedPath, AppendLog, ct);
                    ShowToast(ToastTone.Success, res, 7000);
                });
            }
        }

        private void PullBootLogsClicked()
        {
            var sel = GetSelectedUsbFromGrid(_gridUsbFleet);
            if (sel == null) { ShowToast(ToastTone.Warning, "Select a Live MTR OS USB drive in the grid first."); return; }
            try
            {
                string summary = UsbDiskEngine.CollectBootLogsFromUsb(sel.DiskNumber, AppendLog);
                MessageBox.Show(this, summary.Length > 2600 ? summary.Substring(0, 2600) + "\r\n...[Full logs saved in Logs folder]" : summary,
                    "MTR USB Boot Diagnostics — Disk #" + sel.DiskNumber, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowToast(ToastTone.Warning, ex.Message);
            }
        }

        private async Task CreateVirtualTestUsbClickedAsync()
        {
            SyncControlsToConfig();
            string outDir = String.IsNullOrWhiteSpace(_config.OutputDirectory) ? @"C:\MTR-USB-Media" : _config.OutputDirectory;
            string vhdx = Path.Combine(outDir, "MTR_VirtualTestUSB_72GB.vhdx");
            await RunBusyOperationAsync("Creating & attaching 72 GB Virtual Test USB Disk (.vhdx)...", async ct =>
            {
                var disk = await UsbDiskEngine.CreateAndAttachVirtualTestUsbAsync(vhdx, 72, AppendLog, ct);
                SafeUi(() =>
                {
                    _chkShowVirtualTestUsbs.Checked = true;
                    _config.AllowVirtualTestDisks = true;
                    if (disk != null) _config.TargetUsbDiskNumber = disk.DiskNumber;
                });
                await RefreshUsbDisksAsync();
                ShowToast(ToastTone.Success, disk != null
                    ? String.Format("Virtual Test USB attached as Disk #{0} (72 GB) — ready for dry-run imaging in Stage 4!", disk.DiskNumber)
                    : "Virtual Test USB created — click Rescan USB Drives.");
            });
        }

        private void SafeEjectSelectedUsbFromGrid(DataGridView grid)
        {
            var sel = GetSelectedUsbFromGrid(grid);
            if (sel == null) { ShowToast(ToastTone.Warning, "Select a USB drive first."); return; }
            try
            {
                string msg = UsbDiskEngine.SafeEjectUsbDisk(sel, AppendLog);
                ShowToast(ToastTone.Success, msg, 7000);
                var _ = RefreshUsbDisksAsync();
            }
            catch (Exception ex)
            {
                ShowToast(ToastTone.Error, ex.Message);
            }
        }

        private async Task SendLiveTestMeetingClickedAsync()
        {
            await RunBusyOperationAsync("Scheduling live Microsoft Teams test meeting with USB-provisioned room...", async ct =>
            {
                string joinUrl = await M365OnboardingEngine.SendTestTeamsMeetingToRoomAsync(
                    _m365Session, _txtTestMeetingRoomUpn.Text, _txtTestMeetingSubject.Text, AppendLog);
                SafeUi(() =>
                {
                    _lastMeetingJoinUrl = joinUrl;
                    _btnJoinHostTestMeeting.Enabled = !String.IsNullOrEmpty(joinUrl);
                    ShowToast(ToastTone.Success, "Live Teams Meeting sent! Purple 'Join' button will appear on the room console shortly.");
                });
            });
        }

        // =========================================================================
        // THREADING, LOGGING & FLUENT UI HELPERS
        // =========================================================================

        private async Task RunBusyOperationAsync(string statusTitle, Func<CancellationToken, Task> work)
        {
            if (_activeCts != null)
            {
                ShowToast(ToastTone.Warning, "Another operation is running — wait or click Cancel.");
                return;
            }

            _activeCts = new CancellationTokenSource();
            _busyStopwatch = Stopwatch.StartNew();
            _lblElapsedTimer.Text = "00:00";
            _elapsedUiTimer.Start();
            _btnCancelActive.Enabled = true;

            SetProgress(5, statusTitle);
            AppendLog("[START] " + statusTitle);

            try
            {
                await work(_activeCts.Token);
            }
            catch (OperationCanceledException)
            {
                AppendLog("[CANCELLED] Operation cancelled cleanly.");
                ShowToast(ToastTone.Warning, "Operation cancelled safely.");
            }
            catch (Exception ex)
            {
                DiagnosticsAndResilience.LogExceptionToDisk(statusTitle, ex);
                StudioFriendlyError friendly = DiagnosticsAndResilience.TranslateException(ex);
                AppendLog(String.Format("[ERROR] {0}: {1}", friendly.Title, friendly.Summary));
                if (!String.IsNullOrEmpty(friendly.Remediation)) AppendLog("[FIX] " + friendly.Remediation);
                ShowToast(ToastTone.Error, friendly.Title + " — " + friendly.Summary, 9000);
                MessageBox.Show(this, String.Format("{0}\r\n\r\nRecommended Action:\r\n{1}", friendly.Summary, friendly.Remediation),
                    friendly.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _elapsedUiTimer.Stop();
                if (_busyStopwatch != null) _busyStopwatch.Stop();
                if (_activeCts != null) { _activeCts.Dispose(); _activeCts = null; }
                _btnCancelActive.Enabled = false;
                SetProgress(0, "Ready.");
            }
        }

        private void SetProgress(int percent, string message)
        {
            SafeUi(() =>
            {
                _progressBar.Value = Math.Max(0, Math.Min(100, percent));
                _lblProgressStatus.Text = message ?? "";
            });
        }

        private void AppendLog(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return;
            DiagnosticsAndResilience.LogToDisk("UI", line.Trim());

            SafeUi(() =>
            {
                if (_rtbLog == null || _rtbLog.IsDisposed) return;
                string stamped = String.Format("[{0:HH:mm:ss}] {1}{2}", DateTime.Now, line.Trim(), Environment.NewLine);
                Color c = Color.FromArgb(203, 213, 225);
                if (line.IndexOf("[ERROR]", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("ERR:", StringComparison.OrdinalIgnoreCase) >= 0) c = AccentRed;
                else if (line.IndexOf("[FIX]", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("[WARN]", StringComparison.OrdinalIgnoreCase) >= 0) c = AccentAmber;
                else if (line.IndexOf("[SUCCESS]", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("[AUDIT]", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("[VERIFY]", StringComparison.OrdinalIgnoreCase) >= 0) c = AccentGreen;
                else if (line.IndexOf("[M365", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("[GRAPH]", StringComparison.OrdinalIgnoreCase) >= 0) c = TeamsIndigoLight;
                else if (line.IndexOf("[DISM", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("[USB", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("[UEFI]", StringComparison.OrdinalIgnoreCase) >= 0) c = AccentCyan;

                _rtbLog.SelectionStart = _rtbLog.TextLength;
                _rtbLog.SelectionLength = 0;
                _rtbLog.SelectionColor = c;
                _rtbLog.AppendText(stamped);
                _rtbLog.ScrollToCaret();
            });
        }

        private void SafeUi(Action action)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired) { try { this.BeginInvoke(action); } catch { } }
            else { action(); }
        }

        private static TableLayoutPanel CreateTwoColumnSplit(float leftPct, float rightPct)
        {
            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = BgCanvas, Margin = new Padding(0) };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, leftPct));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, rightPct));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            return split;
        }

        private static FlowLayoutPanel CreateActionToolbar()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Padding = new Padding(0, 0, 0, S(6)), Margin = new Padding(0) };
        }

        private FluentButton CreateFluentBtn(string text, ButtonTone tone, int logicalWidth, int logicalHeight, string tooltip = null)
        {
            var btn = new FluentButton { Text = text, Tone = tone, MinLogicalWidth = logicalWidth, Size = UiScale.Sz(logicalWidth, logicalHeight), Margin = new Padding(0, 0, S(8), S(4)) };
            btn.EnsureTextFits();
            if (!String.IsNullOrEmpty(tooltip) && _toolTip != null) _toolTip.SetToolTip(btn, tooltip);
            return btn;
        }

        private FluentToggle CreateSleekToggle(string text, bool defaultChecked, Color activeCol)
        {
            var t = new FluentToggle { Text = text, Checked = defaultChecked, ActiveColor = activeCol, Height = S(26), Dock = DockStyle.Top, Margin = UiScale.Pad(2, 1, 2, 1) };
            t.CheckedChanged += OnAnySettingChanged;
            return t;
        }

        private DataGridView CreateDarkGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Color.FromArgb(13, 19, 34),
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = BorderSubtle,
                EnableHeadersVisualStyles = false,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing
            };
            g.ColumnHeadersHeight = S(32);
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = BgHeader, ForeColor = TextMuted, Font = FontBold, SelectionBackColor = BgHeader, SelectionForeColor = TextMuted, Padding = UiScale.Pad(6, 2, 6, 2), WrapMode = DataGridViewTriState.False };
            g.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(16, 24, 42), ForeColor = TextPrimary, Font = new Font("Segoe UI", 8.8f), SelectionBackColor = Color.FromArgb(40, 56, 94), SelectionForeColor = Color.White, Padding = UiScale.Pad(6, 2, 6, 2) };
            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(20, 29, 49), ForeColor = TextPrimary, SelectionBackColor = Color.FromArgb(40, 56, 94), SelectionForeColor = Color.White };
            g.RowTemplate.Height = S(29);
            return g;
        }

        private Control CreateFieldCaption(string text)
        {
            return new Label { Text = text, ForeColor = TextMuted, UseMnemonic = false, Font = new Font("Segoe UI", 8.5f), AutoSize = true, Margin = UiScale.Pad(2, 4, 2, 2) };
        }

        private Control CreateSectionDivider(string title)
        {
            return new Label { Text = title, Font = FontKpiLabel, ForeColor = AccentCyan, UseMnemonic = false, AutoSize = true, Margin = UiScale.Pad(2, 10, 2, 4) };
        }

        private Panel CreateLabeledPanel(string labelText, out TextBox textBox)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = S(46), Margin = UiScale.Pad(3, 1, 3, 2) };
            var lbl = new Label { Text = labelText, ForeColor = TextMuted, UseMnemonic = false, Font = new Font("Segoe UI", 8.3f), Dock = DockStyle.Top, Height = S(18) };
            textBox = new TextBox { Dock = DockStyle.Top, BackColor = BgInput, ForeColor = TextPrimary, BorderStyle = BorderStyle.FixedSingle, Font = FontBody };
            p.Controls.Add(textBox);
            p.Controls.Add(lbl);
            return p;
        }

        private Panel WrapWithCaption(string labelText, Control child)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = S(46), Margin = UiScale.Pad(3, 1, 3, 2) };
            var lbl = new Label { Text = labelText, ForeColor = TextMuted, UseMnemonic = false, Font = new Font("Segoe UI", 8.3f), Dock = DockStyle.Top, Height = S(18) };
            child.Dock = DockStyle.Top;
            p.Controls.Add(child);
            p.Controls.Add(lbl);
            return p;
        }

        private ComboBox CreateStretchCombo(ComboBoxStyle style)
        {
            return new ComboBox { Dock = DockStyle.Top, DropDownStyle = style, BackColor = BgInput, ForeColor = TextPrimary, FlatStyle = FlatStyle.Flat, Font = FontBody, Margin = UiScale.Pad(3, 2, 3, 4) };
        }

        private static void AddGridSpanControl(TableLayoutPanel grid, Control c, ref int row, int colSpan = 2)
        {
            grid.RowCount = row + 1;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(c, 0, row);
            if (colSpan > 1) grid.SetColumnSpan(c, colSpan);
            row++;
        }

        private static void AddGridPair(TableLayoutPanel grid, Control left, Control right, ref int row)
        {
            grid.RowCount = row + 1;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(left, 0, row);
            grid.Controls.Add(right, 1, row);
            row++;
        }

        private static void OpenUrlSafe(string url)
        {
            if (String.IsNullOrWhiteSpace(url)) return;
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
        }

        private static void OpenExplorerPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return;
            try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + path + "\"", UseShellExecute = true }); } catch { }
        }
    }
}
