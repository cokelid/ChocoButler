using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ChocoButler
{
    public partial class SettingsForm : Form
    {
        private Settings settings;
        private NumericUpDown checkIntervalNumeric = null!;
        private CheckBox showNotificationsCheckBox = null!;
        private CheckBox startWithWindowsCheckBox = null!;
        private Button saveButton = null!;
        private Button cancelButton = null!;
        private CheckBox periodicChecksCheckBox = null!;
        private ComboBox iconStyleComboBox = null!;
        private ComboBox themeComboBox = null!;
        private ComboBox languageComboBox = null!;
        private Label checkIntervalLabel = null!;
        private Label hoursLabel = null!;
        private static readonly TrayState[] PreviewStates = { TrayState.Idle, TrayState.Checking, TrayState.Installing, TrayState.UpdatesAvailable };
        private static readonly string[] PreviewKeys = { "Preview.Idle", "Preview.Checking", "Preview.Installing", "Preview.Updates" };
        private readonly PictureBox[] previewTiles = new PictureBox[PreviewStates.Length];
        private readonly Label[] previewCaptions = new Label[PreviewStates.Length];
        private readonly CheckBox[] colorCheckBoxes = new CheckBox[PreviewStates.Length];
        private readonly string?[] previewResources = new string?[PreviewStates.Length];
        private System.Windows.Forms.Timer previewTimer = null!;
        private int previewFrame = 0;

        public SettingsForm(Settings currentSettings)
        {
            settings = currentSettings;
            InitializeComponents();
            LoadSettings();
            ThemeService.ApplyToForm(this, ThemeService.IsLight(settings.Theme));
        }

        private void InitializeComponents()
        {
            this.Text = Loc.T("Settings.Title");
            this.ClientSize = new System.Drawing.Size(420, 300); // Width and height are adjusted below to the content
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;

            int y = 20;
            int spacing = 32;

            // Periodic checks checkbox (now at the top)
            periodicChecksCheckBox = new CheckBox
            {
                Text = Loc.T("Settings.Periodic"),
                Location = new System.Drawing.Point(20, y),
                AutoSize = true,
                Checked = true
            };
            periodicChecksCheckBox.CheckedChanged += PeriodicChecksCheckBox_CheckedChanged;
            y += spacing;

            // Check interval label and numeric
            checkIntervalLabel = new Label
            {
                Text = Loc.T("Settings.CheckEvery"),
                Location = new System.Drawing.Point(20, y),
                AutoSize = true
            };

            checkIntervalNumeric = new NumericUpDown
            {
                Location = new System.Drawing.Point(checkIntervalLabel.PreferredWidth + 28, y - 2),
                Size = new System.Drawing.Size(60, 20),
                Minimum = 1,
                Maximum = 999,
                Value = 1
            };

            hoursLabel = new Label
            {
                Text = Loc.T("Settings.Hours"),
                Location = new System.Drawing.Point(checkIntervalNumeric.Right + 10, y),
                AutoSize = true
            };
            y += spacing;

            // Show notifications checkbox
            showNotificationsCheckBox = new CheckBox
            {
                Text = Loc.T("Settings.ShowNotifications"),
                Location = new System.Drawing.Point(20, y),
                AutoSize = true,
                Checked = true
            };
            y += spacing;

            // Start with Windows checkbox
            startWithWindowsCheckBox = new CheckBox
            {
                Text = Loc.T("Settings.StartWithWindows"),
                Location = new System.Drawing.Point(20, y),
                AutoSize = true,
                // This setting is not stored in the settings file, but reflects the state of the Windows Startup folder.
                Checked = SettingsManager.IsStartupShortcutPresent()
            };
            y += spacing;

            // The dropdowns share one label column, as wide as the longest (translated) label
            var iconStyleLabel = new Label { Text = Loc.T("Settings.IconStyle"), AutoSize = true };
            var themeLabel = new Label { Text = Loc.T("Settings.Theme"), AutoSize = true };
            var languageLabel = new Label { Text = Loc.T("Settings.Language"), AutoSize = true };
            int comboX = 20 + Math.Max(iconStyleLabel.PreferredWidth, Math.Max(themeLabel.PreferredWidth, languageLabel.PreferredWidth)) + 10;

            // Icon style dropdown (order matches the IconStyle enum)
            iconStyleLabel.Location = new System.Drawing.Point(20, y + 3);
            iconStyleComboBox = new ComboBox
            {
                Location = new System.Drawing.Point(comboX, y),
                Size = new System.Drawing.Size(200, 21),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            iconStyleComboBox.Items.AddRange(new object[] { Loc.T("Settings.Style.Original"), Loc.T("Settings.Style.Classic"), Loc.T("Settings.Style.Animated") });
            iconStyleComboBox.SelectedIndexChanged += (s, e) => UpdatePreview();
            y += spacing;

            // Theme dropdown (order matches the AppTheme enum): applies to the tray menu and the upgrade window
            themeLabel.Location = new System.Drawing.Point(20, y + 3);
            themeComboBox = new ComboBox
            {
                Location = new System.Drawing.Point(comboX, y),
                Size = new System.Drawing.Size(200, 21),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            themeComboBox.Items.AddRange(new object[] { Loc.T("Settings.Theme.System"), Loc.T("Settings.Theme.Light"), Loc.T("Settings.Theme.Dark") });
            themeComboBox.SelectedIndexChanged += (s, e) => ThemeService.ApplyToForm(this, ThemeService.IsLight((AppTheme)themeComboBox.SelectedIndex));
            y += spacing;

            // Language dropdown: first entry follows Windows, then the languages of Loc.Languages (names in their own language).
            // Takes effect after saving.
            languageLabel.Location = new System.Drawing.Point(20, y + 3);
            languageComboBox = new ComboBox
            {
                Location = new System.Drawing.Point(comboX, y),
                Size = new System.Drawing.Size(200, 21),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            languageComboBox.Items.Add(Loc.T("Settings.Language.System"));
            foreach (var (_, nativeName) in Loc.Languages) languageComboBox.Items.Add(nativeName);
            y += spacing;

            // Preview of the icons per state on a tile in the taskbar color. The checkboxes only apply to "Animated".
            var previewControls = new List<Control>();
            var tileColor = IconCatalog.TaskbarUsesLightTheme() ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
            for (int i = 0; i < PreviewStates.Length; i++)
            {
                int x = 20 + i * 104;
                previewTiles[i] = new PictureBox
                {
                    Location = new System.Drawing.Point(x + 24, y),
                    Size = new System.Drawing.Size(56, 56),
                    SizeMode = PictureBoxSizeMode.CenterImage,
                    BackColor = tileColor
                };
                previewCaptions[i] = new Label
                {
                    Location = new System.Drawing.Point(x, y + 60),
                    Size = new System.Drawing.Size(104, 44), // room for two to three lines of translated text
                    TextAlign = ContentAlignment.TopCenter
                };
                colorCheckBoxes[i] = new CheckBox
                {
                    Text = Loc.T("Settings.Color"),
                    Location = new System.Drawing.Point(x + 18, y + 108),
                    AutoSize = true
                };
                colorCheckBoxes[i].CheckedChanged += (s, e) => UpdatePreview();
                previewControls.AddRange(new Control[] { previewTiles[i], previewCaptions[i], colorCheckBoxes[i] });
            }
            y += 140;

            // The installing spinner is animated in the preview as well
            previewTimer = new System.Windows.Forms.Timer { Interval = 350 };
            previewTimer.Tick += (s, e) =>
            {
                previewFrame = (previewFrame + 1) % 4;
                UpdatePreview();
            };
            previewTimer.Start();

            // Buttons (positioned below, once the width is known)
            saveButton = new Button
            {
                Text = Loc.T("Settings.Save"),
                Size = new System.Drawing.Size(90, 25),
                DialogResult = DialogResult.OK
            };
            saveButton.Click += SaveButton_Click;

            cancelButton = new Button
            {
                Text = Loc.T("Btn.Cancel"),
                Size = new System.Drawing.Size(90, 25),
                DialogResult = DialogResult.Cancel
            };

            // Add controls to form
            this.Controls.AddRange(new Control[]
            {
                periodicChecksCheckBox,
                checkIntervalLabel,
                checkIntervalNumeric,
                hoursLabel,
                showNotificationsCheckBox,
                startWithWindowsCheckBox,
                iconStyleLabel,
                iconStyleComboBox,
                themeLabel,
                themeComboBox,
                languageLabel,
                languageComboBox,
                saveButton,
                cancelButton
            });
            this.Controls.AddRange(previewControls.ToArray());

            // Width follows the widest control (translations differ in length), the buttons sit at the right edge
            int width = 420;
            foreach (Control control in this.Controls)
            {
                if (control is not Button) width = Math.Max(width, control.Right + 20);
            }
            saveButton.Location = new System.Drawing.Point(width - 20 - 90 - 10 - 90, y);
            cancelButton.Location = new System.Drawing.Point(width - 20 - 90, y);

            this.AcceptButton = saveButton;
            this.CancelButton = cancelButton;
            this.ClientSize = new System.Drawing.Size(width, saveButton.Bottom + 15);

            PeriodicChecksCheckBox_CheckedChanged(null, EventArgs.Empty); // enable/disable the interval controls
        }

        private void LoadSettings()
        {
            checkIntervalNumeric.Value = settings.CheckIntervalHours;
            showNotificationsCheckBox.Checked = settings.ShowNotifications;
            periodicChecksCheckBox.Checked = settings.PeriodicChecksEnabled;
            iconStyleComboBox.SelectedIndex = Math.Min((int)settings.IconStyle, iconStyleComboBox.Items.Count - 1);
            themeComboBox.SelectedIndex = Math.Min((int)settings.Theme, themeComboBox.Items.Count - 1);
            int languageIndex = Array.FindIndex(Loc.Languages, l => string.Equals(l.Code, settings.Language, StringComparison.OrdinalIgnoreCase));
            languageComboBox.SelectedIndex = languageIndex + 1; // 0 = system default
            colorCheckBoxes[0].Checked = settings.ColorNormal;
            colorCheckBoxes[1].Checked = settings.ColorChecking;
            colorCheckBoxes[2].Checked = settings.ColorInstalling;
            colorCheckBoxes[3].Checked = settings.ColorUpdates;
            UpdatePreview();
        }

        // Shows the icon of each state for the selected style. Only the Animated style can be colored per state.
        private void UpdatePreview()
        {
            var style = iconStyleComboBox.SelectedIndex >= 0 ? (IconStyle)iconStyleComboBox.SelectedIndex : IconStyle.Classic;
            bool light = IconCatalog.TaskbarUsesLightTheme();
            for (int i = 0; i < PreviewStates.Length; i++)
            {
                colorCheckBoxes[i].Enabled = style == IconStyle.Animated;
                string? resource = IconCatalog.GetResourceName(style, PreviewStates[i], colorCheckBoxes[i].Checked, previewFrame, light);
                previewCaptions[i].Text = resource == null ? $"{Loc.T(PreviewKeys[i])}{Environment.NewLine}{Loc.T("Preview.KeepsIcon")}" : Loc.T(PreviewKeys[i]);
                if (resource == previewResources[i]) continue;

                previewResources[i] = resource;
                var old = previewTiles[i].Image;
                using var icon = resource == null ? null : IconCatalog.Load(resource, new Size(48, 48));
                previewTiles[i].Image = icon?.ToBitmap();
                old?.Dispose();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            previewTimer.Dispose();
            foreach (var tile in previewTiles) tile.Image?.Dispose();
            base.OnFormClosed(e);
        }

        private void SaveButton_Click(object? sender, EventArgs e)
        {
            settings.CheckIntervalHours = (int)checkIntervalNumeric.Value;
            settings.ShowNotifications = showNotificationsCheckBox.Checked;
            settings.PeriodicChecksEnabled = periodicChecksCheckBox.Checked;
            settings.IconStyle = (IconStyle)iconStyleComboBox.SelectedIndex;
            settings.Theme = (AppTheme)themeComboBox.SelectedIndex;
            settings.Language = languageComboBox.SelectedIndex <= 0 ? Loc.SystemLanguage : Loc.Languages[languageComboBox.SelectedIndex - 1].Code;
            settings.ColorNormal = colorCheckBoxes[0].Checked;
            settings.ColorChecking = colorCheckBoxes[1].Checked;
            settings.ColorInstalling = colorCheckBoxes[2].Checked;
            settings.ColorUpdates = colorCheckBoxes[3].Checked;
            // The 'Start with Windows' setting is not stored in the settings file, but reflects the state of the Windows Startup folder.
            SettingsManager.SetStartupShortcut(startWithWindowsCheckBox.Checked);
            
            SettingsManager.Save(settings);
        }

        public Settings GetUpdatedSettings()
        {
            return settings;
        }

        private void PeriodicChecksCheckBox_CheckedChanged(object? sender, EventArgs e)
        {
            // Enable/disable interval controls based on periodic checks
            var enabled = periodicChecksCheckBox.Checked;
            checkIntervalLabel.Enabled = enabled;
            checkIntervalNumeric.Enabled = enabled;
            hoursLabel.Enabled = enabled;
        }
    }
}
