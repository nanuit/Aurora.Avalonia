using System;
using System.Linq;
using Aurora.Configs;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using NLog;

namespace Aurora.Avalonia.Behaviors
{
    /// <summary>
    /// stored size, position and state of a window
    /// </summary>
    public class StoredWindowState
    {
        public double Height { get; set; }
        public double Width { get; set; }
        public double Top { get; set; }
        public double Left { get; set; }
        public WindowState State { get; set; }
        public bool Stored { get; set; }
    }

    /// <summary>
    /// Restores the position of a window when it is opened and stores it when it is closed.
    /// The file is in the local profile: context / name
    /// </summary>
    public sealed class WindowPlacement
    {
        private const double c_MinimumSize = 100;
        private readonly Logger m_Log = LogManager.GetCurrentClassLogger();
        private readonly Window m_Window;
        private readonly ConfigJson<StoredWindowState> m_Config;
        private readonly StoredWindowState m_State;

        // last bounds while the window was in normal state (Avalonia has no RestoreBounds)
        private PixelPoint m_NormalPosition;
        private Size m_NormalSize;

        private WindowPlacement(Window window, string context, string name)
        {
            m_Window = window;
            m_Config = new ConfigJson<StoredWindowState>(ConfigType.LocalProfile, context, name);
            m_State = m_Config.Load();
            m_Window.Opened += (_, _) => Restore();
            m_Window.Closed += (_, _) => Store();
            m_Window.PositionChanged += (_, _) => RememberNormalBounds();
            m_Window.SizeChanged += (_, _) => RememberNormalBounds();
        }

        /// <summary>
        /// manages the placement of the window, to be called before it is shown
        /// </summary>
        /// <param name="window">window to manage</param>
        /// <param name="context">directory in the local profile, usually the name of the application</param>
        /// <param name="name">file name, has to be different for every window</param>
        public static void Manage(Window window, string context, string name)
        {
            _ = new WindowPlacement(window, context, name);
        }

        private void RememberNormalBounds()
        {
            if (m_Window.WindowState != WindowState.Normal)
                return;
            m_NormalPosition = m_Window.Position;
            m_NormalSize = m_Window.ClientSize;
        }

        private void Restore()
        {
            try
            {
                if (!m_State.Stored || m_State.Width < c_MinimumSize || m_State.Height < c_MinimumSize)
                    return;
                PixelRect area = WorkingArea(new PixelPoint((int)m_State.Left, (int)m_State.Top));
                double scaling = m_Window.DesktopScaling;
                double width = Math.Min(m_State.Width, area.Width / scaling);
                double height = Math.Min(m_State.Height, area.Height / scaling);
                // keep the window on the screen it was on (or on the primary one if that is gone)
                int left = Math.Clamp((int)m_State.Left, area.X, Math.Max(area.X, area.Right - (int)(width * scaling)));
                int top = Math.Clamp((int)m_State.Top, area.Y, Math.Max(area.Y, area.Bottom - (int)(height * scaling)));

                m_Window.Width = width;
                m_Window.Height = height;
                m_Window.Position = new PixelPoint(left, top);
                if (m_State.State == WindowState.Maximized)
                    m_Window.WindowState = WindowState.Maximized;
            }
            catch (Exception ex)
            {
                m_Log.Error(ex, $"restoring window position failed {ex.Message}");
            }
        }

        private void Store()
        {
            if (m_NormalSize.Width < 1)
                return;
            m_State.Left = m_NormalPosition.X;
            m_State.Top = m_NormalPosition.Y;
            m_State.Width = Math.Round(m_NormalSize.Width);
            m_State.Height = Math.Round(m_NormalSize.Height);
            m_State.State = m_Window.WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            m_State.Stored = true;
            m_Config.Configuration = m_State;
            m_Config.Save();
        }

        private PixelRect WorkingArea(PixelPoint point)
        {
            Screens screens = m_Window.Screens;
            Screen? screen = screens.ScreenFromPoint(point) ?? screens.Primary ?? screens.All.FirstOrDefault();
            return screen?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
        }
    }
}
