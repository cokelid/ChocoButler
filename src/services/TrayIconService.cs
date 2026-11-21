using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ChocoButler
{
    // The order of the first three entries matches the style dropdown in SettingsForm.
    public enum IconStyle
    {
        Original,
        Classic,
        Animated,
        ColorAnimated // Legacy preview value: migrated to Animated with all colors on when the settings are loaded
    }

    public enum TrayState
    {
        Idle,
        UpdatesAvailable,
        Checking,
        Installing
    }

    // Applies the icon for the current settings, state and Windows taskbar theme to the tray icon and runs the installing spinner.
    public sealed class TrayIconService : IDisposable
    {
        private const int SpinnerFrameCount = 4;
        private const int SpinnerIntervalMs = 350;

        private readonly NotifyIcon trayIcon;
        private readonly System.Windows.Forms.Timer spinnerTimer = new() { Interval = SpinnerIntervalMs };
        private readonly Dictionary<string, Icon?> iconCache = new();
        private readonly SynchronizationContext? uiContext = SynchronizationContext.Current;
        private Settings settings;
        private TrayState state = TrayState.Idle;
        private int spinnerFrame = 0;

        public TrayIconService(NotifyIcon trayIcon, Settings settings)
        {
            this.trayIcon = trayIcon;
            this.settings = settings;
            spinnerTimer.Tick += (s, e) =>
            {
                spinnerFrame = (spinnerFrame + 1) % SpinnerFrameCount;
                Apply();
            };
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
            Apply();
        }

        // Call after the settings have changed (style or colors)
        public void ApplySettings(Settings newSettings)
        {
            settings = newSettings;
            Apply();
        }

        public void SetState(TrayState newState)
        {
            if (state == newState) return;
            state = newState;
            spinnerFrame = 0;
            Apply();
        }

        private void Apply()
        {
            bool spinning = settings.IconStyle == IconStyle.Animated && state == TrayState.Installing;
            if (spinning != spinnerTimer.Enabled)
            {
                spinnerTimer.Enabled = spinning;
            }

            string? resource = IconCatalog.GetResourceName(settings.IconStyle, state, IconCatalog.UsesColor(settings, state), spinnerFrame, IconCatalog.TaskbarUsesLightTheme());
            if (resource == null) return; // Classic and Original keep the last icon while checking or installing
            var icon = GetIcon(resource);
            if (icon != null) trayIcon.Icon = icon;
        }

        // Icons are cached per resource. A missing resource is cached as null (and logged once by the catalog).
        private Icon? GetIcon(string fileName)
        {
            if (!iconCache.TryGetValue(fileName, out var icon))
            {
                icon = IconCatalog.Load(fileName, SystemInformation.SmallIconSize);
                iconCache[fileName] = icon;
            }
            return icon;
        }

        private void SystemEvents_UserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.VisualStyle) return;
            // Raised on another thread: switch to the UI thread before touching the NotifyIcon
            if (uiContext != null) uiContext.Post(_ => Apply(), null);
            else Apply();
        }

        public void Dispose()
        {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            spinnerTimer.Dispose();
            foreach (var icon in iconCache.Values) icon?.Dispose();
            iconCache.Clear();
        }
    }
}
