using System;
using System.Drawing;
using System.Windows.Forms;

namespace ChocoButler
{
    // Drop-in for MessageBox.Show that follows the app theme. The native message box cannot be colored,
    // so the dark theme uses a simple form; light and unsupported button sets use the native one.
    public static class ThemedMessageBox
    {
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        {
            if (ThemeService.CurrentIsLight || buttons > MessageBoxButtons.YesNo)
            {
                return MessageBox.Show(text, caption, buttons, icon);
            }

            using var dialog = new DialogForm(text, caption, buttons, icon);
            return dialog.ShowDialog();
        }

        private sealed class DialogForm : Form
        {
            public DialogForm(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
            {
                Text = caption;
                Font = SystemFonts.MessageBoxFont ?? Font;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                StartPosition = FormStartPosition.CenterScreen;

                var systemIcon = icon switch
                {
                    MessageBoxIcon.Error => SystemIcons.Error,
                    MessageBoxIcon.Warning => SystemIcons.Warning,
                    MessageBoxIcon.Question => SystemIcons.Question,
                    MessageBoxIcon.Information => SystemIcons.Information,
                    _ => null
                };

                const int margin = 20;
                int textLeft = margin;
                var pictureBox = new PictureBox { Location = new Point(margin, margin), Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.CenterImage };
                if (systemIcon != null)
                {
                    pictureBox.Image = systemIcon.ToBitmap();
                    textLeft += 32 + 14;
                    Controls.Add(pictureBox);
                }

                var textSize = TextRenderer.MeasureText(text, Font, new Size(420, 0), TextFormatFlags.WordBreak);
                var label = new Label
                {
                    Text = text,
                    AutoSize = false,
                    Location = new Point(textLeft, margin + (systemIcon != null && textSize.Height < 32 ? (32 - textSize.Height) / 2 : 0)),
                    Size = new Size(Math.Max(textSize.Width, 160), textSize.Height)
                };
                Controls.Add(label);

                int contentBottom = Math.Max(label.Bottom, systemIcon != null ? pictureBox.Bottom : 0);
                var footer = new Panel { Dock = DockStyle.Bottom, Height = 52 };
                Controls.Add(footer);

                var results = buttons switch
                {
                    MessageBoxButtons.OKCancel => new[] { DialogResult.OK, DialogResult.Cancel },
                    MessageBoxButtons.YesNo => new[] { DialogResult.Yes, DialogResult.No },
                    _ => new[] { DialogResult.OK }
                };
                int width = Math.Max(textLeft + label.Width + margin, results.Length * 87 + margin);
                for (int i = 0; i < results.Length; i++)
                {
                    var button = new Button
                    {
                        Text = Loc.T(results[i] switch { DialogResult.Yes => "Btn.Yes", DialogResult.No => "Btn.No", DialogResult.Cancel => "Btn.Cancel", _ => "Btn.OK" }),
                        DialogResult = results[i],
                        Size = new Size(75, 25),
                        Location = new Point(width - margin - (results.Length - i) * 87 + 12, 14)
                    };
                    footer.Controls.Add(button);
                    if (i == 0) AcceptButton = button;
                    if (i == results.Length - 1 && results.Length > 1) CancelButton = button;
                }

                ClientSize = new Size(width, contentBottom + margin + footer.Height);
                ThemeService.ApplyToForm(this, false);
                footer.BackColor = Color.FromArgb(0x1c, 0x1c, 0x1c);
            }
        }
    }
}
