using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ChocoButler
{
    // Progress window for an upgrade run (see spec/tickets/2-MockFortschrittsfensterErstellen.md).
    // Driven purely by UpgradeEvents; cancel and close are reported back via CancelRequested.
    public sealed class UpgradeProgressForm : Form
    {
        private sealed record Palette(Color Win, Color Foot, Color Line, Color Text, Color Sub, Color Accent, Color Track,
            Color Ok, Color Fail, Color Warn, Color Field, Color FieldLine, Color Btn, Color BtnLine, Color OnAccent, bool Dark);

        private static readonly Palette Light = new(
            Color.White, Rgb(0xf3f3f3), Rgb(0xe0e0e0), Rgb(0x1b1b1b), Rgb(0x6b6b6b), Rgb(0x0067c0), Rgb(0xe6e6e6),
            Rgb(0x107c10), Rgb(0xc42b1c), Rgb(0x9d5d00), Rgb(0xfafafa), Rgb(0xc8c8c8), Rgb(0xfbfbfb), Rgb(0xd1d1d1), Color.White, false);

        private static readonly Palette Dark = new(
            Rgb(0x2b2b2b), Rgb(0x1c1c1c), Rgb(0x3d3d3d), Rgb(0xf2f2f2), Rgb(0xa0a0a0), Rgb(0x4cc2ff), Rgb(0x454545),
            Rgb(0x6ccb5f), Rgb(0xff4d4d), Rgb(0xfce100), Rgb(0x202020), Rgb(0x4a4a4a), Rgb(0x373737), Rgb(0x4a4a4a), Color.Black, true);

        private sealed record Row(bool Ok, string Name, string Version, string Result, string Tooltip, bool Warn, bool Running = false);

        private readonly IReadOnlyList<PackageRef> packages;
        private readonly Palette pal;
        private readonly List<Row> rows = new();
        private ListViewItem? runningItem; // row of the package that is being installed
        private readonly Stopwatch packageClock = new();

        private readonly Panel fieldPanel = new();
        private readonly BufferedListView list = new();
        private readonly Panel currentPanel = new();
        private readonly Label nameLabel = new();
        private readonly Label versionLabel = new();
        private readonly Label counterLabel = new();
        private readonly Label statusLabel = new();
        private readonly ThinBar bar = new();
        private readonly Panel footPanel = new();
        private readonly Label okLabel = new CountLabel(GlyphKind.Check);
        private readonly Label failLabel = new CountLabel(GlyphKind.Cross);
        private readonly Label skipLabel = new();
        private readonly CheckBox showListBox = new();
        private readonly Button cancelButton = new();
        private readonly ToolTip toolTip = new();

        private RunState state = RunState.Idle;
        private int current = -1;
        private UpgradePhase phase = UpgradePhase.Starting;
        private int? percent;
        private int okCount;
        private int failCount;
        private int skippedCount;
        private int rebootCount;
        private bool finished;
        private bool listVisible;

        public UpgradeProgressForm(IReadOnlyList<PackageRef> packages, bool showList, Icon? icon, bool? lightMode = null)
        {
            this.packages = packages;
            pal = lightMode ?? ThemeService.SystemUsesLightApps() ? Light : Dark;
            listVisible = showList;

            Text = Loc.T("Progress.Title");
            if (icon != null) Icon = icon;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = pal.Win;
            ForeColor = pal.Text;
            DoubleBuffered = true;

            BuildFooter();
            BuildBody();
            ApplyListVisibility();
            UpdateView();
        }

        // Requested by the Cancel/Kill button and by closing the window while the run is active
        public event Action? CancelRequested;
        public event Action<bool>? ShowListChanged;

        public bool IsFinished => finished;

        // ------------------------------------------------------------------ events

        public void ApplyEvent(UpgradeEvent ev)
        {
            switch (ev)
            {
                case RunStateChanged s:
                    state = s.State;
                    break;
                case PackageStarted p:
                    current = p.Index;
                    phase = UpgradePhase.Starting;
                    percent = null;
                    packageClock.Restart();
                    AddRunningRow(p.Index);
                    break;
                case PackageProgress pp:
                    // The parser announces "Downloading" before every percent value; keep the last percent in between
                    if (!(pp.Phase == UpgradePhase.Downloading && pp.Percent == null && phase == UpgradePhase.Downloading))
                        percent = pp.Percent;
                    phase = pp.Phase;
                    UpdateRunningRow();
                    break;
                case PackageFinished f:
                    AddRow(f.Index, f.Result);
                    percent = null;
                    break;
                case RunFinished r:
                    finished = true;
                    skippedCount = r.Results.Count(x => x.Outcome == PackageOutcome.Skipped);
                    break;
            }
            UpdateView();
        }

        private static string Version(PackageRef pkg)
            => string.IsNullOrEmpty(pkg.Current) ? pkg.Available : $"{pkg.Current} → {pkg.Available}";

        private static string PhaseText(UpgradePhase phase) => phase switch
        {
            UpgradePhase.Downloading => Loc.T("Progress.Phase.Downloading"),
            UpgradePhase.Installing => Loc.T("Progress.Phase.Installing"),
            UpgradePhase.Finalizing => Loc.T("Progress.Phase.Finalizing"),
            _ => Loc.T("Progress.Phase.Starting")
        };

        // The package in progress is listed right away, so the list is not empty at the start
        private void AddRunningRow(int index)
        {
            if (index < 0 || index >= packages.Count) return;
            var pkg = packages[index];
            var row = new Row(true, pkg.FullName, Version(pkg), PhaseText(phase), "", false, Running: true);
            runningItem = new ListViewItem(new[] { "", row.Name, row.Version, row.Result }) { Tag = row };
            list.Items.Add(runningItem);
            runningItem.EnsureVisible();
        }

        private void UpdateRunningRow()
        {
            if (runningItem?.Tag is not Row row || !row.Running) return;
            string text = PhaseText(phase);
            if (row.Result == text) return;
            runningItem.Tag = row with { Result = text };
            runningItem.SubItems[3].Text = text;
        }

        private void AddRow(int index, PackageResult result)
        {
            var pkg = index >= 0 && index < packages.Count ? packages[index] : result.Package;
            string version = string.IsNullOrEmpty(pkg.Current) ? pkg.Available : $"{pkg.Current} → {pkg.Available}";
            string seconds = $"{Math.Max(1, (int)Math.Round(packageClock.Elapsed.TotalSeconds))} s";
            Row row;
            switch (result.Outcome)
            {
                case PackageOutcome.Succeeded:
                    okCount++;
                    row = new Row(true, pkg.FullName, version, seconds, result.Message ?? "", false);
                    break;
                case PackageOutcome.SucceededRebootRequired:
                    okCount++;
                    rebootCount++;
                    row = new Row(true, pkg.FullName, version, Loc.T("Progress.Reboot"), result.Message ?? "", true);
                    break;
                case PackageOutcome.Aborted:
                    failCount++;
                    row = new Row(false, pkg.FullName, version, Loc.T("Progress.Aborted"), result.Message ?? "", false);
                    break;
                default:
                    failCount++;
                    row = new Row(false, pkg.FullName, version,
                        result.ExitCode is int code ? Loc.T("Progress.Exit", code) : (result.Message ?? Loc.T("Progress.Error")), result.Message ?? "", false);
                    break;
            }
            rows.Add(row);
            var item = runningItem ?? new ListViewItem(new string[4]);
            for (int i = 0; i < 4; i++)
            {
                string text = i switch { 1 => row.Name, 2 => row.Version, 3 => row.Result, _ => "" };
                if (i < item.SubItems.Count) item.SubItems[i].Text = text; else item.SubItems.Add(text);
            }
            item.ToolTipText = row.Tooltip;
            item.Tag = row;
            if (runningItem == null) list.Items.Add(item);
            runningItem = null;
            item.EnsureVisible();
        }

        // ------------------------------------------------------------------ presentation

        private void UpdateView()
        {
            int total = packages.Count;
            int done = okCount + failCount;
            int skippedPreview = state is RunState.CancelRequested or RunState.Aborting && !finished && current >= 0
                ? Math.Max(0, total - current - 1)
                : skippedCount;

            if (finished)
            {
                nameLabel.Text = Loc.T("Progress.Done");
                versionLabel.Text = Loc.T("Progress.DoneCount", done, total);
                counterLabel.Text = "";
                statusLabel.Text = SummaryText();
                statusLabel.ForeColor = rebootCount > 0 ? pal.Warn : pal.Sub;
                bar.Value = 1.0;
            }
            else if (current >= 0)
            {
                var pkg = packages[current];
                nameLabel.Text = pkg.FullName;
                versionLabel.Text = string.IsNullOrEmpty(pkg.Current) ? pkg.Available : $"{pkg.Current} → {pkg.Available}";
                counterLabel.Text = $"{current + 1} / {total}";
                var (text, warn) = StatusText(pkg);
                statusLabel.Text = text;
                statusLabel.ForeColor = warn ? pal.Warn : pal.Sub;
                bar.Value = total == 0 ? 0 : (done + (percent ?? 0) / 100.0) / total;
            }
            else
            {
                nameLabel.Text = Loc.T("Progress.Status.Starting");
                versionLabel.Text = "";
                counterLabel.Text = $"0 / {total}";
                statusLabel.Text = Loc.T("Progress.WaitingInstaller");
                statusLabel.ForeColor = pal.Sub;
                bar.Value = 0;
            }
            PositionVersionLabel();

            okLabel.Text = okCount.ToString();
            failLabel.Text = failCount.ToString();
            skipLabel.Text = skippedPreview > 0 ? $"– {skippedPreview}" : "";
            LayoutFootLabels();

            switch (state)
            {
                case RunState.CancelRequested when !finished:
                    SetButton(Loc.T("Progress.Button.Kill"), enabled: true, danger: true, primary: false);
                    break;
                case RunState.Aborting when !finished:
                    SetButton(Loc.T("Progress.Button.Killing"), enabled: false, danger: false, primary: false);
                    break;
                default:
                    if (finished) SetButton(Loc.T("Progress.Button.Close"), enabled: true, danger: false, primary: true);
                    else SetButton(Loc.T("Btn.Cancel"), enabled: true, danger: false, primary: false);
                    break;
            }
            list.Invalidate();
        }

        private (string Text, bool Warn) StatusText(PackageRef pkg)
        {
            if (state == RunState.Aborting)
                return (Loc.T("Progress.Status.Aborting"), true);
            if (state == RunState.CancelRequested)
                return (Loc.T("Progress.Status.CancelRequested", pkg.FullName), true);
            string text = phase switch
            {
                UpgradePhase.Downloading => percent is int p ? Loc.T("Progress.Status.Downloading", p) : Loc.T("Progress.Status.DownloadingNoPercent"),
                UpgradePhase.Installing => Loc.T("Progress.Status.Installing"),
                UpgradePhase.Finalizing => Loc.T("Progress.Status.Finalizing"),
                _ => Loc.T("Progress.Status.Starting")
            };
            return (text, false);
        }

        private string SummaryText()
        {
            var parts = new List<string> { Loc.T("Progress.Sum.Ok", okCount), Loc.T("Progress.Sum.Fail", failCount) };
            if (skippedCount > 0) parts.Add(Loc.T("Progress.Sum.Skipped", skippedCount));
            if (rebootCount > 0) parts.Add(Loc.T("Progress.Reboot"));
            return string.Join(" · ", parts);
        }

        private void SetButton(string text, bool enabled, bool danger, bool primary)
        {
            cancelButton.Text = text;
            // Translated texts differ in length: the button grows with its text
            int width = Math.Max(S(104), TextRenderer.MeasureText(text, cancelButton.Font).Width + S(32));
            if (cancelButton.Width != width)
            {
                cancelButton.Width = width;
                LayoutFootRight();
            }
            cancelButton.Enabled = enabled;
            cancelButton.FlatAppearance.BorderColor = danger ? pal.Fail : primary ? pal.Accent : pal.BtnLine;
            cancelButton.BackColor = primary ? pal.Accent : pal.Btn;
            cancelButton.ForeColor = primary ? pal.OnAccent : danger ? pal.Fail : pal.Text;
        }

        private void PositionVersionLabel()
        {
            versionLabel.Location = new Point(nameLabel.Right + S(6), nameLabel.Top + S(5));
        }

        private void LayoutFootRight()
        {
            cancelButton.Location = new Point(footPanel.ClientSize.Width - S(16) - cancelButton.Width, S(10));
            showListBox.Location = new Point(cancelButton.Left - S(14) - showListBox.PreferredSize.Width, S(16));
        }

        private void FitLastColumn()
        {
            if (list.Columns.Count < 4) return;
            int width = list.ClientSize.Width - list.Columns[0].Width - list.Columns[1].Width - list.Columns[2].Width;
            if (width > 0 && list.Columns[3].Width != width) list.Columns[3].Width = width;
        }

        private void LayoutFootLabels()
        {
            okLabel.Location = new Point(S(16), okLabel.Top);
            failLabel.Location = new Point(okLabel.Right + S(10), failLabel.Top);
            skipLabel.Location = new Point(failLabel.Right + S(10), skipLabel.Top);
        }

        // ------------------------------------------------------------------ construction

        private void BuildFooter()
        {
            footPanel.Dock = DockStyle.Bottom;
            footPanel.Height = S(52);
            footPanel.BackColor = pal.Foot;
            footPanel.Paint += (_, e) => { using var pen = new Pen(pal.Line); e.Graphics.DrawLine(pen, 0, 0, footPanel.Width, 0); };

            foreach (var (label, color) in new[] { (okLabel, pal.Ok), (failLabel, pal.Fail), (skipLabel, pal.Sub) })
            {
                label.AutoSize = true;
                label.ForeColor = color;
                label.BackColor = Color.Transparent;
                label.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                label.Location = new Point(0, S(16));
                if (label is CountLabel) label.Padding = new Padding(S(18), 0, 0, 0); // room for the drawn symbol
                footPanel.Controls.Add(label);
            }

            cancelButton.FlatStyle = FlatStyle.Flat;
            cancelButton.FlatAppearance.BorderSize = 1;
            cancelButton.Size = new Size(S(104), S(32));
            cancelButton.UseVisualStyleBackColor = false;
            cancelButton.Click += (_, _) => OnCancelClicked();
            footPanel.Controls.Add(cancelButton);

            showListBox.Text = Loc.T("Progress.ShowList");
            showListBox.AutoSize = true;
            showListBox.Checked = listVisible;
            showListBox.ForeColor = pal.Text;
            showListBox.BackColor = Color.Transparent;
            showListBox.CheckedChanged += (_, _) =>
            {
                listVisible = showListBox.Checked;
                ApplyListVisibility();
                ShowListChanged?.Invoke(listVisible);
            };
            footPanel.Controls.Add(showListBox);

            footPanel.Resize += (_, _) => LayoutFootRight();
            ClientSize = new Size(S(520), S(152));
            LayoutFootRight();
        }

        private void BuildBody()
        {
            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(S(16), S(14), S(16), S(8)), BackColor = pal.Win };

            // list in a bordered field
            fieldPanel.Dock = DockStyle.Fill;
            fieldPanel.Padding = new Padding(1);
            fieldPanel.BackColor = pal.FieldLine;
            list.Dock = DockStyle.Fill;
            list.BorderStyle = BorderStyle.None;
            list.View = View.Details;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.FullRowSelect = true;
            list.HideSelection = true;
            list.OwnerDraw = true;
            list.ShowItemToolTips = true;
            list.BackColor = pal.Field;
            list.ForeColor = pal.Text;
            list.Font = new Font("Segoe UI", 8.5f);
            list.Columns.Add("", S(30));
            list.Columns.Add(Loc.T("Progress.Col.Package"), S(170));
            list.Columns.Add(Loc.T("Progress.Col.Version"), S(150));
            list.Columns.Add(Loc.T("Progress.Col.Result"), S(110));
            list.ClientSizeChanged += (_, _) => FitLastColumn();
            list.DrawColumnHeader += DrawHeader;
            list.DrawSubItem += DrawSubItem;
            list.DrawItem += (_, e) => { }; // subitems draw everything
            fieldPanel.Controls.Add(list);

            // current package
            currentPanel.Dock = DockStyle.Bottom;
            currentPanel.Height = S(78);
            currentPanel.BackColor = pal.Win;
            nameLabel.AutoSize = true;
            nameLabel.Font = new Font("Segoe UI Semibold", 12f);
            nameLabel.Location = new Point(0, S(2));
            nameLabel.SizeChanged += (_, _) => PositionVersionLabel();
            versionLabel.AutoSize = true;
            versionLabel.ForeColor = pal.Sub;
            counterLabel.AutoSize = true;
            counterLabel.ForeColor = pal.Sub;
            counterLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            counterLabel.TextChanged += (_, _) => counterLabel.Left = currentPanel.Width - counterLabel.PreferredWidth;
            counterLabel.Location = new Point(S(430), S(7));
            statusLabel.AutoSize = false;
            statusLabel.Location = new Point(0, S(30));
            statusLabel.Size = new Size(S(488), S(20));
            statusLabel.ForeColor = pal.Sub;
            bar.Location = new Point(0, S(56));
            bar.Size = new Size(S(488), S(6));
            bar.Track = pal.Track;
            bar.Fill = pal.Accent;
            currentPanel.Controls.AddRange(new Control[] { nameLabel, versionLabel, counterLabel, statusLabel, bar });

            body.Controls.Add(fieldPanel);   // Fill first, then the edge-docked panel
            body.Controls.Add(currentPanel);
            Controls.Add(body);
            Controls.Add(footPanel);
        }

        private void ApplyListVisibility()
        {
            fieldPanel.Visible = listVisible;
            ClientSize = new Size(S(520), S(listVisible ? 354 : 152));
            if (listVisible && list.Items.Count > 0) list.Items[^1].EnsureVisible();
        }

        // ------------------------------------------------------------------ owner drawing

        private void DrawHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var back = new SolidBrush(pal.Field)) e.Graphics.FillRectangle(back, e.Bounds);
            using (var pen = new Pen(pal.FieldLine)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var bounds = Rectangle.Inflate(e.Bounds, -S(4), 0);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", list.Font, bounds, pal.Sub,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            if (e.Item?.Tag is not Row row) return;
            Color back = row.Ok || row.Running ? pal.Field : Blend(pal.Field, pal.Fail, 0.10);
            using (var brush = new SolidBrush(back)) e.Graphics.FillRectangle(brush, e.Bounds);

            Color color = e.ColumnIndex switch
            {
                0 => row.Running ? pal.Accent : row.Ok ? pal.Ok : pal.Fail,
                1 => pal.Text,
                3 => row.Running ? pal.Accent : row.Ok ? (row.Warn ? pal.Warn : pal.Sub) : pal.Fail,
                _ => pal.Sub
            };
            var font = e.ColumnIndex == 1 ? new Font(list.Font, FontStyle.Bold) : list.Font;
            if (e.ColumnIndex == 0)
            {
                float size = S(10);
                var box = new RectangleF(e.Bounds.X + (e.Bounds.Width - size) / 2, e.Bounds.Y + (e.Bounds.Height - size) / 2, size, size);
                DrawGlyph(e.Graphics, row.Running ? GlyphKind.Running : row.Ok ? GlyphKind.Check : GlyphKind.Cross, box, color, S(1) * 1.5f);
                return;
            }
            string text = e.SubItem?.Text ?? "";
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
                        | (e.ColumnIndex == 0 ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, text, font, Rectangle.Inflate(e.Bounds, -S(4), 0), color, flags);
            if (font != list.Font) font.Dispose();
        }

        // ------------------------------------------------------------------ closing

        private void OnCancelClicked()
        {
            if (finished) Close();
            else CancelRequested?.Invoke();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // While the run is active, closing the window counts as Cancel (1st soft, 2nd hard)
            if (!finished && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                CancelRequested?.Invoke();
            }
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (pal.Dark)
            {
                int on = 1;
                DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
            }
        }

        // ------------------------------------------------------------------ helpers

        private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

        private static Color Rgb(int rgb) => Color.FromArgb(0xFF, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

        private static Color Blend(Color under, Color over, double amount)
            => Color.FromArgb(
                (int)(under.R + (over.R - under.R) * amount),
                (int)(under.G + (over.G - under.G) * amount),
                (int)(under.B + (over.B - under.B) * amount));

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private sealed class BufferedListView : ListView
        {
            public BufferedListView() { DoubleBuffered = true; }
        }

        private enum GlyphKind { Check, Cross, Running }

        // Thin vector symbols instead of the heavy ✔/✖ font glyphs
        private static void DrawGlyph(Graphics g, GlyphKind kind, RectangleF box, Color color, float width)
        {
            var mode = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(color, width) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
            PointF P(float x, float y) => new(box.X + box.Width * x, box.Y + box.Height * y);
            if (kind == GlyphKind.Running)
            {
                // Open ring: the package is in progress
                g.DrawArc(pen, box.X + width / 2, box.Y + width / 2, box.Width - width, box.Height - width, -60, 280);
            }
            else if (kind == GlyphKind.Check)
            {
                g.DrawLines(pen, new[] { P(0.05f, 0.55f), P(0.38f, 0.88f), P(0.95f, 0.15f) });
            }
            else
            {
                g.DrawLine(pen, P(0.12f, 0.12f), P(0.88f, 0.88f));
                g.DrawLine(pen, P(0.88f, 0.12f), P(0.12f, 0.88f));
            }
            g.SmoothingMode = mode;
        }

        // Count with a drawn symbol in the left padding
        private sealed class CountLabel : Label
        {
            private readonly GlyphKind kind;
            public CountLabel(GlyphKind kind) { this.kind = kind; }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                float size = Font.Height * 0.62f;
                var box = new RectangleF(1, (Height - size) / 2f + 1, size, size);
                DrawGlyph(e.Graphics, kind, box, ForeColor, Math.Max(1.4f, DeviceDpi / 96f * 1.5f));
            }
        }

        // Slim progress bar (6 px, rounded) as in the mock
        private sealed class ThinBar : Control
        {
            private double value;
            public Color Track { get; set; }
            public Color Fill { get; set; }

            public ThinBar()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            public double Value
            {
                get => value;
                set { this.value = Math.Clamp(value, 0, 1); Invalidate(); }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent?.BackColor ?? BackColor);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var track = new SolidBrush(Track);
                using var fill = new SolidBrush(Fill);
                var full = new RectangleF(0, 0, Width - 1, Height - 1);
                using (var path = Round(full)) e.Graphics.FillPath(track, path);
                if (value > 0)
                {
                    var part = new RectangleF(0, 0, (float)Math.Max(Height, (Width - 1) * value), Height - 1);
                    using var path = Round(part);
                    e.Graphics.FillPath(fill, path);
                }
            }

            private static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF r)
            {
                float d = r.Height;
                var path = new System.Drawing.Drawing2D.GraphicsPath();
                path.AddArc(r.X, r.Y, d, d, 90, 180);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 180);
                path.CloseFigure();
                return path;
            }
        }
    }
}
