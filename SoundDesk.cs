using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace SoundDeskApp
{
    internal enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    internal enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IntPtr devices);
        void GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice endpoint);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice endpoint);
        void RegisterEndpointNotificationCallback(IntPtr client);
        void UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        void Activate(ref Guid iid, uint clsctx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        void OpenPropertyStore(uint access, out IntPtr properties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out uint state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr client);
        void UnregisterControlChangeNotify(IntPtr client);
        void GetChannelCount(out uint channelCount);
        void SetMasterVolumeLevel(float level, ref Guid eventContext);
        void SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        void GetMasterVolumeLevel(out float level);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float level, ref Guid eventContext);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        void GetChannelVolumeLevel(uint channel, out float level);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        void GetVolumeStepInfo(out uint step, out uint stepCount);
        void VolumeStepUp(ref Guid eventContext);
        void VolumeStepDown(ref Guid eventContext);
        void QueryHardwareSupport(out uint supportMask);
        void GetVolumeRange(out float minDb, out float maxDb, out float incrementDb);
    }

    internal sealed class AudioEndpoint
    {
        private readonly IAudioEndpointVolume volume;
        public readonly string Id;
        public readonly uint Channels;
        public float LeftBase { get; private set; }
        public float RightBase { get; private set; }

        private AudioEndpoint(IAudioEndpointVolume endpointVolume, string id)
        {
            volume = endpointVolume;
            Id = id;
            volume.GetChannelCount(out Channels);
            LeftBase = 1f;
            RightBase = 1f;
            if (Channels >= 2)
            {
                float left, right;
                volume.GetChannelVolumeLevelScalar(0, out left);
                volume.GetChannelVolumeLevelScalar(1, out right);
                LeftBase = left;
                RightBase = right;
            }
        }

        public static AudioEndpoint OpenDefault()
        {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice device;
            enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device);
            string id;
            device.GetId(out id);
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object instance;
            device.Activate(ref iid, 23, IntPtr.Zero, out instance);
            return new AudioEndpoint((IAudioEndpointVolume)instance, id);
        }

        public float GetMasterVolume()
        {
            float current;
            volume.GetMasterVolumeLevelScalar(out current);
            return current;
        }

        public bool GetMute()
        {
            bool current;
            volume.GetMute(out current);
            return current;
        }

        public void SetMasterVolume(float value)
        {
            Guid context = Guid.Empty;
            volume.SetMasterVolumeLevelScalar(Clamp(value, 0f, 1f), ref context);
        }

        public void SetMute(bool muted)
        {
            Guid context = Guid.Empty;
            volume.SetMute(muted, ref context);
        }

        public void CaptureBalanceBaseline()
        {
            if (Channels >= 2)
            {
                float left, right;
                volume.GetChannelVolumeLevelScalar(0, out left);
                volume.GetChannelVolumeLevelScalar(1, out right);
                LeftBase = left;
                RightBase = right;
            }
        }

        public void RestoreBalanceBaseline(float left, float right)
        {
            LeftBase = left;
            RightBase = right;
        }

        public void SetBalance(int balance)
        {
            if (Channels < 2) return;
            float left = 1f, right = 1f;
            if (balance < 0) right = (100f + balance) / 100f;
            if (balance > 0) left = (100f - balance) / 100f;
            Guid context = Guid.Empty;
            volume.SetChannelVolumeLevelScalar(0, Clamp(LeftBase * left, 0f, 1f), ref context);
            volume.SetChannelVolumeLevelScalar(1, Clamp(RightBase * right, 0f, 1f), ref context);
        }

        private static float Clamp(float value, float min, float max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    [Serializable]
    public sealed class UserSettings
    {
        public int Volume = -1;
        public int Balance = 0;
        public double Bass = 0;
        public double Mid = 0;
        public double Treble = 0;
        public bool Mono = false;
        public bool Muted = false;
        public string Preset = "Cân bằng";
        public string EndpointId = "";
        public float LeftBase = 1f;
        public float RightBase = 1f;
        public bool HasBalanceBase = false;
        public List<CustomPreset> CustomPresets = new List<CustomPreset>();
    }

    [Serializable]
    public sealed class CustomPreset
    {
        public string Name = "";
        public double Bass;
        public double Mid;
        public double Treble;
        public bool Mono;
    }

    internal static class SettingsStore
    {
        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SoundDesk");
        private static readonly string PathName = Path.Combine(Folder, "settings.xml");

        public static UserSettings Load()
        {
            try
            {
                if (File.Exists(PathName))
                {
                    XmlSerializer serializer = new XmlSerializer(typeof(UserSettings));
                    using (FileStream stream = File.OpenRead(PathName)) return (UserSettings)serializer.Deserialize(stream);
                }
            }
            catch { }
            return new UserSettings();
        }

        public static void Save(UserSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                XmlSerializer serializer = new XmlSerializer(typeof(UserSettings));
                using (FileStream stream = File.Create(PathName)) serializer.Serialize(stream, settings);
            }
            catch { }
        }
    }

    internal static class EqualizerApo
    {
        public const string DownloadUrl = "https://sourceforge.net/projects/equalizerapo/";
        public static string FindConfig()
        {
            string[] candidates = new string[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO", "config", "config.txt"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "EqualizerAPO", "config", "config.txt")
            };
            foreach (string path in candidates) if (File.Exists(path)) return path;
            return null;
        }

        public static void Apply(string configPath, UserSettings settings)
        {
            if (String.IsNullOrEmpty(configPath)) throw new InvalidOperationException("Chưa cài Equalizer APO.");
            string dir = Path.GetDirectoryName(configPath);
            string managedPath = Path.Combine(dir, "SoundDesk.txt");
            string backupPath = Path.Combine(dir, "config.txt.sounddesk.bak");
            string managedBackupPath = managedPath + ".sounddesk.bak";
            string bass = settings.Bass.ToString("0.0", CultureInfo.InvariantCulture);
            string mid = settings.Mid.ToString("0.0", CultureInfo.InvariantCulture);
            string treble = settings.Treble.ToString("0.0", CultureInfo.InvariantCulture);
            double maxBoost = Math.Max(0, Math.Max(settings.Bass, Math.Max(settings.Mid, settings.Treble)));
            string preamp = (-maxBoost).ToString("0.0", CultureInfo.InvariantCulture);
            List<string> lines = new List<string> {
                "# SoundDesk managed EQ settings.",
                "Preamp: " + preamp + " dB",
                "Filter: ON LS Fc 110 Hz Gain " + bass + " dB Q 0.70",
                "Filter: ON PK Fc 1000 Hz Gain " + mid + " dB Q 1.00",
                "Filter: ON HS Fc 8500 Hz Gain " + treble + " dB Q 0.70"
            };
            if (settings.Mono) lines.Add("Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R");
            if (File.Exists(managedPath) && !File.Exists(managedBackupPath)) File.Copy(managedPath, managedBackupPath);
            File.WriteAllText(managedPath, String.Join(Environment.NewLine, lines.ToArray()), new UTF8Encoding(false));

            string content = File.ReadAllText(configPath);
            if (!File.Exists(backupPath)) File.WriteAllText(backupPath, content, new UTF8Encoding(false));
            const string start = "# BEGIN SOUNDDESK";
            const string end = "# END SOUNDDESK";
            string block = start + Environment.NewLine + "Include: SoundDesk.txt" + Environment.NewLine + end;
            string pattern = "(?ms)^# BEGIN SOUNDDESK\\r?\\n.*?^# END SOUNDDESK(?:\\r?\\n)?";
            if (Regex.IsMatch(content, pattern)) content = Regex.Replace(content, pattern, block + Environment.NewLine);
            else content = content.TrimEnd() + Environment.NewLine + Environment.NewLine + block + Environment.NewLine;
            File.WriteAllText(configPath, content, new UTF8Encoding(false));
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly Color bg = Color.FromArgb(16, 17, 22);
        private readonly Color card = Color.FromArgb(26, 28, 36);
        private readonly Color green = Color.FromArgb(114, 224, 176);
        private readonly UserSettings settings;
        private AudioEndpoint endpoint;
        private string apoConfig;
        private bool busy;
        private bool muted;
        private TrackBar volumeBar, balanceBar, bassBar, midBar, trebleBar;
        private Label volumeValue, balanceValue, statusLabel, presetStatus;
        private Button muteButton;
        private CheckBox monoCheck;
        private ComboBox customList;
        private TextBox customName;
        private System.Media.SoundPlayer testPlayer;
        private MemoryStream testAudio;

        private sealed class Preset
        {
            public string Name, Description;
            public double Bass, Mid, Treble;
            public Preset(string name, string description, double bass, double mid, double treble)
            { Name = name; Description = description; Bass = bass; Mid = mid; Treble = treble; }
        }

        private readonly Preset[] presets = new Preset[] {
            new Preset("Cân bằng", "Chất âm tự nhiên", 0, 0, 0),
            new Preset("Nghe nhạc", "Âm ấm, đầy đặn", 3, 0, 2),
            new Preset("Bass dày", "Tăng tiếng trầm", 6, 0, 1),
            new Preset("Rõ giọng", "Lời nói nổi bật", -1, 4, 2),
            new Preset("Phim", "Dày và sáng", 3, 1, 2),
            new Preset("Nghe đêm", "Dịu ở âm lượng nhỏ", -2, 2, 0)
        };

        public MainForm()
        {
            settings = SettingsStore.Load();
            Text = "SoundDesk — chỉnh âm thanh Windows";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(780, 680);
            Size = new Size(940, 790);
            BackColor = bg;
            ForeColor = Color.FromArgb(241, 242, 245);
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            try
            {
                endpoint = AudioEndpoint.OpenDefault();
                if (settings.Volume < 0) settings.Volume = (int)Math.Round(endpoint.GetMasterVolume() * 100);
                if (settings.EndpointId != endpoint.Id || !settings.HasBalanceBase)
                {
                    settings.EndpointId = endpoint.Id;
                    settings.LeftBase = endpoint.LeftBase;
                    settings.RightBase = endpoint.RightBase;
                    settings.HasBalanceBase = true;
                }
                else
                {
                    endpoint.RestoreBalanceBaseline(settings.LeftBase, settings.RightBase);
                }
                apoConfig = EqualizerApo.FindConfig();
            }
            catch (Exception ex)
            {
                Shown += delegate { MessageBox.Show("Không đọc được thiết bị phát mặc định của Windows. Hãy kiểm tra loa đang được kết nối.\r\n\r\n" + ex.Message, "SoundDesk", MessageBoxButtons.OK, MessageBoxIcon.Error); Close(); };
                return;
            }
            BuildUi();
            LoadSettingsToControls();
            Shown += delegate { ApplyVolume(); ApplyMute(); ApplyBalance(); if (apoConfig != null) ApplyEq(false); };
            FormClosing += delegate { StoreSettings(); };
        }

        private void BuildUi()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(26, 20, 26, 16);
            root.BackColor = bg;
            root.ColumnCount = 1;
            root.RowCount = 5;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            Controls.Add(root);

            Panel header = new Panel { Dock = DockStyle.Fill, BackColor = bg };
            Label brand = new Label { Text = "SOUNDDESK", ForeColor = green, Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Location = new Point(0, 2) };
            Label title = new Label { Text = "Âm thanh theo cách của bạn", ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 22, FontStyle.Bold), AutoSize = true, Location = new Point(0, 24) };
            Label subtitle = new Label { Text = "Đầu ra Windows mặc định · loa jack 3.5 mm", ForeColor = Color.FromArgb(156, 162, 175), AutoSize = true, Location = new Point(2, 59) };
            header.Controls.Add(brand); header.Controls.Add(title); header.Controls.Add(subtitle);
            statusLabel = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, ForeColor = Color.FromArgb(243, 201, 105), Font = new Font("Segoe UI", 9f), Size = new Size(300, 50), Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(560, 19) };
            header.Controls.Add(statusLabel);
            root.Controls.Add(header, 0, 0);

            Panel volumeCard = MakeCard();
            volumeCard.Margin = new Padding(0, 4, 0, 7);
            Label volumeTitle = MakeLabel("ÂM LƯỢNG", 10, true, Color.FromArgb(156, 162, 175)); volumeTitle.Location = new Point(17, 15);
            volumeBar = MakeTrack(0, 100, 10); volumeBar.Location = new Point(125, 24); volumeBar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top; volumeBar.Size = new Size(600, 42);
            volumeValue = MakeLabel("50%", 14, true, Color.White); volumeValue.TextAlign = ContentAlignment.MiddleRight; volumeValue.Size = new Size(68, 28); volumeValue.Location = new Point(742, 25); volumeValue.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            muteButton = MakeButton("Tắt tiếng", 100, 31); muteButton.Location = new Point(14, 47); muteButton.Click += delegate { muted = !muted; ApplyMute(); };
            volumeCard.Controls.Add(volumeTitle); volumeCard.Controls.Add(volumeBar); volumeCard.Controls.Add(volumeValue); volumeCard.Controls.Add(muteButton);
            volumeBar.ValueChanged += delegate { if (!busy) { volumeValue.Text = volumeBar.Value.ToString() + "%"; ApplyVolume(); StoreSettings(); } };
            root.Controls.Add(volumeCard, 0, 1);

            Panel balanceCard = MakeCard();
            balanceCard.Margin = new Padding(0, 4, 0, 8);
            Label balanceTitle = MakeLabel("BALANCE", 10, true, Color.FromArgb(156, 162, 175)); balanceTitle.Location = new Point(17, 18);
            Label balanceHint = MakeLabel("Trái / phải", 9, false, Color.FromArgb(115, 121, 135)); balanceHint.Location = new Point(17, 40);
            Label left = MakeLabel("L", 10, true, Color.FromArgb(156, 162, 175)); left.Location = new Point(125, 13);
            Label right = MakeLabel("R", 10, true, Color.FromArgb(156, 162, 175)); right.Anchor = AnchorStyles.Top | AnchorStyles.Right; right.TextAlign = ContentAlignment.TopRight; right.Size = new Size(28, 20); right.Location = new Point(700, 13);
            balanceBar = MakeTrack(-100, 100, 25); balanceBar.Location = new Point(125, 29); balanceBar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top; balanceBar.Size = new Size(600, 40);
            balanceValue = MakeLabel("Giữa", 10, true, Color.White); balanceValue.TextAlign = ContentAlignment.MiddleRight; balanceValue.Size = new Size(80, 28); balanceValue.Location = new Point(735, 27); balanceValue.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            balanceBar.ValueChanged += delegate { if (!busy) { UpdateBalanceText(); ApplyBalance(); StoreSettings(); } };
            balanceCard.Controls.Add(balanceTitle); balanceCard.Controls.Add(balanceHint); balanceCard.Controls.Add(left); balanceCard.Controls.Add(right); balanceCard.Controls.Add(balanceBar); balanceCard.Controls.Add(balanceValue);
            root.Controls.Add(balanceCard, 0, 2);

            TabControl tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10f), Padding = new Point(15, 8) };
            TabPage presetTab = new TabPage("MẪU CÓ SẴN") { BackColor = bg, ForeColor = Color.White, Padding = new Padding(10) };
            TabPage manualTab = new TabPage("TỰ CHỈNH") { BackColor = bg, ForeColor = Color.White, Padding = new Padding(10) };
            tabs.TabPages.Add(presetTab); tabs.TabPages.Add(manualTab);
            root.Controls.Add(tabs, 0, 3);
            BuildPresets(presetTab);
            BuildManual(manualTab);

            Label footer = new Label { Dock = DockStyle.Fill, Text = "Âm lượng và balance điều khiển thiết bị phát mặc định của Windows.", ForeColor = Color.FromArgb(115, 121, 135), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5f) };
            root.Controls.Add(footer, 0, 4);
        }

        private void BuildPresets(TabPage page)
        {
            Label heading = new Label { Text = "Chọn chất âm", Font = new Font("Segoe UI Semibold", 18, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Location = new Point(8, 9) };
            Label hint = new Label { Text = "Bấm một mẫu để áp dụng ngay.", ForeColor = Color.FromArgb(156, 162, 175), AutoSize = true, Location = new Point(10, 43) };
            page.Controls.Add(heading); page.Controls.Add(hint);
            presetStatus = new Label { AutoSize = false, Text = "", ForeColor = Color.FromArgb(243, 201, 105), Location = new Point(10, 69), Size = new Size(650, 26) };
            page.Controls.Add(presetStatus);
            FlowLayoutPanel cards = new FlowLayoutPanel { Location = new Point(8, 101), Size = new Size(805, 245), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = true, BackColor = bg, AutoScroll = false };
            foreach (Preset preset in presets)
            {
                Button b = MakeButton(preset.Name + Environment.NewLine + preset.Description, 245, 87);
                b.Margin = new Padding(0, 0, 12, 12);
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Click += delegate { ApplyPreset(preset); };
                cards.Controls.Add(b);
            }
            page.Controls.Add(cards);
            Button testL = MakeButton("Thử loa trái", 118, 37); testL.Location = new Point(8, 365); testL.Click += delegate { PlaySpeakerTest(true); };
            Button testR = MakeButton("Thử loa phải", 118, 37); testR.Location = new Point(135, 365); testR.Click += delegate { PlaySpeakerTest(false); };
            Button openSound = MakeButton("Cài đặt âm thanh Windows", 200, 37); openSound.Location = new Point(262, 365); openSound.Click += delegate { Process.Start("ms-settings:sound"); };
            page.Controls.Add(testL); page.Controls.Add(testR); page.Controls.Add(openSound);
        }

        private void BuildManual(TabPage page)
        {
            Label heading = new Label { Text = "Chỉnh âm theo ý bạn", Font = new Font("Segoe UI Semibold", 18, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Location = new Point(8, 9) };
            Label hint = new Label { Text = "Bass, Mid và Treble cần Equalizer APO để tác động lên âm thanh toàn hệ thống.", ForeColor = Color.FromArgb(156, 162, 175), AutoSize = true, Location = new Point(10, 43) };
            page.Controls.Add(heading); page.Controls.Add(hint);
            bassBar = AddEqRow(page, "BASS", 72, Color.FromArgb(231, 184, 90));
            midBar = AddEqRow(page, "MID / GIỌNG", 143, green);
            trebleBar = AddEqRow(page, "TREBLE", 214, Color.FromArgb(117, 185, 245));
            monoCheck = new CheckBox { Text = "Mono (trộn hai kênh)", ForeColor = Color.FromArgb(212, 215, 223), AutoSize = true, Location = new Point(10, 292), BackColor = bg };
            monoCheck.CheckedChanged += delegate { if (!busy) { settings.Mono = monoCheck.Checked; ApplyEq(true); StoreSettings(); } };
            page.Controls.Add(monoCheck);
            Button install = MakeButton("Tải / cài Equalizer APO", 200, 38); install.Location = new Point(10, 333); install.Click += delegate { Process.Start(EqualizerApo.DownloadUrl); };
            Button restartAdmin = MakeButton("Mở SoundDesk bằng quyền quản trị", 255, 38); restartAdmin.Location = new Point(222, 333); restartAdmin.Click += delegate { RestartAsAdmin(); };
            Button reset = MakeButton("Đặt lại", 105, 38); reset.Location = new Point(488, 333); reset.Click += delegate { ResetDefaults(); };
            page.Controls.Add(install); page.Controls.Add(restartAdmin); page.Controls.Add(reset);
            customName = new TextBox { Width = 190, Location = new Point(10, 391), BackColor = Color.FromArgb(32, 35, 44), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Font = Font };
            customList = new ComboBox { Width = 190, Location = new Point(211, 391), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(32, 35, 44), ForeColor = Color.White, Font = Font };
            Button save = MakeButton("Lưu mẫu riêng", 125, 33); save.Location = new Point(412, 389); save.Click += delegate { SaveCustomPreset(); };
            Button apply = MakeButton("Dùng mẫu", 105, 33); apply.Location = new Point(546, 389); apply.Click += delegate { ApplyCustomPreset(); };
            page.Controls.Add(customName); page.Controls.Add(customList); page.Controls.Add(save); page.Controls.Add(apply);
        }

        private TrackBar AddEqRow(Control parent, string labelText, int top, Color color)
        {
            Label label = MakeLabel(labelText, 10, true, color); label.Location = new Point(10, top + 14); label.Size = new Size(112, 24);
            TrackBar bar = MakeTrack(-12, 12, 3); bar.TickFrequency = 3; bar.SmallChange = 1; bar.LargeChange = 2; bar.Location = new Point(125, top); bar.Size = new Size(610, 48); bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Label value = MakeLabel("0.0 dB", 10, true, Color.White); value.Name = labelText.Replace(" ", "") + "Value"; value.TextAlign = ContentAlignment.MiddleRight; value.Location = new Point(741, top + 10); value.Size = new Size(70, 25); value.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bar.ValueChanged += delegate { if (!busy) { value.Text = bar.Value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB"; UpdateEqFromControls(); } };
            parent.Controls.Add(label); parent.Controls.Add(bar); parent.Controls.Add(value);
            return bar;
        }

        private Panel MakeCard() { return new Panel { BackColor = card, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(10) }; }
        private Label MakeLabel(string text, float size, bool bold, Color color)
        { return new Label { Text = text, AutoSize = true, ForeColor = color, Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular) }; }
        private TrackBar MakeTrack(int min, int max, int tick)
        { return new TrackBar { Minimum = min, Maximum = max, TickFrequency = tick, TickStyle = TickStyle.BottomRight, BackColor = card, ForeColor = green, AutoSize = false, Height = 42, LargeChange = tick, SmallChange = 1 }; }
        private Button MakeButton(string text, int width, int height)
        {
            return new Button { Text = text, Width = width, Height = height, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(37, 40, 50), ForeColor = Color.FromArgb(241, 242, 245), Font = new Font("Segoe UI", 9.5f), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
        }

        private void LoadSettingsToControls()
        {
            busy = true;
            volumeBar.Value = Clamp(settings.Volume, 0, 100);
            balanceBar.Value = Clamp(settings.Balance, -100, 100);
            bassBar.Value = Clamp((int)Math.Round(settings.Bass), -12, 12);
            midBar.Value = Clamp((int)Math.Round(settings.Mid), -12, 12);
            trebleBar.Value = Clamp((int)Math.Round(settings.Treble), -12, 12);
            muted = settings.Muted;
            monoCheck.Checked = settings.Mono;
            volumeValue.Text = volumeBar.Value.ToString() + "%";
            UpdateBalanceText();
            muteButton.Text = muted ? "Bật tiếng" : "Tắt tiếng";
            customList.Items.Clear();
            foreach (CustomPreset item in settings.CustomPresets) customList.Items.Add(item.Name);
            if (customList.Items.Count > 0) customList.SelectedIndex = 0;
            busy = false;
            UpdateApoStatus();
        }

        private void UpdateApoStatus()
        {
            if (apoConfig == null)
            {
                statusLabel.Text = "EQ chưa sẵn sàng\r\nCài Equalizer APO để dùng Bass / Mid / Treble";
                statusLabel.ForeColor = Color.FromArgb(243, 201, 105);
                presetStatus.Text = "Mẫu chất âm sẽ cần Equalizer APO; âm lượng và balance đang dùng được.";
                bassBar.Enabled = false; midBar.Enabled = false; trebleBar.Enabled = false; monoCheck.Enabled = false;
            }
            else
            {
                statusLabel.Text = "Đã tìm thấy cấu hình Equalizer APO\r\nKiểm tra APO đã chọn đúng loa";
                statusLabel.ForeColor = green;
                presetStatus.Text = "";
                bassBar.Enabled = true; midBar.Enabled = true; trebleBar.Enabled = true; monoCheck.Enabled = true;
            }
        }

        private void ApplyVolume()
        {
            try { endpoint.SetMasterVolume(volumeBar.Value / 100f); }
            catch (Exception ex) { ShowAudioError(ex); }
        }
        private void ApplyMute()
        {
            try { endpoint.SetMute(muted); muteButton.Text = muted ? "Bật tiếng" : "Tắt tiếng"; StoreSettings(); }
            catch (Exception ex) { ShowAudioError(ex); }
        }
        private void ApplyBalance()
        {
            try { endpoint.SetBalance(balanceBar.Value); }
            catch (Exception ex) { ShowAudioError(ex); }
        }
        private void ShowAudioError(Exception ex)
        {
            statusLabel.Text = "Windows không áp dụng được thay đổi âm thanh.";
            statusLabel.ForeColor = Color.FromArgb(240, 120, 120);
            ToolTip tip = new ToolTip(); tip.SetToolTip(statusLabel, ex.Message);
        }
        private void UpdateBalanceText()
        {
            if (balanceBar.Value < -1) balanceValue.Text = "Trái " + Math.Abs(balanceBar.Value) + "%";
            else if (balanceBar.Value > 1) balanceValue.Text = "Phải " + balanceBar.Value + "%";
            else balanceValue.Text = "Giữa";
        }
        private void UpdateEqFromControls()
        {
            settings.Bass = bassBar.Value; settings.Mid = midBar.Value; settings.Treble = trebleBar.Value; settings.Mono = monoCheck.Checked;
            settings.Preset = "Tự chỉnh";
            ApplyEq(true); StoreSettings();
        }
        private void ApplyEq(bool showErrors)
        {
            if (apoConfig == null)
            {
                UpdateApoStatus();
                return;
            }
            try
            {
                EqualizerApo.Apply(apoConfig, settings);
                statusLabel.Text = "Đã cập nhật cấu hình EQ\r\nĐầu ra mặc định của Windows";
                statusLabel.ForeColor = green;
                presetStatus.Text = "";
            }
            catch (UnauthorizedAccessException)
            {
                statusLabel.Text = "Không ghi được cấu hình EQ.\r\nMở lại app bằng quyền quản trị.";
                statusLabel.ForeColor = Color.FromArgb(240, 120, 120);
                presetStatus.Text = "Nhấn 'Mở SoundDesk bằng quyền quản trị' để áp dụng EQ.";
                if (showErrors) MessageBox.Show("Equalizer APO được cài trong Program Files nên cần quyền quản trị để cập nhật bộ lọc. Bấm nút 'Mở SoundDesk bằng quyền quản trị' rồi chỉnh lại.", "SoundDesk", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                statusLabel.Text = "Không áp dụng được EQ.";
                statusLabel.ForeColor = Color.FromArgb(240, 120, 120);
                presetStatus.Text = ex.Message;
                if (showErrors) MessageBox.Show("Không áp dụng được EQ: " + ex.Message, "SoundDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyPreset(Preset preset)
        {
            if (apoConfig == null)
            {
                MessageBox.Show("Để các mẫu chất âm tác động lên mọi ứng dụng, hãy cài Equalizer APO và chọn đúng đầu ra loa jack 3.5 mm khi cài. Âm lượng và balance vẫn chỉnh trực tiếp được.", "Cần cài Equalizer APO", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            busy = true;
            bassBar.Value = (int)Math.Round(preset.Bass); midBar.Value = (int)Math.Round(preset.Mid); trebleBar.Value = (int)Math.Round(preset.Treble);
            settings.Bass = preset.Bass; settings.Mid = preset.Mid; settings.Treble = preset.Treble; settings.Preset = preset.Name;
            busy = false;
            ApplyEq(true); StoreSettings();
        }
        private void SaveCustomPreset()
        {
            string name = customName.Text.Trim();
            if (name.Length == 0) { MessageBox.Show("Nhập tên mẫu trước khi lưu.", "SoundDesk", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            settings.CustomPresets.RemoveAll(delegate(CustomPreset p) { return String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase); });
            settings.CustomPresets.Add(new CustomPreset { Name = name, Bass = settings.Bass, Mid = settings.Mid, Treble = settings.Treble, Mono = settings.Mono });
            customList.Items.Clear(); foreach (CustomPreset p in settings.CustomPresets) customList.Items.Add(p.Name);
            customList.SelectedItem = name; StoreSettings();
        }
        private void ApplyCustomPreset()
        {
            if (customList.SelectedItem == null) return;
            foreach (CustomPreset p in settings.CustomPresets)
                if (p.Name == customList.SelectedItem.ToString())
                {
                    ApplyPreset(new Preset(p.Name, "Mẫu riêng", p.Bass, p.Mid, p.Treble));
                    busy = true; monoCheck.Checked = p.Mono; busy = false; settings.Mono = p.Mono; ApplyEq(true); StoreSettings(); return;
                }
        }
        private void ResetDefaults()
        {
            busy = true; balanceBar.Value = 0; bassBar.Value = 0; midBar.Value = 0; trebleBar.Value = 0; monoCheck.Checked = false; busy = false;
            settings.Balance = 0; settings.Bass = 0; settings.Mid = 0; settings.Treble = 0; settings.Mono = false; settings.Preset = "Cân bằng";
            volumeBar.Value = 50; settings.Volume = 50; muted = false; settings.Muted = false;
            UpdateBalanceText(); ApplyVolume(); ApplyMute(); ApplyBalance(); ApplyEq(false); StoreSettings();
        }
        private void StoreSettings()
        {
            if (volumeBar != null) settings.Volume = volumeBar.Value;
            if (balanceBar != null) settings.Balance = balanceBar.Value;
            if (bassBar != null) settings.Bass = bassBar.Value;
            if (midBar != null) settings.Mid = midBar.Value;
            if (trebleBar != null) settings.Treble = trebleBar.Value;
            if (monoCheck != null) settings.Mono = monoCheck.Checked;
            settings.Muted = muted;
            if (endpoint != null)
            {
                settings.EndpointId = endpoint.Id;
                settings.LeftBase = endpoint.LeftBase; settings.RightBase = endpoint.RightBase; settings.HasBalanceBase = true;
            }
            SettingsStore.Save(settings);
        }
        private void RestartAsAdmin()
        {
            try
            {
                StoreSettings();
                ProcessStartInfo info = new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true };
                Process.Start(info); Close();
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        private void PlaySpeakerTest(bool leftOnly)
        {
            try
            {
                int rate = 44100, count = 11025, dataBytes = count * 4;
                if (testPlayer != null) { testPlayer.Stop(); testPlayer.Dispose(); }
                if (testAudio != null) testAudio.Dispose();
                testAudio = new MemoryStream();
                using (BinaryWriter writer = new BinaryWriter(testAudio, Encoding.UTF8, true))
                {
                    writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + dataBytes); writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                    writer.Write(Encoding.ASCII.GetBytes("fmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)2); writer.Write(rate); writer.Write(rate * 4); writer.Write((short)4); writer.Write((short)16);
                    writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(dataBytes);
                    for (int i = 0; i < count; i++)
                    {
                        short sample = (short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 4500);
                        writer.Write(leftOnly ? sample : (short)0); writer.Write(leftOnly ? (short)0 : sample);
                    }
                    writer.Flush(); testAudio.Position = 0;
                }
                testPlayer = new System.Media.SoundPlayer(testAudio); testPlayer.Play();
                Timer timer = new Timer { Interval = 400 }; timer.Tick += delegate { testPlayer.Stop(); testPlayer.Dispose(); testPlayer = null; testAudio.Dispose(); testAudio = null; timer.Stop(); timer.Dispose(); }; timer.Start();
            }
            catch (Exception ex) { MessageBox.Show("Không thể phát thử âm thanh: " + ex.Message, "SoundDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        private static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && String.Equals(args[0], "--probe", StringComparison.OrdinalIgnoreCase))
            {
                string resultPath = Path.Combine(Path.GetTempPath(), "SoundDesk-audio-probe.txt");
                try
                {
                    AudioEndpoint endpoint = AudioEndpoint.OpenDefault();
                    float before = endpoint.GetMasterVolume();
                    endpoint.SetMasterVolume(before);
                    endpoint.SetBalance(0);
                    File.WriteAllText(resultPath, "OK; channels=" + endpoint.Channels + "; volume=" + Math.Round(before * 100) + "%; endpoint=" + endpoint.Id);
                }
                catch (Exception ex) { File.WriteAllText(resultPath, "ERROR; " + ex.ToString()); Environment.ExitCode = 1; }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
