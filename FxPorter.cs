// BO2 -> BO3 FX Porter
// Pick a Black Ops 2 fastfile, tick fx, and export them ready for Black Ops 3:
// .efx files, PNG images and one shared GDT, in a folder laid out like the BO3 install.
// Uses OpenAssetTools' Unlinker.exe (with --asset-list and PNG output) to read the fastfiles.
// Written for the C# 5 compiler that ships with .NET Framework 4.x (build.bat).
// License: GPL-3.0, same as OpenAssetTools.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FxPorter
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(18, 19, 22);
        public static readonly Color Panel = Color.FromArgb(26, 27, 31);
        public static readonly Color Field = Color.FromArgb(14, 15, 18);
        public static readonly Color Border = Color.FromArgb(48, 50, 56);
        public static readonly Color Text = Color.FromArgb(230, 231, 234);
        public static readonly Color Muted = Color.FromArgb(150, 155, 163);
        public static readonly Color Chip = Color.FromArgb(36, 38, 43);
        public static readonly Color ChipOn = Color.FromArgb(232, 233, 236);
        public static readonly Color Accent = Color.FromArgb(232, 233, 236);

        public static Button Button(string text, bool primary)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? Accent : Chip, ForeColor = primary ? Bg : Text,
                Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 8, 0)
            };
            b.FlatAppearance.BorderColor = primary ? Accent : Border;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        public static TextBox Box(string text)
        {
            return new TextBox { Text = text, BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 8) };
        }

        public static Label Label(string text, bool muted)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = muted ? Muted : Text, Margin = new Padding(0, 4, 0, 0) };
        }
    }

    internal class Settings
    {
        public string Exe = "", Zone = "", Bo3 = "", Out = "", ExtraFf = "common_zm.ff", Prefix = "t6_";

        private static string FilePath { get { return Path.Combine(Application.StartupPath, "FxPorter.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            s.Exe = Path.Combine(Application.StartupPath, "Unlinker.exe");
            var oatExe = Path.GetFullPath(Path.Combine(Application.StartupPath, @"..\..\build\bin\Release_x64\Unlinker.exe"));
            if (!File.Exists(s.Exe) && File.Exists(oatExe)) s.Exe = oatExe;
            s.Out = Path.Combine(Application.StartupPath, "output");
            s.Zone = Guess(@"steamapps\common\Call of Duty Black Ops II\zone\all", null);
            s.Bo3 = Guess(@"steamapps\common\Call of Duty Black Ops III", @"source_data\black_ops_3_fx.gdt");
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var i = line.IndexOf('=');
                        if (i <= 0) continue;
                        var k = line.Substring(0, i).Trim(); var v = line.Substring(i + 1).Trim();
                        if (k == "exe") s.Exe = v; else if (k == "zone") s.Zone = v; else if (k == "bo3") s.Bo3 = v;
                        else if (k == "out") s.Out = v; else if (k == "extraff") s.ExtraFf = v; else if (k == "prefix") s.Prefix = v;
                    }
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(FilePath, new[] { "exe=" + Exe, "zone=" + Zone, "bo3=" + Bo3, "out=" + Out, "extraff=" + ExtraFf, "prefix=" + Prefix });
            }
            catch (Exception) { }
        }

        private static string Guess(string tail, string mustHave)
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed) continue;
                    var root = drive.RootDirectory.FullName;
                    foreach (var p in new[] { Path.Combine(root, @"Program Files (x86)\Steam\" + tail), Path.Combine(root, @"SteamLibrary\" + tail), Path.Combine(root, @"Steam\" + tail) })
                        if (Directory.Exists(p) && (mustHave == null || File.Exists(Path.Combine(p, mustHave)))) return p;
                }
                catch (Exception) { }
            }
            return "";
        }
    }

    internal class MainForm : Form
    {
        private readonly Settings settings = Settings.Load();
        private readonly List<string> fxAll = new List<string>();
        private readonly HashSet<string> ticked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<string> shown = new List<string>();
        private string[] ffFiles = new string[0];
        private string currentFf, listedFf;
        private bool busy, filling;

        private TextBox tExe, tZone, tBo3, tOut, tExtra, tPrefix, tFfSearch, tSearch, tLog;
        private ListBox lFf;
        private ListView lv;
        private FlowLayoutPanel chips;
        private Button bLoad, bExport, bAll, bNone, bOpen, bRefresh;
        private Label lStatus, lSel;

        public MainForm()
        {
            Text = "BO2 to BO3 FX Porter - by MrLednor";
            Width = 1240; Height = 860; MinimumSize = new Size(960, 640);
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            BuildUi();
            Shown += delegate { ScanFf(); };
            FormClosing += delegate { SaveSettings(); };
        }

        // ---------------- UI ----------------
        private void BuildUi()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, BackColor = Theme.Bg };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            // header
            var header = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(14, 10, 14, 8) };
            var title = new Label { Text = "BO2 \u2192 BO3 FX Porter", AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), ForeColor = Theme.Text, Dock = DockStyle.Left };
            var byLine = new Label { Text = "by MrLednor", AutoSize = true, Font = new Font("Segoe UI", 10f), ForeColor = Theme.Muted, Dock = DockStyle.Left, Padding = new Padding(8, 7, 0, 0) };
            var logo = LoadLogo();
            // docked Left controls are laid out last-added first, so add right-most first
            header.Controls.Add(byLine); header.Controls.Add(title);
            if (logo != null)
            {
                header.Controls.Add(new Panel { Width = 10, Dock = DockStyle.Left, BackColor = Theme.Bg });
                header.Controls.Add(new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Width = 38, Dock = DockStyle.Left });
            }
            bOpen = Theme.Button("Open export folder", false);
            bOpen.Click += delegate
            {
                var p = Path.Combine(tOut.Text.Trim(), "bo3_fx_package");
                if (!Directory.Exists(p)) p = tOut.Text.Trim();
                if (Directory.Exists(p)) Process.Start("explorer.exe", "\"" + p + "\""); else SetStatus("Folder does not exist yet: " + p);
            };
            root.Controls.Add(header, 0, 0); root.SetColumnSpan(header, 2);

            lStatus = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Padding = new Padding(14, 7, 14, 0), Text = "Pick a fastfile.", BackColor = Theme.Panel };
            root.Controls.Add(lStatus, 0, 1); root.SetColumnSpan(lStatus, 2);

            // left column
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12, 12, 6, 12), BackColor = Theme.Bg };
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(left, 0, 2);

            var set = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = Theme.Panel, Padding = new Padding(12, 10, 12, 6), Margin = new Padding(0, 0, 0, 12) };
            set.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            set.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var setTitle = new Label { Text = "Settings", AutoSize = true, Font = new Font("Segoe UI Semibold", 10.5f), ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 6) };
            set.Controls.Add(setTitle); set.SetColumnSpan(setTitle, 2);
            tExe = PathRow(set, "Unlinker.exe", settings.Exe, true);
            tZone = PathRow(set, "BO2 zone folder", settings.Zone, false);
            tBo3 = PathRow(set, "BO3 folder", settings.Bo3, false);
            tOut = PathRow(set, "Output folder", settings.Out, false);
            tExtra = TextRow(set, "Also search these fastfiles", settings.ExtraFf);
            tPrefix = TextRow(set, "Name prefix", settings.Prefix);
            var note = Theme.Label("These are remembered on this computer.", true);
            set.Controls.Add(note); set.SetColumnSpan(note, 2);
            tZone.Leave += delegate { SaveSettings(); ScanFf(); };
            left.Controls.Add(set, 0, 0);

            var ff = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, BackColor = Theme.Bg };
            ff.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ff.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ff.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            ff.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            ff.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            ff.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var ffTitle = new Label { Text = "Fastfile", AutoSize = true, Font = new Font("Segoe UI Semibold", 10.5f), ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 6) };
            ff.Controls.Add(ffTitle, 0, 0); ff.SetColumnSpan(ffTitle, 2);
            tFfSearch = Theme.Box(""); tFfSearch.Margin = new Padding(0, 0, 8, 8);
            tFfSearch.TextChanged += delegate { RenderFf(); };
            bRefresh = Theme.Button("Refresh", false);
            bRefresh.Click += delegate { SaveSettings(); ScanFf(); };
            ff.Controls.Add(tFfSearch, 0, 1); ff.Controls.Add(bRefresh, 1, 1);
            lFf = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            lFf.SelectedIndexChanged += delegate
            {
                currentFf = lFf.SelectedItem as string;
                bLoad.Enabled = !busy && currentFf != null;
                if (currentFf != null) SetStatus("Selected " + currentFf + ". Press Load fx list.");
            };
            lFf.DoubleClick += delegate { if (bLoad.Enabled) LoadList(); };
            ff.Controls.Add(lFf, 0, 2); ff.SetColumnSpan(lFf, 2);
            bLoad = Theme.Button("Load fx list", true); bLoad.Dock = DockStyle.Fill; bLoad.Margin = new Padding(0, 8, 0, 0); bLoad.Enabled = false;
            bLoad.Click += delegate { LoadList(); };
            ff.Controls.Add(bLoad, 0, 3); ff.SetColumnSpan(bLoad, 2);
            left.Controls.Add(ff, 0, 1);

            // right column
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(6, 12, 12, 12), BackColor = Theme.Bg };
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
            root.Controls.Add(right, 1, 2);

            tSearch = Theme.Box(""); tSearch.Margin = new Padding(0, 0, 0, 10);
            tSearch.TextChanged += delegate { Filter(); };
            var cue = Theme.Label("Search fx by name (several words = all must match)", true); cue.Margin = new Padding(0, 0, 0, 4);
            var searchWrap = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, BackColor = Theme.Bg };
            searchWrap.Controls.Add(cue); searchWrap.Controls.Add(tSearch);
            right.Controls.Add(searchWrap, 0, 0);

            chips = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, 8) };
            right.Controls.Add(chips, 0, 1);

            lv = new ListView
            {
                Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle
            };
            lv.Columns.Add("fx", 900);
            lv.Resize += delegate { if (lv.Columns.Count > 0) lv.Columns[0].Width = Math.Max(200, lv.ClientSize.Width - 4); };
            lv.ItemChecked += (s, e) =>
            {
                if (filling) return;
                var n = (string)e.Item.Tag;
                if (e.Item.Checked) ticked.Add(n); else ticked.Remove(n);
                RenderSel();
            };
            right.Controls.Add(lv, 0, 2);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = Theme.Bg, Padding = new Padding(0, 10, 0, 10) };
            bAll = Theme.Button("Tick all shown", false);
            bAll.Click += delegate { foreach (var n in shown) ticked.Add(n); Filter(); };
            bNone = Theme.Button("Clear ticks", false);
            bNone.Click += delegate { ticked.Clear(); Filter(); };
            bExport = Theme.Button("Export ticked FX for BO3", true); bExport.Enabled = false;
            bExport.Font = new Font(Font, FontStyle.Bold);
            bExport.Click += delegate { Export(); };
            lSel = Theme.Label("", true); lSel.Margin = new Padding(6, 8, 0, 0);
            var bFxEd = Theme.Button("FX Editor", false);
            bFxEd.Click += delegate { SaveSettings(); FxEditorServer.Open(tBo3.Text.Trim()); SetStatus("FX Editor opened in your browser (BO3 folder)."); };
            var bFxView = Theme.Button("View exported FX", false);
            bFxView.Click += delegate { var p = Path.Combine(tOut.Text.Trim(), "bo3_fx_package"); FxEditorServer.Open(p); SetStatus("FX Editor opened in your browser (export folder)."); };
            bar.Controls.AddRange(new Control[] { bAll, bNone, bExport, bOpen, bFxEd, bFxView, lSel });
            right.Controls.Add(bar, 0, 3);

            tLog = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Font = new Font("Consolas", 9f), BackColor = Theme.Field, ForeColor = Theme.Muted, BorderStyle = BorderStyle.FixedSingle
            };
            right.Controls.Add(tLog, 0, 4);
        }

        // Logo: built into the exe by build.bat (logo.png next to build.bat), or logo.png next to the exe.
        private static Image LoadLogo()
        {
            try
            {
                using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("FxPorter.logo.png"))
                    if (st != null) return new Bitmap(Image.FromStream(st));
                var p = Path.Combine(Application.StartupPath, "logo.png");
                if (File.Exists(p)) using (var img = Image.FromFile(p)) return new Bitmap(img);
            }
            catch (Exception) { }
            return null;
        }

        private TextBox PathRow(TableLayoutPanel grid, string label, string value, bool isFile)
        {
            var l = Theme.Label(label, false);
            grid.Controls.Add(l); grid.SetColumnSpan(l, 2);
            var t = Theme.Box(value); t.Margin = new Padding(0, 2, 6, 8);
            var b = Theme.Button("...", false); b.Margin = new Padding(0, 0, 0, 6); b.Padding = new Padding(4, 0, 4, 0);
            b.Click += delegate
            {
                if (isFile)
                {
                    using (var d = new OpenFileDialog { Filter = "Unlinker.exe|Unlinker.exe|Programs|*.exe", FileName = t.Text })
                        if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName;
                }
                else
                {
                    using (var d = new FolderBrowserDialog { SelectedPath = t.Text })
                        if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.SelectedPath;
                }
                SaveSettings();
                if (t == tZone) ScanFf();
            };
            grid.Controls.Add(t); grid.Controls.Add(b);
            return t;
        }

        private TextBox TextRow(TableLayoutPanel grid, string label, string value)
        {
            var l = Theme.Label(label, false);
            grid.Controls.Add(l); grid.SetColumnSpan(l, 2);
            var t = Theme.Box(value);
            grid.Controls.Add(t); grid.SetColumnSpan(t, 2);
            return t;
        }

        private void SaveSettings()
        {
            settings.Exe = tExe.Text.Trim(); settings.Zone = tZone.Text.Trim(); settings.Bo3 = tBo3.Text.Trim();
            settings.Out = tOut.Text.Trim(); settings.ExtraFf = tExtra.Text.Trim(); settings.Prefix = tPrefix.Text.Trim();
            settings.Save();
        }

        private void SetStatus(string s) { lStatus.Text = s; }

        private void Log(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (tLog.TextLength > 400000) tLog.Text = tLog.Text.Substring(200000);
            tLog.AppendText(line + Environment.NewLine);
        }

        private void SetBusy(bool b)
        {
            busy = b;
            bLoad.Enabled = !b && currentFf != null;
            bRefresh.Enabled = !b;
            RenderSel();
            UseWaitCursor = b;
        }

        // ---------------- fastfiles ----------------
        private void ScanFf()
        {
            try
            {
                ffFiles = Directory.GetFiles(tZone.Text.Trim(), "*.ff").Select(n => Path.GetFileName(n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
                SetStatus(ffFiles.Length + " fastfiles in the zone folder. Pick one.");
            }
            catch (Exception ex)
            {
                ffFiles = new string[0];
                SetStatus("Can't read the BO2 zone folder (" + ex.Message + "). Set it under Settings.");
            }
            RenderFf();
        }

        private void RenderFf()
        {
            var q = tFfSearch.Text.Trim().ToLowerInvariant();
            lFf.BeginUpdate();
            lFf.Items.Clear();
            foreach (var n in ffFiles) if (q.Length == 0 || n.ToLowerInvariant().Contains(q)) lFf.Items.Add(n);
            if (currentFf != null && lFf.Items.Contains(currentFf)) lFf.SelectedItem = currentFf;
            lFf.EndUpdate();
        }

        // ---------------- list fx ----------------
        private static readonly Regex AssetLine = new Regex(@"^([A-Za-z0-9_]+), (.+)$");

        private void LoadList()
        {
            if (currentFf == null || busy) return;
            SaveSettings();
            var exe = tExe.Text.Trim();
            if (!File.Exists(exe)) { SetStatus("Unlinker.exe not found: " + exe + ". Set it under Settings."); return; }
            var ff = currentFf;
            var path = Path.Combine(tZone.Text.Trim(), ff);
            fxAll.Clear(); ticked.Clear(); folders.Clear();
            SetBusy(true);
            SetStatus("Reading " + ff + "...");
            var found = new List<string>();
            var thread = new Thread(() =>
            {
                var inContent = false;
                RunProcess(exe, "--no-color --list \"" + path + "\"", line =>
                {
                    if (line.StartsWith("Content:")) { inContent = true; return; }
                    var m = inContent ? AssetLine.Match(line) : Match.Empty;
                    if (m.Success && m.Groups[1].Value == "fx" && !m.Groups[2].Value.StartsWith(",")) found.Add(m.Groups[2].Value);
                    else if (!m.Success) BeginInvoke(new Action<string>(Log), line);
                });
                BeginInvoke(new Action(() =>
                {
                    fxAll.AddRange(found.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
                    listedFf = ff;
                    SetBusy(false);
                    RenderChips();
                    Filter();
                    SetStatus(ff + ": " + fxAll.Count + " fx. Filter by folder, search, tick, then Export ticked FX for BO3.");
                }));
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private static string TopFolder(string fx)
        {
            var i = fx.IndexOf('/');
            return i > 0 ? fx.Substring(0, i) : "(root)";
        }

        private void RenderChips()
        {
            chips.SuspendLayout();
            chips.Controls.Clear();
            chips.Controls.Add(MakeChip("All", fxAll.Count, null));
            foreach (var g in fxAll.GroupBy(TopFolder).OrderByDescending(g => g.Count()))
                chips.Controls.Add(MakeChip(g.Key, g.Count(), g.Key));
            chips.ResumeLayout();
            PaintChips();
        }

        private Button MakeChip(string text, int count, string folder)
        {
            var b = Theme.Button(text + "  " + count, false);
            b.Tag = folder;
            b.Margin = new Padding(0, 0, 8, 8);
            b.Click += delegate
            {
                if (folder == null) folders.Clear();
                else if (!folders.Remove(folder)) folders.Add(folder);
                PaintChips();
                Filter();
            };
            return b;
        }

        private void PaintChips()
        {
            foreach (Control c in chips.Controls)
            {
                var folder = c.Tag as string;
                var on = folder == null ? folders.Count == 0 : folders.Contains(folder);
                c.BackColor = on ? Theme.ChipOn : Theme.Chip;
                c.ForeColor = on ? Theme.Bg : Theme.Text;
            }
        }

        private void Filter()
        {
            var words = tSearch.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            shown = fxAll.Where(n => (folders.Count == 0 || folders.Contains(TopFolder(n))) && words.All(w => n.ToLowerInvariant().Contains(w))).ToList();
            filling = true;
            lv.BeginUpdate();
            lv.Items.Clear();
            lv.Items.AddRange(shown.Select(n => new ListViewItem(n) { Tag = n, Checked = ticked.Contains(n) }).ToArray());
            lv.EndUpdate();
            filling = false;
            RenderSel();
        }

        private void RenderSel()
        {
            lSel.Text = fxAll.Count == 0 ? "" : shown.Count + " shown, " + ticked.Count + " ticked";
            bExport.Enabled = !busy && ticked.Count > 0;
        }

        // ---------------- export ----------------
        private void Export()
        {
            if (busy || ticked.Count == 0 || listedFf == null) return;
            SaveSettings();
            var zoneDir = tZone.Text.Trim();
            var zones = new List<string> { Path.Combine(zoneDir, listedFf) };
            foreach (var part in tExtra.Text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var n = part.Trim();
                if (n.Length == 0) continue;
                if (!n.EndsWith(".ff", StringComparison.OrdinalIgnoreCase)) n += ".ff";
                var ffPath = Path.Combine(zoneDir, n);
                if (!File.Exists(ffPath)) { Log("Skipping (not found): " + ffPath); continue; }
                if (!zones.Contains(ffPath, StringComparer.OrdinalIgnoreCase)) zones.Add(ffPath);
            }
            var templateGdt = Path.Combine(tBo3.Text.Trim(), @"source_data\black_ops_3_fx.gdt");
            if (!Directory.Exists(Path.GetDirectoryName(templateGdt))) { SetStatus("Can't find " + Path.GetDirectoryName(templateGdt) + ". Set the BO3 folder under Settings."); return; }
            var exe = tExe.Text.Trim();
            if (!File.Exists(exe)) { SetStatus("Unlinker.exe not found: " + exe + ". Set it under Settings."); return; }

            var outBase = tOut.Text.Trim().TrimEnd('\\', '/');
            var exporter = new Bo3Exporter
            {
                Exe = exe, Zones = zones, FxNames = ticked.ToList(), TemplateGdt = templateGdt,
                Prefix = tPrefix.Text.Trim(), ZoneName = Path.GetFileNameWithoutExtension(listedFf),
                Work = Path.Combine(outBase, "_work"), Package = Path.Combine(outBase, "bo3_fx_package"),
                Log = line => BeginInvoke(new Action<string>(Log), line)
            };
            SetBusy(true);
            SetStatus("Exporting " + ticked.Count + " fx (Unlinker runs several times)...");
            var thread = new Thread(() =>
            {
                string result;
                try { result = exporter.Run(); }
                catch (Exception ex) { result = "ERROR: " + ex.Message; exporter.Log(ex.ToString()); }
                BeginInvoke(new Action(() => { SetBusy(false); SetStatus(result); Log(result); }));
            });
            thread.IsBackground = true;
            thread.Start();
        }

        // runs a process and passes every output line to onLine (on the calling thread)
        internal static int RunProcess(string exe, string args, Action<string> onLine)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe)
            };
            using (var p = new Process { StartInfo = psi })
            {
                p.OutputDataReceived += (s, e) => { if (e.Data != null) onLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) onLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }

    // Follows fx -> runner fx -> materials -> images, dumps them with Unlinker,
    // and adds them to one shared folder laid out like the BO3 install:
    //   share\raw\fx\<fx>.efx, texture_assets\t6\fx\<image>.png, source_data\<prefix>fx_<category>.gdt
    // One GDT per fx category (vehicle, zombie, weapon...). Each GDT grows with every export.
    // A material/image goes in the GDT of the first fx that uses it; names that already exist
    // in any other GDT (ours or in BO3 source_data) are reused, never written twice.
    // Rules found by testing in BO3 Radiant (see README.txt).
    internal class Bo3Exporter
    {
        public string Exe, TemplateGdt, Prefix, ZoneName, Work, Package;
        // Model Porter: each export folder has its own fx GDTs (<prefix>fx_<tag>_<category>.gdt) so two exports copied into BO3
        // do not overwrite each other, and names already in the other export folders are not written twice. null = FX Porter's own names.
        public string GdtTag;
        public List<string> OtherSourceData = new List<string>();
        private string FxGdtPrefix { get { return Prefix + "fx_" + (string.IsNullOrEmpty(GdtTag) ? "" : GdtTag + "_"); } }
        public List<string> Zones, FxNames;
        public Action<string> Log;
        // models that the fx's model elements draw (fx_decal_character_blood ...): the fx need them in BO3 as xmodels.
        // Filled by Run; Model Porter exports them with the fx.
        public List<string> FxModels = new List<string>();

        private static readonly string[] VisualTypes = { "billboardSprite", "orientedSprite", "rotatedSprite", "tail", "line", "cloud", "trail", "decal" };
        private readonly List<string> report = new List<string>();
        private readonly List<string> problems = new List<string>();
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public string Run()
        {
            if (Directory.Exists(Work)) Directory.Delete(Work, true);
            Directory.CreateDirectory(Work);

            // 1. fx, following runners
            var fxFiles = new Dictionary<string, string>();
            var done = new HashSet<string>();
            var pending = new List<string>(FxNames);
            while (pending.Count > 0)
            {
                Dump("fx", pending, "DDS");
                var next = new List<string>();
                foreach (var name in pending)
                {
                    done.Add(name);
                    var f = Find("fx", name + ".efx");
                    if (f == null) { problems.Add("fx not found in the fastfiles: " + name); continue; }
                    fxFiles[name] = f;
                    var fxText = File.ReadAllText(f);
                    // the fx it starts: runners, and the child effects of its elements (fxOnImpact, fxOnDeath, emission) - the
                    // linker stops with "Effect '...' not found" when one is not there (the Sloth's fx, 17 Dec)
                    var refs = BlockRefs(fxText, new[] { "runner" });
                    foreach (Match cm in Regex.Matches(fxText, "(?m)^\\t(?:fxOnImpact|fxOnDeath|emission)\\s+\"([^\"]+)\""))
                        if (!refs.Contains(cm.Groups[1].Value)) refs.Add(cm.Groups[1].Value);
                    foreach (var r in refs)
                        if (!done.Contains(r) && !pending.Contains(r) && !next.Contains(r)) next.Add(r);
                    foreach (var mn in BlockRefs(fxText, new[] { "model" }))
                        if (!FxModels.Contains(mn)) FxModels.Add(mn);
                }
                pending = next;
            }
            if (fxFiles.Count == 0) return "No fx were dumped. See the log.";

            // 2. materials
            var matNames = new List<string>();
            var matCategory = new Dictionary<string, string>();
            foreach (var kv in fxFiles)
                foreach (var m in BlockRefs(File.ReadAllText(kv.Value), VisualTypes))
                    if (!matNames.Contains(m)) { matNames.Add(m); matCategory[m] = Category(kv.Key); }
            if (matNames.Count > 0) Dump("material", matNames, "DDS");

            var js = new JavaScriptSerializer();
            var mats = new List<Mat>();
            foreach (var name in matNames)
            {
                var f = Find("materials", name + ".json");
                if (f == null) { problems.Add("material not found in the fastfiles: " + name); continue; }
                var j = (Dictionary<string, object>)js.DeserializeObject(File.ReadAllText(f));
                var m = ReadMat(name, j);
                if (m == null) { problems.Add("material has no colorMap, not converted: " + name); continue; }
                mats.Add(m);
            }

            // 3. images (PNG)
            var imgNames = mats.Select(m => m.Image).Distinct().ToList();
            if (imgNames.Count > 0) Dump("image", imgNames, "PNG");

            // 4. write the package
            // Templates are built into the exe (copied from a stock black_ops_3_fx.gdt),
            // so the result does not depend on the user's own GDT.
            var template = ReadBuiltInTemplates();
            if (template == null && File.Exists(TemplateGdt)) template = File.ReadAllText(TemplateGdt);
            if (template == null) return "ERROR: built-in templates missing and " + TemplateGdt + " not found";
            var matTemplate = GdtEntry(template, "gfx_bio_blood_spatter_lit", "material.gdf");
            var imgTemplate = GdtEntry(template, "fxt_fx_distortion_water_droplet", "image.gdf");
            if (matTemplate == null || imgTemplate == null) return "ERROR: template entries not found (built-in or " + TemplateGdt + ")";

            var texDir = Path.Combine(Package, @"texture_assets\t6\fx");
            Directory.CreateDirectory(texDir);
            Directory.CreateDirectory(Path.Combine(Package, "source_data"));
            // our GDTs (one per category), already in the package from earlier exports
            var ours = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(Path.Combine(Package, "source_data"), FxGdtPrefix + "*.gdt"))
                ours[Path.GetFileName(f)] = ReadEntries(File.ReadAllText(f));
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var elsewhere = NamesInBo3Gdts(Path.GetDirectoryName(TemplateGdt), FxGdtPrefix);
            foreach (var sd in OtherSourceData)
                if (Directory.Exists(sd))
                    foreach (var kv in NamesInBo3Gdts(sd, FxGdtPrefix))
                        if (!elsewhere.ContainsKey(kv.Key)) elsewhere[kv.Key] = kv.Value;
            var writtenImages = new HashSet<string>();
            int reused = 0, added = 0;
            var okMats = new HashSet<string>();
            report.Add("material\tGDT\tBO3 materialType\tmatch\tfeather\tatlas\timage");

            foreach (var m in mats)
            {
                var src = FindImage(m.Image);
                if (src == null) { problems.Add("image not found in the fastfiles: " + m.Image + " (material " + m.Name + ")"); continue; }
                if (IsBlank(src)) problems.Add("image is empty (all pixels 0), the real data may be in another fastfile: " + m.Image + " (material " + m.Name + ")");

                // additive images with no alpha shape: alpha = brightest colour channel, premultiply off
                var alphaFromBrightness = m.Additive && !HasAlphaShape(src);
                var imgKey = Prefix + m.Image + (alphaFromBrightness ? "_add" : "");
                var gdtName = FxGdtPrefix + matCategory[m.Name] + ".gdt";
                if (!ours.ContainsKey(gdtName)) ours[gdtName] = new Dictionary<string, string>();
                var entries = ours[gdtName];
                string foundIn;
                if (InOtherGdt(imgKey, gdtName, ours, elsewhere, out foundIn)) { if (writtenImages.Add(imgKey)) { reused++; report.Add("image " + imgKey + " already in " + foundIn + " - reused"); } }
                else if (writtenImages.Add(imgKey))
                {
                    changed.Add(gdtName);
                    added++;
                    var dst = Path.Combine(texDir, imgKey + ".png");
                    if (alphaFromBrightness) WriteAlphaFromBrightness(src, dst); else File.Copy(src, dst, true);
                    entries[imgKey] = (Entry(imgKey, "image.gdf", imgTemplate, new Dictionary<string, string> {
                        { "baseImage", @"texture_assets\\t6\\fx\\" + imgKey + ".png" },
                        { "premulAlpha", alphaFromBrightness ? "0" : "1" },
                        { "textureAtlasColumnCount", m.Columns.ToString(Inv) },
                        { "textureAtlasRowCount", m.Rows.ToString(Inv) } }));
                }

                okMats.Add(m.Name);
                if (InOtherGdt(Prefix + m.Name, gdtName, ours, elsewhere, out foundIn))
                {
                    reused++;
                    report.Add(Prefix + m.Name + "\talready in " + foundIn + " - reused");
                    continue;
                }
                added++;
                changed.Add(gdtName);
                entries[Prefix + m.Name] = (Entry(Prefix + m.Name, "material.gdf", matTemplate, new Dictionary<string, string> {
                    { "colorMap", imgKey }, { "materialType", m.Type }, { "materialCategory", "Effect" },
                    { "sort", "effect - auto sort" }, { "usage", "<not in editor>" },
                    { "zFeather", m.Feather > 0 ? "1" : "0" }, { "zFeatherDepth", m.Feather.ToString("0.######", Inv) },
                    { "textureAtlasColumnCount", m.Columns.ToString(Inv) }, { "textureAtlasRowCount", m.Rows.ToString(Inv) },
                    { "levelsInputMin", "0" }, { "levelsInputMax", "255" }, { "levelsOutputMin", "0" }, { "levelsOutputMax", "255" },
                    { "scaleRGB", "8" } }));
                report.Add(Prefix + m.Name + "\t" + gdtName + "\t" + m.Type + "\t" + m.Match + "\t" + m.Feather.ToString("0.######", Inv) + "\t" + m.Columns + "x" + m.Rows + "\t" + imgKey);
            }
            foreach (var name in changed)
            {
                var gdt = new StringBuilder("{\r\n");
                foreach (var e in ours[name].Values) gdt.Append(e);
                gdt.Append("}\r\n");
                File.WriteAllText(Path.Combine(Package, "source_data", name), gdt.ToString(), new UTF8Encoding(false));
                report.Insert(0, "GDT written: " + name);
            }

            // efx: prefix material names, clouds become billboard sprites (BO3 tools can't draw cloud materials)
            var zoneLines = new List<string>();
            foreach (var kv in fxFiles)
            {
                var text = File.ReadAllText(kv.Value);
                foreach (var name in okMats) text = text.Replace("\"" + name + "\"", "\"" + Prefix + name + "\"");
                text = Regex.Replace(text, @"(?m)^\tcloud(\r?)$", "\tbillboardSprite$1");
                var dst = Path.Combine(Package, @"share\raw\fx", kv.Key.Replace('/', '\\') + ".efx");
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllText(dst, text, new UTF8Encoding(false));
                zoneLines.Add("fx," + kv.Key);
                if (Regex.IsMatch(text, "(?m)^\\temission \"[^\"]+\""))
                    problems.Add("check by eye: " + kv.Key + " has an emission (child effect) reference");
            }
            var zonePath = Path.Combine(Package, "zone_lines.txt");
            if (File.Exists(zonePath))
                foreach (var l in File.ReadAllLines(zonePath)) if (l.Trim().Length > 0 && !zoneLines.Contains(l.Trim())) zoneLines.Add(l.Trim());
            zoneLines.Sort(StringComparer.OrdinalIgnoreCase);
            File.WriteAllLines(zonePath, zoneLines);

            if (FxModels.Count > 0)
                report.Add("These fx draw models - they must be in BO3 as xmodels too (Model Porter / Jarvis exports them with the fx): " + string.Join(", ", FxModels));
            if (problems.Count > 0) { report.Add(""); report.Add("PROBLEMS / CHECK:"); report.AddRange(problems); }
            File.WriteAllLines(Path.Combine(Package, "report_" + ZoneName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), report);
            foreach (var pr in problems) Log("CHECK: " + pr);

            return "Done: " + fxFiles.Count + " fx, " + okMats.Count + " materials, " + writtenImages.Count + " images (" + added + " new GDT entries, "
                + reused + " reused from other GDTs), " + problems.Count + " problems (see the report file). Folder: " + Package;
        }

        // ---------- material rules ----------
        private class Mat
        {
            public string Name, Image, Type, Match;
            public bool Additive;
            public double Feather;
            public int Columns = 1, Rows = 1;
        }

        private Mat ReadMat(string name, Dictionary<string, object> j)
        {
            var m = new Mat { Name = name };
            object o;
            if (j.TryGetValue("textures", out o))
                foreach (var t in ((object[])o).Cast<Dictionary<string, object>>())
                    if ((string)t["name"] == "colorMap") m.Image = (string)t["image"];
            // no colorMap (gfx_fxt_superflare_zmb_buried_light): the first texture that has an image is its picture
            if (m.Image == null && j.TryGetValue("textures", out o))
                foreach (var t in ((object[])o).Cast<Dictionary<string, object>>())
                {
                    object im; if (t.TryGetValue("image", out im) && im is string && ((string)im).Length > 0 && !((string)im).StartsWith("$")) { m.Image = (string)im; problems.Add("check by eye: material " + name + " has no colorMap - its " + t["name"] + " image (" + m.Image + ") is used as the colour"); break; }
                }
            if (m.Image == null) return null;

            var sb = (Dictionary<string, object>)((object[])j["stateBits"])[0];
            var src = (string)sb["srcBlendRgb"];
            var dst = (string)sb["dstBlendRgb"];
            var cull = (string)sb["cullFace"];
            if (src == "srcalpha" && dst == "invsrcalpha")
            {
                m.Type = cull == "none" ? "effect_lit_blend_nocull" : "effect_lit_blend";
                m.Match = "blend";
            }
            else if (src == "one" && dst == "one")
            {
                m.Type = "effect_lit_emissive_add"; m.Additive = true; m.Match = "additive";
            }
            else if (src == "invdestcolor" && dst == "one")
            {
                m.Type = "effect_lit_emissive_add"; m.Additive = true; m.Match = "NOT EXACT: BO2 invDestColor/one";
            }
            else
            {
                m.Type = "effect_lit_blend"; m.Match = "NOT EXACT: unknown BO2 blend " + src + "/" + dst;
                problems.Add("unknown blend " + src + "/" + dst + " in material " + name + " - used effect_lit_blend");
            }

            if (j.TryGetValue("constants", out o))
                foreach (var c in ((object[])o).Cast<Dictionary<string, object>>())
                    if ((string)c["name"] == "featherParms")
                        m.Feather = Convert.ToDouble(((object[])c["literal"])[1], Inv);
            if (j.TryGetValue("textureAtlas", out o) && o is Dictionary<string, object>)
            {
                var a = (Dictionary<string, object>)o;
                m.Columns = Math.Max(1, Convert.ToInt32(a["columns"], Inv));
                m.Rows = Math.Max(1, Convert.ToInt32(a["rows"], Inv));
            }
            return m;
        }

        // ---------- images ----------
        private static bool HasAlphaShape(string png)
        {
            using (var bmp = new Bitmap(png))
            {
                var data = Pixels(bmp);
                for (var i = 3; i < data.Length; i += 4) if (data[i] != 255) return true;
                return false;
            }
        }

        private static void WriteAlphaFromBrightness(string src, string dst)
        {
            int w, h; byte[] data;
            using (var bmp = new Bitmap(src)) { w = bmp.Width; h = bmp.Height; data = Pixels(bmp); }
            for (var i = 0; i < data.Length; i += 4)   // BGRA
                data[i + 3] = Math.Max(data[i], Math.Max(data[i + 1], data[i + 2]));
            using (var outBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                var bd = outBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                for (var y = 0; y < h; y++)
                    System.Runtime.InteropServices.Marshal.Copy(data, y * w * 4, bd.Scan0 + y * bd.Stride, w * 4);
                outBmp.UnlockBits(bd);
                outBmp.Save(dst, ImageFormat.Png);
            }
        }

        private static byte[] Pixels(Bitmap bmp)
        {
            var w = bmp.Width; var h = bmp.Height;
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var data = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0 + y * bd.Stride, data, y * w * 4, w * 4);
            bmp.UnlockBits(bd);
            return data;
        }

        // ---------- GDT ----------
        // Entries of a GDT this app wrote: name -> full entry text (in file order).
        private static Dictionary<string, string> ReadEntries(string text)
        {
            var d = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(text, "(?ms)^\t\"([^\"]+)\" \\( \"[^\"]+\" \\)\r?\n\t\\{.*?\r?\n\t\\}\r?\n"))
                d[m.Groups[1].Value] = m.Value.Replace("\r\n", "\n").Replace("\n", "\r\n");
            return d;
        }

        // Category of an fx = its first folder; for maps/<x>/... it is <x> (maps/zombie -> zombie).
        private static string Category(string fx)
        {
            var parts = fx.Split('/');
            if (parts.Length <= 1) return "misc";
            var c = parts[0].Equals("maps", StringComparison.OrdinalIgnoreCase) && parts.Length > 2 ? parts[1] : parts[0];
            return Regex.Replace(c.ToLowerInvariant(), "[^a-z0-9_]", "_");
        }

        // Is the name already in one of our other category GDTs, or in a GDT in BO3 source_data?
        private static bool InOtherGdt(string name, string gdtName, Dictionary<string, Dictionary<string, string>> ours,
            Dictionary<string, string> elsewhere, out string foundIn)
        {
            foreach (var kv in ours)
                if (!string.Equals(kv.Key, gdtName, StringComparison.OrdinalIgnoreCase) && kv.Value.ContainsKey(name)) { foundIn = kv.Key; return true; }
            return elsewhere.TryGetValue(name, out foundIn);
        }

        // Material and image names in every GDT under BO3 source_data, except ours (files starting with ownPrefix): name -> GDT file.
        private static Dictionary<string, string> NamesInBo3Gdts(string sourceData, string ownPrefix)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(sourceData, "*.gdt", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(f).StartsWith(ownPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                string text;
                try { text = File.ReadAllText(f); } catch (Exception) { continue; }
                foreach (Match m in Regex.Matches(text, "\"([^\"]+)\" \\( \"(material|image)\\.gdf\" \\)"))
                    if (!d.ContainsKey(m.Groups[1].Value)) d[m.Groups[1].Value] = Path.GetFileName(f);
            }
            return d;
        }
        private static string ReadBuiltInTemplates()
        {
            using (var st = typeof(Bo3Exporter).Assembly.GetManifestResourceStream("FxPorter.templates.gdt"))
            {
                if (st == null) return null;
                using (var r = new StreamReader(st)) return r.ReadToEnd();
            }
        }

        private static List<KeyValuePair<string, string>> GdtEntry(string text, string name, string gdf)
        {
            var m = Regex.Match(text, "\"" + Regex.Escape(name) + "\" \\( \"" + Regex.Escape(gdf) + "\" \\)\\s*\\{(.*?)\\n\\s*\\}", RegexOptions.Singleline);
            if (!m.Success) return null;
            return Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\" \"([^\"]*)\"").Cast<Match>()
                .Select(x => new KeyValuePair<string, string>(x.Groups[1].Value, x.Groups[2].Value)).ToList();
        }

        private static string Entry(string name, string gdf, List<KeyValuePair<string, string>> template, Dictionary<string, string> changes)
        {
            var sb = new StringBuilder();
            sb.Append("\t\"" + name + "\" ( \"" + gdf + "\" )\r\n\t{\r\n");
            foreach (var kv in template)
            {
                string v;
                if (!changes.TryGetValue(kv.Key, out v)) v = kv.Value;
                sb.Append("\t\t\"" + kv.Key + "\" \"" + v + "\"\r\n");
            }
            sb.Append("\t}\r\n");
            return sb.ToString();
        }

        // ---------- efx parsing ----------
        // Quoted names inside "<type>\n\t{\n\t\t\"name\"\n\t};" blocks.
        private static List<string> BlockRefs(string text, string[] types)
        {
            var result = new List<string>();
            var lines = text.Replace("\r", "").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (!types.Contains(lines[i].Trim()) || !lines[i].StartsWith("\t")) continue;
                if (i + 1 >= lines.Length || lines[i + 1].Trim() != "{") continue;
                for (var k = i + 2; k < lines.Length; k++)
                {
                    var t = lines[k].Trim();
                    if (t.StartsWith("}")) break;
                    var m = Regex.Match(t, "^\"([^\"]+)\"");
                    if (m.Success && !result.Contains(m.Groups[1].Value)) result.Add(m.Groups[1].Value);
                }
            }
            return result;
        }

        // ---------- Unlinker ----------
        private string Find(string sub, string rel)
        {
            foreach (var z in Zones)
            {
                var p = Path.Combine(Work, Path.GetFileNameWithoutExtension(z), sub, rel.Replace('/', '\\'));
                if (File.Exists(p)) return p;
            }
            return null;
        }

        // The same image can be in several fastfiles; some only hold a tiny low-quality copy.
        // Use the copy with the most pixels.
        private string FindImage(string name)
        {
            string best = null; long bestPixels = -1;
            foreach (var z in Zones)
            {
                var p = Path.Combine(Work, Path.GetFileNameWithoutExtension(z), "images", name.Replace('*', '_') + ".png");
                if (!File.Exists(p)) continue;
                try
                {
                    using (var img = Image.FromFile(p))
                    {
                        long px = (long)img.Width * img.Height;
                        if (px > bestPixels) { bestPixels = px; best = p; }
                    }
                }
                catch (Exception) { }
            }
            return best;
        }

        private static bool IsBlank(string png)
        {
            using (var bmp = new Bitmap(png))
            {
                var data = Pixels(bmp);
                for (var i = 0; i < data.Length; i++) if (data[i] != 0) return false;
                return true;
            }
        }

        private void Dump(string type, List<string> names, string imageFormat)
        {
            var dumpType = type;
            var list = Path.Combine(Work, "_list_" + type + ".txt");
            File.WriteAllLines(list, names, new UTF8Encoding(false));
            var args = new List<string> { "--no-color", "--include-assets", type, "--asset-list", list,
                "-o", Work + @"\?zone?", "--image-format", imageFormat };
            args.AddRange(Zones);
            var argText = string.Join(" ", args.Select(a => a.IndexOfAny(new[] { ' ', '"' }) < 0 ? a : "\"" + a + "\""));
            Log("> Unlinker.exe " + argText);
            var psi = new ProcessStartInfo(Exe, argText)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Exe)
            };
            using (var p = new Process { StartInfo = psi })
            {
                p.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    Log(e.Data);
                    if (e.Data.StartsWith("WARN") || e.Data.StartsWith("ERROR")) lock (problems) problems.Add(dumpType + ": " + e.Data);
                };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) Log(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
            }
        }
    }

    // FX Editor helper: serves the editor page (fx_editor.html, built into the exe) on 127.0.0.1 only,
    // and lets it list/read .efx files and save NEW .efx files under <folder>\share\raw\fx.
    // Existing files are only overwritten if this editor made them (listed in fx_editor_mine.txt).
    internal static class FxEditorServer
    {
        private static TcpListener listener;
        private static int port;
        private static string token;
        private static readonly HashSet<string> mine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object mineLock = new object();
        private static string MineFile { get { return Path.Combine(Application.StartupPath, "fx_editor_mine.txt"); } }

        public static void Open(string root)
        {
            if (listener == null)
            {
                var rng = new Random();
                var sb = new StringBuilder();
                for (int i = 0; i < 24; i++) sb.Append("abcdefghijkmnpqrstuvwxyz23456789"[rng.Next(32)]);
                token = sb.ToString();
                try { if (File.Exists(MineFile)) foreach (var l in File.ReadAllLines(MineFile)) if (l.Trim().Length > 0) mine.Add(l.Trim()); } catch (Exception) { }
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var t = new Thread(AcceptLoop) { IsBackground = true, Name = "FxEditorServer" };
                t.Start();
            }
            var url = "http://127.0.0.1:" + port + "/?t=" + token + "&root=" + Uri.EscapeDataString(root ?? "");
            Process.Start(url);
        }

        private static void AcceptLoop()
        {
            while (true)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); } catch (Exception) { return; }
                ThreadPool.QueueUserWorkItem(delegate { try { Handle(c); } catch (Exception) { } finally { c.Close(); } });
            }
        }

        private static string ReadLine(Stream s)
        {
            var b = new List<byte>();
            int x;
            while ((x = s.ReadByte()) >= 0) { if (x == '\n') break; if (x != '\r') b.Add((byte)x); if (b.Count > 65536) break; }
            return Encoding.ASCII.GetString(b.ToArray());
        }

        private static void Handle(TcpClient c)
        {
            c.ReceiveTimeout = 15000;
            var s = c.GetStream();
            var first = ReadLine(s);
            var parts = first.Split(' ');
            if (parts.Length < 2) return;
            string method = parts[0], target = parts[1];
            int len = 0;
            string line;
            while ((line = ReadLine(s)).Length > 0)
            {
                var i = line.IndexOf(':');
                if (i > 0 && line.Substring(0, i).Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) int.TryParse(line.Substring(i + 1).Trim(), out len);
            }
            if (len < 0 || len > 64 * 1024 * 1024) { Send(s, 413, "text/plain", Encoding.UTF8.GetBytes("Too big")); return; }
            var body = new byte[len];
            int got = 0;
            while (got < len) { int n = s.Read(body, got, len - got); if (n <= 0) break; got += n; }

            string path = target, query = "";
            var q = target.IndexOf('?');
            if (q >= 0) { path = target.Substring(0, q); query = target.Substring(q + 1); }
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in query.Split('&'))
            {
                var e = kv.IndexOf('=');
                if (e > 0) args[kv.Substring(0, e)] = Uri.UnescapeDataString(kv.Substring(e + 1).Replace('+', ' '));
            }

            if (path == "/" || path == "/index.html")
            {
                Send(s, 200, "text/html; charset=utf-8", EditorPage());
                return;
            }
            if (!path.StartsWith("/api/")) { Send(s, 404, "text/plain", Encoding.UTF8.GetBytes("Not found")); return; }
            string t;
            if (!args.TryGetValue("t", out t) || t != token) { Send(s, 403, "text/plain", Encoding.UTF8.GetBytes("Open the editor from FX Porter.")); return; }
            string p;
            args.TryGetValue("p", out p);
            p = p ?? "";
            try
            {
                switch (path)
                {
                    case "/api/exists":
                        Text(s, 200, File.Exists(p) || Directory.Exists(p) ? "1" : "0");
                        return;
                    case "/api/readdir":
                    {
                        var sb = new StringBuilder("[");
                        var di = new DirectoryInfo(p);
                        bool firstItem = true;
                        foreach (var d in di.GetDirectories()) { if (!firstItem) sb.Append(','); firstItem = false; sb.Append("{\"name\":").Append(Json(d.Name)).Append(",\"isDirectory\":true}"); }
                        foreach (var f in di.GetFiles()) { if (!firstItem) sb.Append(','); firstItem = false; sb.Append("{\"name\":").Append(Json(f.Name)).Append(",\"isDirectory\":false}"); }
                        sb.Append(']');
                        Send(s, 200, "application/json", Encoding.UTF8.GetBytes(sb.ToString()));
                        return;
                    }
                    case "/api/read":
                        if (!p.EndsWith(".efx", StringComparison.OrdinalIgnoreCase)) { Text(s, 400, "Only .efx files can be read."); return; }
                        Send(s, 200, "text/plain; charset=utf-8", File.ReadAllBytes(p));
                        return;
                    case "/api/image":
                    {
                        var ext = Path.GetExtension(p).ToLowerInvariant();
                        if (ext != ".png" && ext != ".jpg") { Text(s, 400, "Only PNG/JPG."); return; }
                        Send(s, 200, ext == ".png" ? "image/png" : "image/jpeg", File.ReadAllBytes(p));
                        return;
                    }
                    case "/api/mkdir":
                        if (method != "POST") { Text(s, 405, "POST only"); return; }
                        if (!InFxFolder(p)) { Text(s, 400, "Folders can only be made inside share\\raw\\fx."); return; }
                        Directory.CreateDirectory(p);
                        Text(s, 200, "ok");
                        return;
                    case "/api/write":
                    {
                        if (method != "POST") { Text(s, 405, "POST only"); return; }
                        if (!InFxFolder(p) || !p.EndsWith(".efx", StringComparison.OrdinalIgnoreCase)) { Text(s, 400, "Only .efx files inside share\\raw\\fx can be saved."); return; }
                        var full = Path.GetFullPath(p);
                        lock (mineLock)
                        {
                            if (File.Exists(full) && !mine.Contains(full)) { Text(s, 409, "That file already exists and was not made with this editor, so it is not overwritten."); return; }
                            Directory.CreateDirectory(Path.GetDirectoryName(full));
                            File.WriteAllBytes(full, body);
                            if (mine.Add(full)) try { File.AppendAllText(MineFile, full + Environment.NewLine); } catch (Exception) { }
                        }
                        Text(s, 200, "ok");
                        return;
                    }
                    case "/api/reveal":
                        if (method != "POST") { Text(s, 405, "POST only"); return; }
                        if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                        else if (Directory.Exists(p)) Process.Start("explorer.exe", "\"" + p + "\"");
                        else { Text(s, 404, "Not found: " + p); return; }
                        Text(s, 200, "ok");
                        return;
                }
                Text(s, 404, "Unknown request");
            }
            catch (Exception ex) { Text(s, 500, ex.Message); }
        }

        // true if p is inside a ...\share\raw\fx\ folder (no ".." tricks)
        private static bool InFxFolder(string p)
        {
            try
            {
                var full = Path.GetFullPath(p);
                return full.IndexOf("\\share\\raw\\fx\\", StringComparison.OrdinalIgnoreCase) >= 0
                    || full.EndsWith("\\share\\raw\\fx", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static byte[] EditorPage()
        {
            using (var st = typeof(FxEditorServer).Assembly.GetManifestResourceStream("FxPorter.fx_editor.html"))
                if (st != null) using (var ms = new MemoryStream()) { st.CopyTo(ms); return ms.ToArray(); }
            var f = Path.Combine(Application.StartupPath, "fx_editor.html");
            if (File.Exists(f)) return File.ReadAllBytes(f);
            return Encoding.UTF8.GetBytes("<p>fx_editor.html is missing. Rebuild FX Porter with fx_editor.html next to build.bat.</p>");
        }

        private static string Json(string v)
        {
            var sb = new StringBuilder("\"");
            foreach (var ch in v)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 32) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        private static void Text(Stream s, int code, string msg) { Send(s, code, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(msg)); }

        private static void Send(Stream s, int code, string type, byte[] data)
        {
            var head = "HTTP/1.1 " + code + " " + (code == 200 ? "OK" : "Error") + "\r\nContent-Type: " + type +
                       "\r\nContent-Length: " + data.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            s.Write(hb, 0, hb.Length);
            s.Write(data, 0, data.Length);
            s.Flush();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
