using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using SentinelDesktop.Services;

namespace SentinelDesktop;

/// <summary>
/// Manages the persistent Windows TrayIcon independently of active theme shell Windows,
/// enabling live layout pack switching without duplicating or losing tray state.
/// </summary>
public sealed class TrayController
{
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly HashSet<Window> _detachedWindows = new();
    private TrayIcon? _trayIcon;
    private WindowIcon? _appIcon;
    private bool _isExplicitExit;

    public TrayController(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _desktop = desktop ?? throw new ArgumentNullException(nameof(desktop));
        SetupTrayIcon();
    }

    private void SetupTrayIcon()
    {
        try
        {
            var iconUri = new Uri("avares://SentinelDesktop.DesignSystem/Assets/app.ico");
            _appIcon = new WindowIcon(AssetLoader.Open(iconUri));

            var menu = new NativeMenu();
            var openItem = new NativeMenuItem("Показать Sentinel");
            openItem.Click += (_, _) => ShowActiveWindow();

            var exitItem = new NativeMenuItem("Выход");
            exitItem.Click += (_, _) => ExitApplication();

            menu.Add(openItem);
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(exitItem);

            _trayIcon = new TrayIcon
            {
                Icon = _appIcon,
                ToolTipText = "Sentinel Secure VPN",
                Menu = menu,
                IsVisible = true
            };

            _trayIcon.Clicked += (_, _) => ShowActiveWindow();
        }
        catch (Exception ex)
        {
            LoggingService.Instance.LogApp($"Ошибка инициализации TrayIcon: {ex.Message}", "WARN");
        }
    }

    public void AttachShellWindow(Window window, bool swapExisting = false)
    {
        if (window == null) throw new ArgumentNullException(nameof(window));
        if (_appIcon != null && window.Icon == null)
        {
            window.Icon = _appIcon;
        }

        window.Closing += OnWindowClosing;

        var previous = _desktop.MainWindow;
        var shouldShow = previous?.IsVisible ?? true;
        if (swapExisting && previous != null && !ReferenceEquals(previous, window))
        {
            window.WindowState = previous.WindowState == WindowState.Minimized ? WindowState.Normal : previous.WindowState;
            window.Position = previous.Position;
        }

        _desktop.MainWindow = window;

        if (swapExisting && previous != null && !ReferenceEquals(previous, window))
        {
            if (shouldShow)
            {
                window.Show();
                window.Activate();
            }
            _detachedWindows.Add(previous);
            previous.Close();
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (sender is Window w && _detachedWindows.Remove(w))
        {
            w.Closing -= OnWindowClosing;
            return;
        }

        if (!_isExplicitExit)
        {
            e.Cancel = true;
            if (sender is Window win) win.Hide();
            return;
        }

        DisposeTray();
        VpnCoreService.Instance.StopSync();
    }

    public void ShowActiveWindow()
    {
        var window = _desktop.MainWindow;
        if (window == null) return;
        window.Show();
        window.WindowState = WindowState.Normal;
        window.Activate();
        window.Focus();
    }

    public void ExitApplication()
    {
        _isExplicitExit = true;
        DisposeTray();
        VpnCoreService.Instance.StopSync();
        _desktop.Shutdown();
    }

    private void DisposeTray()
    {
        _trayIcon?.Dispose();
        _trayIcon = null;
    }
}
