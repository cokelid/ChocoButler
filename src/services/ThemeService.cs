using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ChocoButler
{
    // The order matches the theme dropdown in SettingsForm.
    public enum AppTheme
    {
        System,
        Light,
        Dark
    }

    // Resolves the configured theme to light/dark and colors the tray context menu accordingly.
    public static class ThemeService
    {
        // System follows the Windows app mode (not the taskbar theme, which only matters for the tray icon)
        public static bool IsLight(AppTheme theme) => theme switch
        {
            AppTheme.Light => true,
            AppTheme.Dark => false,
            _ => SystemUsesLightApps()
        };

        public static bool SystemUsesLightApps()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
            }
            catch { return true; }
        }

        // The configured theme, kept up to date by the tray app. Used by dialogs that have no access to the settings.
        public static AppTheme Current { get; set; } = AppTheme.System;

        public static bool CurrentIsLight => IsLight(Current);

        // Colors a form and all its controls. Light restores the default Windows look, so it can be called again to switch.
        public static void ApplyToForm(Form form, bool light)
        {
            form.BackColor = light ? SystemColors.Control : DarkMenuColors.Background;
            form.ForeColor = light ? SystemColors.ControlText : DarkMenuColors.Text;
            ApplyToControls(form.Controls, light);

            void SetTitleBar() => SetDarkTitleBar(form.Handle, !light);
            if (form.IsHandleCreated) SetTitleBar();
            else form.HandleCreated += (s, e) => SetTitleBar();
        }

        private static void ApplyToControls(Control.ControlCollection controls, bool light)
        {
            foreach (Control control in controls)
            {
                switch (control)
                {
                    case Button button:
                        button.FlatStyle = light ? FlatStyle.Standard : FlatStyle.Flat;
                        button.FlatAppearance.BorderColor = DarkMenuColors.Border;
                        button.UseVisualStyleBackColor = light;
                        if (!light) button.BackColor = DarkMenuColors.Button;
                        button.ForeColor = light ? SystemColors.ControlText : DarkMenuColors.Text;
                        break;
                    case ComboBox or NumericUpDown:
                        if (control is ComboBox combo) combo.FlatStyle = light ? FlatStyle.Standard : FlatStyle.Flat;
                        control.BackColor = light ? SystemColors.Window : DarkMenuColors.Field;
                        control.ForeColor = light ? SystemColors.WindowText : DarkMenuColors.Text;
                        break;
                    case PictureBox:
                        break; // e.g. the icon preview tiles have their own colors
                    default:
                        control.ForeColor = light ? SystemColors.ControlText : DarkMenuColors.Text;
                        break;
                }
                ApplyToControls(control.Controls, light);
            }
        }

        private static void SetDarkTitleBar(IntPtr handle, bool dark)
        {
            int value = dark ? 1 : 0;
            DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref value, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private static readonly ToolStripRenderer DarkRenderer = new DarkMenuRenderer();

        // Colors the menu and its submenus. Light keeps the default Windows look.
        public static void ApplyToMenu(ToolStripDropDown menu, bool light)
        {
            if (light)
            {
                menu.RenderMode = ToolStripRenderMode.ManagerRenderMode;
                menu.ResetBackColor();
                menu.ResetForeColor();
            }
            else
            {
                menu.Renderer = DarkRenderer;
                menu.BackColor = DarkMenuColors.Background;
                menu.ForeColor = DarkMenuColors.Text;
            }

            foreach (ToolStripItem item in menu.Items)
            {
                if (item is ToolStripDropDownItem { HasDropDownItems: true } parent)
                {
                    ApplyToMenu(parent.DropDown, light);
                }
            }
        }

        private static class DarkMenuColors
        {
            public static readonly Color Background = Color.FromArgb(0x2b, 0x2b, 0x2b);
            public static readonly Color Field = Color.FromArgb(0x20, 0x20, 0x20);
            public static readonly Color Button = Color.FromArgb(0x37, 0x37, 0x37);
            public static readonly Color Hover = Color.FromArgb(0x3d, 0x3d, 0x3d);
            public static readonly Color Border = Color.FromArgb(0x4a, 0x4a, 0x4a);
            public static readonly Color Separator = Color.FromArgb(0x45, 0x45, 0x45);
            public static readonly Color Text = Color.FromArgb(0xf2, 0xf2, 0xf2);
            public static readonly Color Disabled = Color.FromArgb(0x8a, 0x8a, 0x8a);
        }

        private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColorTable()) { RoundedEdges = false; }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? DarkMenuColors.Text : DarkMenuColors.Disabled;
                base.OnRenderItemText(e);
            }

            // The icon column would otherwise stay white
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
            {
                using var brush = new SolidBrush(DarkMenuColors.Background);
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = e.Item?.Enabled == false ? DarkMenuColors.Disabled : DarkMenuColors.Text;
                base.OnRenderArrow(e);
            }
        }

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            public DarkColorTable() { UseSystemColors = false; }

            public override Color ToolStripDropDownBackground => DarkMenuColors.Background;
            public override Color MenuBorder => DarkMenuColors.Border;
            public override Color MenuItemBorder => DarkMenuColors.Hover;
            public override Color MenuItemSelected => DarkMenuColors.Hover;
            public override Color MenuItemSelectedGradientBegin => DarkMenuColors.Hover;
            public override Color MenuItemSelectedGradientEnd => DarkMenuColors.Hover;
            public override Color MenuItemPressedGradientBegin => DarkMenuColors.Hover;
            public override Color MenuItemPressedGradientMiddle => DarkMenuColors.Hover;
            public override Color MenuItemPressedGradientEnd => DarkMenuColors.Hover;
            public override Color ImageMarginGradientBegin => DarkMenuColors.Background;
            public override Color ImageMarginGradientMiddle => DarkMenuColors.Background;
            public override Color ImageMarginGradientEnd => DarkMenuColors.Background;
            public override Color SeparatorDark => DarkMenuColors.Separator;
            public override Color SeparatorLight => DarkMenuColors.Separator;
            public override Color CheckBackground => DarkMenuColors.Hover;
        }
    }
}
