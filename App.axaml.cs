using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SentinelDesktop.DesignSystem.ThemeHost;
using SentinelDesktop.Facade;
using SentinelDesktop.Services;
using SentinelDesktop.Theme.Default;
using SentinelDesktop.Theme.MinimalBlueprint;
using SentinelDesktop.ViewModels;

namespace SentinelDesktop;

public partial class App : Application
{
    private UiFacadeRegistry? _facadeRegistry;
    private ThemeManager? _themeManager;
    private MainWindowViewModel? _shellViewModel;
    private TrayController? _trayController;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            UiPlatform.Dispatcher = new AvaloniaUiDispatcher();
            UiPlatform.Host = new AvaloniaUiHost(() => _trayController?.ExitApplication());

            _facadeRegistry = new UiFacadeRegistry();
            _facadeRegistry.RegisterPack(new DefaultThemePack(), isFallback: true);
            _facadeRegistry.RegisterPack(new MinimalBlueprintThemePack(), isFallback: false);

            var externalThemesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "themes");
            _themeManager = new ThemeManager(_facadeRegistry, externalThemesDir, () => Current);
            _themeManager.ThemePersistRequested += StorageService.SaveUiTheme;
            UiPlatform.ThemeCoordinator = _themeManager;

            var initialVault = StorageService.Load();
            _themeManager.ApplyTheme(initialVault.Settings.UiThemeId, persist: false);

            DataTemplates.Add(new ModularViewLocator(_facadeRegistry));

            _trayController = new TrayController(desktop);
            _shellViewModel = new MainWindowViewModel();

            if (_facadeRegistry.ResolveShellWindow(_shellViewModel) is Window initialShell)
            {
                _trayController.AttachShellWindow(initialShell, swapExisting: false);
                desktop.MainWindow = initialShell;
            }

            _facadeRegistry.ActivePackChanged += _ =>
            {
                UiPlatform.Dispatcher.Post(() =>
                {
                    if (_facadeRegistry == null || _shellViewModel == null || _trayController == null) return;
                    if (_facadeRegistry.ResolveShellWindow(_shellViewModel) is Window nextShell &&
                        desktop.MainWindow?.GetType() != nextShell.GetType())
                    {
                        _trayController.AttachShellWindow(nextShell, swapExisting: true);
                    }
                });
            };

            if (desktop.Args != null && desktop.Args.Contains("--auto-connect", StringComparer.OrdinalIgnoreCase))
            {
                _ = Task.Delay(600).ContinueWith(_ =>
                {
                    UiPlatform.Dispatcher.Post(() =>
                    {
                        if (_shellViewModel != null)
                        {
                            _ = _shellViewModel.Dashboard.StartConnectionAsync();
                        }
                    });
                });
            }

            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                WindowsSystemProxyService.DisableSystemProxy();
                VpnCoreService.Instance.StopSync();
            };

            desktop.Exit += (_, _) =>
            {
                WindowsSystemProxyService.DisableSystemProxy();
                VpnCoreService.Instance.StopSync();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
