using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Styling;
using SentinelDesktop.DesignSystem.Attached;
using SentinelDesktop.DesignSystem.Controls;
using SentinelDesktop.DesignSystem.Styles;
using SentinelDesktop.DesignSystem.ThemeHost;
using SentinelDesktop.DesignSystem.Themes;
using SentinelDesktop.Facade;
using SentinelDesktop.Models;
using SentinelDesktop.Services;
using SentinelDesktop.Theme.Default;
using SentinelDesktop.Theme.Default.Views;
using SentinelDesktop.Theme.MinimalBlueprint;
using SentinelDesktop.Theme.MinimalBlueprint.Views;
using SentinelDesktop.ViewModels;

namespace SentinelDesktop.FacadeTests;

public class TestAvaloniaApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new DesignSystemStyles());
    }
}

internal static class Program
{
    private static readonly Regex HexColorRegex = new(@"#[0-9A-Fa-f]{3,8}\b", RegexOptions.Compiled);

    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var rootXpc = FindXpcRoot();
        Console.WriteLine($"[Test] x-pc root: {rootXpc}");

        RunTest("1. Static Guard: Zero hardcoded hex/FromRgb outside SentinelThemes.cs", () => TestNoHardcodedHexOutsideThemes(rootXpc));
        RunTest("2. Assembly Dependency Isolation Audit", TestAssemblyIsolation);
        RunTest("3. Models Semantic UiTone Coverage & AppSettings Theme Persistence", TestModelTonesAndSettings);
        RunTest("4. Avalonia App + ThemeManager (4 Built-In + External Partial JSON)", () => TestThemeManagerAndAvalonia(rootXpc));
        RunTest("5. UiFacadeRegistry + Fallback Resolution + ModularViewLocator", TestFacadeResolutionAndFallback);
        RunTest("6. Reactive ToneAssist & LiveMascotControl Theme Switching", TestToneAssistAndMascot);
        RunTest("7. Core Engine / Security / Routing / DPAPI Regression Sanity", TestCoreRegressionSanity);
        RunTest("8. Hotspot Protocol Catalog, ECDH Crypto & Proxy Config Sync", TestHotspotSyncAndProtocolCompatibility);
        RunTest("9. CoreUpdateService Native Release Wrapper, Atom Fallback & Asset Selection", TestCoreUpdateServiceReleaseParsing);

        Console.WriteLine("\nALL 9 TEST SUITES PASSED SUCCESSFULLY.");
        return 0;
    }

    private static void RunTest(string name, Action action)
    {
        Console.Write($"-> {name}... ");
        action();
        Console.WriteLine("PASS");
    }

    private static string FindXpcRoot()
    {
        var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "SentinelDesktop.csproj")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate x-pc root directory.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException($"ASSERT FAILED: {message}");
    }

    private static void TestNoHardcodedHexOutsideThemes(string rootXpc)
    {
        var guardedDirs = new[]
        {
            System.IO.Path.Combine(rootXpc, "modules", "SentinelDesktop.Facade"),
            System.IO.Path.Combine(rootXpc, "modules", "SentinelDesktop.Core"),
            System.IO.Path.Combine(rootXpc, "modules", "SentinelDesktop.DesignSystem"),
            System.IO.Path.Combine(rootXpc, "modules", "SentinelDesktop.Theme.Default"),
            System.IO.Path.Combine(rootXpc, "modules", "SentinelDesktop.Theme.MinimalBlueprint"),
        };

        // Host root UI & platform files must also remain free of hardcoded hex colors
        var extraHostFiles = new[]
        {
            System.IO.Path.Combine(rootXpc, "App.axaml"),
            System.IO.Path.Combine(rootXpc, "App.axaml.cs"),
            System.IO.Path.Combine(rootXpc, "AvaloniaUiPlatform.cs"),
            System.IO.Path.Combine(rootXpc, "TrayController.cs"),
        };

        var violations = new List<string>();
        foreach (var dir in guardedDirs)
        {
            Assert(Directory.Exists(dir), $"Missing directory: {dir}");
            foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
            {
                if (file.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}") ||
                    file.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}"))
                    continue;

                if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                    !file.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (file.EndsWith($"Themes{System.IO.Path.DirectorySeparatorChar}SentinelThemes.cs", StringComparison.OrdinalIgnoreCase))
                    continue;

                CheckFileForHex(rootXpc, file, violations);
            }
        }

        foreach (var hostFile in extraHostFiles)
        {
            Assert(File.Exists(hostFile), $"Missing host file: {hostFile}");
            CheckFileForHex(rootXpc, hostFile, violations);
        }

        Assert(violations.Count == 0, $"Hardcoded color violations:\n{string.Join("\n", violations)}");
    }

    private static void CheckFileForHex(string rootXpc, string file, List<string> violations)
    {
        var lines = File.ReadAllLines(file);
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (HexColorRegex.IsMatch(line) && !line.Contains("#Root", StringComparison.Ordinal))
            {
                violations.Add($"{System.IO.Path.GetRelativePath(rootXpc, file)}:{i + 1}: {line.Trim()}");
            }
            if (line.Contains("FromRgb", StringComparison.Ordinal))
            {
                violations.Add($"{System.IO.Path.GetRelativePath(rootXpc, file)}:{i + 1}: {line.Trim()}");
            }
        }
    }

    private static void TestAssemblyIsolation()
    {
        var facadeRefs = typeof(UiTone).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        var coreRefs = typeof(MainWindowViewModel).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        var dsRefs = typeof(ThemeManager).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        var defaultPackRefs = typeof(DefaultThemePack).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        var blueprintPackRefs = typeof(MinimalBlueprintThemePack).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert(!facadeRefs.Any(r => r.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase)), "Facade must not reference Avalonia");
        Assert(!coreRefs.Any(r => r.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase)), "Core must not reference Avalonia");
        Assert(!coreRefs.Any(r => r.Contains("SentinelDesktop.Theme", StringComparison.OrdinalIgnoreCase)), "Core must not reference any Theme pack");

        Assert(!dsRefs.Contains("SentinelDesktop.Core"), "DesignSystem must not reference Core");
        Assert(!defaultPackRefs.Contains("SentinelDesktop.Core"), "Theme.Default must not reference Core");
        Assert(!blueprintPackRefs.Contains("SentinelDesktop.Core"), "Theme.MinimalBlueprint must not reference Core");

        Assert(defaultPackRefs.Contains("SentinelDesktop.Facade"), "Theme.Default must reference Facade");
        Assert(blueprintPackRefs.Contains("SentinelDesktop.Facade"), "Theme.MinimalBlueprint must reference Facade");
    }

    private static void TestModelTonesAndSettings()
    {
        var log = new LogEntry { Source = "CORE", Level = "ERROR", Message = "test" };
        Assert(log.SourceTone == UiTone.Info, "Log CORE SourceTone");
        Assert(log.LevelTone == UiTone.Danger, "Log ERROR LevelTone");

        var srv = new ServerProfile { Name = "Berlin #1", Address = "1.2.3.4", Port = 443, Country = "DE", Ping = 42, IsSelected = true };
        Assert(srv.PingTone == UiTone.Success, "Ping < 60 should be Success");
        Assert(srv.BadgeTone == UiTone.Info, "Cloud node BadgeTone should be Info");
        Assert(srv.CardBorderTone == UiTone.Primary, "Selected server CardBorderTone should be Primary");
        srv.IsSelected = false;
        Assert(srv.SelectionDotFillTone == UiTone.Transparent, "Unselected dot fill should be Transparent");

        var portRule = new PortShieldRule { Port = 445, Severity = "critical" };
        Assert(portRule.SeverityTone == UiTone.Danger, "Critical port severity should be Danger");

        var preset = new CorePreset { SelectedTarget = "proxy" };
        Assert(preset.TargetTone == UiTone.Accent, "VPN preset TargetTone should be Accent");

        var rel = new GithubReleaseInfo { IsPrerelease = true };
        Assert(rel.ReleaseTypeTone == UiTone.Warning, "Prerelease ReleaseTypeTone should be Warning");

        var settings = new AppSettings();
        Assert(settings.UiThemeId == "obsidian_glass", "Default UiThemeId should be obsidian_glass");
    }

    private static UiFacadeRegistry? _sharedRegistry;
    private static ThemeManager? _sharedThemeManager;

    private static void EnsureAvaloniaInitialized(string rootXpc)
    {
        if (Application.Current == null)
        {
            AppBuilder.Configure<TestAvaloniaApp>()
                .UsePlatformDetect()
                .SetupWithoutStarting();
        }

        if (_sharedRegistry == null)
        {
            _sharedRegistry = new UiFacadeRegistry();
            _sharedRegistry.RegisterPack(new DefaultThemePack(), isFallback: true);
            _sharedRegistry.RegisterPack(new MinimalBlueprintThemePack(), isFallback: false);
        }

        if (_sharedThemeManager == null)
        {
            var tempThemesDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SentinelFacadeTestThemes_" + Guid.NewGuid().ToString("N"));
            var customDir = System.IO.Path.Combine(tempThemesDir, "partial_neon");
            Directory.CreateDirectory(customDir);
            File.WriteAllText(System.IO.Path.Combine(customDir, "theme.json"), """
                {
                  "id": "partial_neon",
                  "name": "Partial Neon",
                  "description": "External partial test theme",
                  "isDark": true,
                  "surfaceStyle": "DoubleBezel",
                  "colors": {
                    "primary": "#14B8A6",
                    "info": "#22D3EE"
                  }
                }
                """);

            // Also copy real shipped emerald_matrix theme into temp dir to test real theme.json
            var shippedEmerald = System.IO.Path.Combine(rootXpc, "themes", "emerald_matrix", "theme.json");
            if (File.Exists(shippedEmerald))
            {
                var emeraldDir = System.IO.Path.Combine(tempThemesDir, "emerald_matrix");
                Directory.CreateDirectory(emeraldDir);
                File.Copy(shippedEmerald, System.IO.Path.Combine(emeraldDir, "theme.json"), true);
            }

            _sharedThemeManager = new ThemeManager(_sharedRegistry, tempThemesDir, () => Application.Current);
            UiPlatform.ThemeCoordinator = _sharedThemeManager;
        }
    }

    private static void TestThemeManagerAndAvalonia(string rootXpc)
    {
        EnsureAvaloniaInitialized(rootXpc);
        var tm = _sharedThemeManager!;
        var res = Application.Current!.Resources;

        Assert(tm.AvailableThemes.Any(t => t.Id == "obsidian_glass"), "Built-in ObsidianGlass present");
        Assert(tm.AvailableThemes.Any(t => t.Id == "cyberpunk_dark"), "Built-in CyberpunkDark present");
        Assert(tm.AvailableThemes.Any(t => t.Id == "minimal_blueprint"), "Built-in MinimalBlueprint present");
        Assert(tm.AvailableThemes.Any(t => t.Id == "light_clean"), "Built-in LightClean present");
        Assert(tm.AvailableThemes.Any(t => t.Id == "partial_neon" && t.IsExternal), "External partial theme loaded");
        Assert(tm.AvailableThemes.Any(t => t.Id == "emerald_matrix" && t.IsExternal), "Shipped emerald_matrix external theme loaded");

        // Verify partial JSON filled every color slot without empty fields
        tm.ApplyTheme("partial_neon", persist: false);
        Assert(!string.IsNullOrWhiteSpace(tm.CurrentSpec.Colors.BgWindow), "Partial JSON filled BgWindow fallback");
        Assert(tm.CurrentSpec.Colors.Primary == "#14B8A6", "Partial JSON preserved primary override");

        // Verify Light Clean updates RequestedThemeVariant + DynamicResource brushes
        tm.ApplyTheme("light_clean", persist: false);
        Assert(Application.Current.RequestedThemeVariant == ThemeVariant.Light, "Light theme sets ThemeVariant.Light");
        Assert(res.TryGetResource("Sentinel.Brush.BgSurface", ThemeVariant.Light, out var lightBrushObj) && lightBrushObj is IBrush,
            "Sentinel.Brush.BgSurface populated");
        Assert(res.TryGetResource("Sentinel.BoxShadow.Modal", ThemeVariant.Light, out _), "Sentinel.BoxShadow.Modal populated");

        // Switch back to dark
        tm.ApplyTheme("obsidian_glass", persist: false);
        Assert(Application.Current.RequestedThemeVariant == ThemeVariant.Dark, "Dark theme restores ThemeVariant.Dark");
    }

    private static void TestFacadeResolutionAndFallback()
    {
        var registry = _sharedRegistry!;
        var tm = _sharedThemeManager!;
        Assert(registry.GetMissingFallbackSections().Count == 0, "DefaultThemePack must cover all UiSectionIds");

        var locator = new ModularViewLocator(registry);
        var shellVm = new MainWindowViewModel();
        Assert(locator.Match(shellVm.Dashboard), "ModularViewLocator matches IDashboardScreen");
        Assert(!locator.Match("not a screen"), "ModularViewLocator ignores unrelated objects");

        // Test Default Pack
        tm.ApplyTheme("obsidian_glass", persist: false);
        Assert(registry.ActivePackId == "default", "ObsidianGlass selects default layout pack");
        var defaultShell = registry.ResolveShellWindow(shellVm);
        Assert(defaultShell is MainWindow, "Default pack resolves MainWindow");

        foreach (var (section, vm, expectedViewType) in new (UiSectionId, object, Type)[]
        {
            (UiSectionId.Dashboard, shellVm.DashboardScreen, typeof(DashboardView)),
            (UiSectionId.Servers, shellVm.ServersScreen, typeof(ServersView)),
            (UiSectionId.Routing, shellVm.RoutingScreen, typeof(RoutingView)),
            (UiSectionId.Hotspot, shellVm.HotspotScreen, typeof(HotspotView)),
            (UiSectionId.Security, shellVm.SecurityScreen, typeof(SecurityView)),
            (UiSectionId.CoreManager, shellVm.CoreManagerScreen, typeof(CoreManagerView)),
            (UiSectionId.Logs, shellVm.LogsScreen, typeof(LogsView)),
        })
        {
            var view = locator.Build(vm);
            Assert(view != null && view.GetType() == expectedViewType, $"Default pack resolves {section} -> {expectedViewType.Name}");
        }

        // Test Minimal Blueprint partial override + fallback
        tm.ApplyTheme("minimal_blueprint", persist: false);
        Assert(registry.ActivePackId == "minimal_blueprint", "MinimalBlueprint selects minimal_blueprint layout pack");
        var bpShell = registry.ResolveShellWindow(shellVm);
        Assert(bpShell is BlueprintMainWindow, "MinimalBlueprint resolves custom BlueprintMainWindow");

        var bpLogs = locator.Build(shellVm.LogsScreen);
        Assert(bpLogs is BlueprintLogsView, "MinimalBlueprint overrides Logs -> BlueprintLogsView");

        var bpDashboard = locator.Build(shellVm.DashboardScreen);
        Assert(bpDashboard is DashboardView, "MinimalBlueprint falls back Dashboard -> Default DashboardView");

        var bpSecurity = locator.Build(shellVm.SecurityScreen);
        Assert(bpSecurity is SecurityView, "MinimalBlueprint falls back Security -> Default SecurityView");

        // Navigate shell commands
        shellVm.NavigateCommand.Execute("logs");
        Assert(shellVm.ActiveSection == UiSectionId.Logs && shellVm.IsLogsActive, "NavigateCommand updates ActiveSection to Logs");

        tm.ApplyTheme("obsidian_glass", persist: false);
    }

    private static void TestToneAssistAndMascot()
    {
        var tm = _sharedThemeManager!;
        var tb = new TextBlock();
        var border = new Border();
        var dot = new Ellipse();

        ToneAssist.SetForegroundTone(tb, UiTone.Success);
        ToneAssist.SetBadgeTone(border, UiTone.Warning);
        ToneAssist.SetFillTone(dot, UiTone.Transparent);

        Assert(tb.Foreground != null, "ToneAssist sets Foreground brush");
        Assert(border.Background != null && border.BorderBrush != null, "ToneAssist sets Badge background and border");
        Assert(Equals((dot.Fill as ISolidColorBrush)?.Color, Colors.Transparent), "ToneAssist sets Transparent ellipse fill");

        var darkColor = (tb.Foreground as ISolidColorBrush)!.Color;
        tm.ApplyTheme("light_clean", persist: false);
        // After direct change notification / theme switch: verify resolver distinguishes dark vs light
        var lightResolved = (ThemeManager.ResolveForegroundBrush(UiTone.Success) as ISolidColorBrush)!.Color;
        Assert(darkColor != lightResolved, "Success foreground adapts cleanly between dark and light themes");

        foreach (UiTone tone in Enum.GetValues<UiTone>())
        {
            Assert(ThemeManager.ResolveForegroundBrush(tone) != null, $"ResolveForegroundBrush({tone})");
            Assert(ThemeManager.ResolveContainerBrush(tone) != null, $"ResolveContainerBrush({tone})");
            Assert(ThemeManager.ResolveBorderBrush(tone) != null, $"ResolveBorderBrush({tone})");
            Assert(ThemeManager.ResolveSolidBrush(tone) != null, $"ResolveSolidBrush({tone})");
        }

        // Exercise SentinelBackdrop + LiveMascotControl theme responsiveness + attached ToneAssist in a Window visual tree
        var tbAttached = new TextBlock();
        ToneAssist.SetForegroundTone(tbAttached, UiTone.Primary);
        var hostWin = new Window
        {
            Content = new Grid
            {
                Children =
                {
                    new SentinelBackdrop { Width = 300, Height = 220 },
                    new StackPanel
                    {
                        Children =
                        {
                            tbAttached,
                            new SentinelCard(),
                            new SentinelBadge { Tone = UiTone.Info, Text = "TEST" },
                            new LiveMascotControl { Width = 220, Height = 220, IsConnected = true, IsTunMode = true }
                        }
                    }
                }
            }
        };
        hostWin.Show();
        var primaryLight = (tbAttached.Foreground as ISolidColorBrush)!.Color;
        tm.ApplyTheme("cyberpunk_dark", persist: false);
        var primaryCyber = (tbAttached.Foreground as ISolidColorBrush)!.Color;
        Assert(primaryLight != primaryCyber, "Attached ToneAssist TextBlock updates Foreground live on ThemeChanged");
        Assert(tm.CurrentSpec.Colors.Primary == "#8B5CF6" && tm.CurrentSpec.Colors.Secondary == "#06B6D4",
            "CyberpunkDark aligns with Android Cosmic Cyberpunk (#8B5CF6 / #06B6D4)");
        hostWin.Close();

        tm.ApplyTheme("obsidian_glass", persist: false);
        Assert(tm.CurrentSpec.Colors.BgWindow == "#0C0D11", "Obsidian Glass BgWindow matches #0C0D11");
        Assert(tm.CurrentSpec.Colors.Primary == "#5E6AD2", "Obsidian Glass Primary matches Linear Indigo #5E6AD2");
        Assert(tm.CurrentSpec.Shapes.CardRadius == 14 && tm.CurrentSpec.Shapes.ButtonRadius == 8 && tm.CurrentSpec.Shapes.BadgeRadius == 6,
            "Obsidian Glass radii align with Panel & Android (14/10/8/6)");
    }

    private static void TestCoreRegressionSanity()
    {
        var schema = SentinelCoreNative.GetConfigurationSchema("ru");
        Assert(schema != null && schema.OutboundProtocols != null && schema.OutboundProtocols.Count > 0,
            "SentinelCoreNative.GetConfigurationSchema loads protocol schema");

        var editorOpts = CoreSchemaService.GetProfileEditorOptions("vless");
        Assert(editorOpts.Protocols.Count > 0 && editorOpts.Transports.Count > 0,
            "CoreSchemaService.GetProfileEditorOptions resolves VLESS options");

        var (ok, verCmp, _) = SentinelCoreNative.CompareVersions("v1.2.3", "1.2.3");
        Assert(ok && verCmp == 0, "SentinelCoreNative.CompareVersions compares semantic versions");

        if (OperatingSystem.IsWindows())
        {
            var raw = System.Text.Encoding.UTF8.GetBytes("{\"uiThemeId\":\"cyberpunk_dark\"}");
            var encrypted = DpapiHelper.Protect(raw);
            var decrypted = System.Text.Encoding.UTF8.GetString(DpapiHelper.Unprotect(encrypted));
            Assert(decrypted.Contains("cyberpunk_dark"), "DpapiHelper encrypt/decrypt roundtrip");
        }
    }

    private static void TestHotspotSyncAndProtocolCompatibility()
    {
        var singboxEngine = CoreEnginesCatalog.GetEngine("sing-box");
        Assert(singboxEngine.SupportsProtocol("socks"), "Sing-box engine catalog must support hotspot SOCKS protocol");
        Assert(singboxEngine.SupportsProtocol("socks5"), "Sing-box engine catalog must support SOCKS5");
        Assert(singboxEngine.SupportsProtocol("http"), "Sing-box engine catalog must support hotspot HTTP protocol");

        var srv = new ServerProfile
        {
            Address = "192.168.43.1",
            Port = 10808,
            Protocol = "socks",
            Country = "HOTSPOT",
            Username = "old_user",
            Password = "old_password"
        };

        using (var httpDoc = System.Text.Json.JsonDocument.Parse("""
            {"proxyType":"HTTP","port":10910,"httpPort":10910,"socksPort":10808,"authRequired":true,"username":"lanu","password":"lanp"}
            """))
        {
            var changed = HotspotService.ApplyDecryptedProxyConfig(srv, httpDoc.RootElement, 18081);
            Assert(changed, "HTTP proxy config switch must report change");
            Assert(srv.Protocol == "http", "proxyType=HTTP must set Protocol=http");
            Assert(srv.Port == 10910, "proxyType=HTTP must select httpPort/port instead of socksPort");
            Assert(srv.Username == "lanu" && srv.Password == "lanp", "auth credentials updated");
            Assert(srv.HotspotPairingPort == 18081, "HotspotPairingPort updated");
        }

        using (var noAuthSocksDoc = System.Text.Json.JsonDocument.Parse("""
            {"proxyType":"SOCKS5","port":12345,"socksPort":12345,"httpPort":10910,"authRequired":false}
            """))
        {
            var changed = HotspotService.ApplyDecryptedProxyConfig(srv, noAuthSocksDoc.RootElement, 18080);
            Assert(changed, "SOCKS no-auth config switch must report change");
            Assert(srv.Protocol == "socks", "proxyType=SOCKS5 must set Protocol=socks");
            Assert(srv.Port == 12345, "proxyType=SOCKS5 must select socksPort");
            Assert(srv.Username == null && srv.Password == null, "authRequired=false must clear stale credentials");
            Assert(srv.HotspotPairingPort == 18080, "HotspotPairingPort updated");
        }

        using var clientEcdh = HotspotCrypto.GenerateEcdhP256KeyPair();
        using var serverEcdh = HotspotCrypto.GenerateEcdhP256KeyPair();
        var clientKeys = HotspotCrypto.DeriveEcdhSessionKeys(clientEcdh.PrivateKey, serverEcdh.PublicKeySpkiBase64, clientEcdh.PublicKeySpkiBase64, serverEcdh.PublicKeySpkiBase64);
        var serverKeys = HotspotCrypto.DeriveEcdhSessionKeys(serverEcdh.PrivateKey, clientEcdh.PublicKeySpkiBase64, clientEcdh.PublicKeySpkiBase64, serverEcdh.PublicKeySpkiBase64);
        Assert(clientKeys.SasCode.Length == 6 && clientKeys.SasCode == serverKeys.SasCode, "ECDH P-256 derives matching 6-digit SAS");
        var enc = HotspotCrypto.Encrypt("{\"status\":\"ok\"}", clientKeys.AesKey);
        var dec = HotspotCrypto.Decrypt(enc, serverKeys.AesKey);
        Assert(dec == "{\"status\":\"ok\"}", "AES-256-GCM decrypt roundtrip matches");
    }

    private static void TestCoreUpdateServiceReleaseParsing()
    {
        const string nativeWrapperJson = """
            {
              "success": true,
              "releases": [
                {
                  "tag": "v1.15.0-beta.1",
                  "name": "1.15.0-beta.1",
                  "prerelease": true,
                  "is_prerelease": true,
                  "published_at": "2026-12-10T10:00:00Z",
                  "assets": [
                    { "name": "sing-box-1.15.0-beta.1-windows-amd64.zip", "download_url": "https://example.invalid/beta.zip", "size": 1000, "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
                  ]
                },
                {
                  "tag": "v1.14.9",
                  "name": "1.14.9",
                  "prerelease": false,
                  "is_prerelease": false,
                  "published_at": "2026-12-01T10:00:00Z",
                  "assets": [
                    { "name": "sing-box-1.14.9-windows-386.zip", "download_url": "https://example.invalid/386.zip", "size": 900, "sha256": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb" },
                    { "name": "sing-box-1.14.9-windows-amd64.zip", "download_url": "https://example.invalid/amd64.zip", "size": 1200, "sha256": "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc" }
                  ]
                }
              ]
            }
            """;

        var stableOnly = CoreUpdateService.ParseNativeReleasesJson(nativeWrapperJson, includePrereleases: false);
        Assert(stableOnly.Count == 1 && stableOnly[0].TagName == "v1.14.9", "ParseNativeReleasesJson unwraps releases object and filters prereleases");
        var singboxAsset = CoreUpdateService.Instance.FindWindowsAsset(stableOnly[0].Assets, "singbox");
        Assert(singboxAsset != null && singboxAsset.Name == "sing-box-1.14.9-windows-amd64.zip", "FindWindowsAsset selects win-amd64 zip");
        Assert(singboxAsset!.Digest == "sha256:cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc", "Native sha256 preserved in Digest");

        var withBeta = CoreUpdateService.ParseNativeReleasesJson(nativeWrapperJson, includePrereleases: true);
        Assert(withBeta.Count == 2 && withBeta[0].IsPrerelease, "ParseNativeReleasesJson keeps prereleases when requested");

        bool threwOnError = false;
        try
        {
            CoreUpdateService.ParseNativeReleasesJson("""{"success":false,"error":"rate limited"}""", includePrereleases: false);
        }
        catch (InvalidOperationException)
        {
            threwOnError = true;
        }
        Assert(threwOnError, "ParseNativeReleasesJson surfaces native error payload");

        const string atomXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>tag:github.com,2008:Repository/1/v0.0.30-beta</id>
                <link rel="alternate" type="text/html" href="https://github.com/blackalex1/sentinel-core/releases/tag/v0.0.30-beta" />
                <title>Sentinel-Core v0.0.30-beta</title>
                <updated>2026-12-14T21:00:00Z</updated>
              </entry>
              <entry>
                <id>tag:github.com,2008:Repository/1/v0.0.29</id>
                <link rel="alternate" type="text/html" href="https://github.com/blackalex1/sentinel-core/releases/tag/v0.0.29" />
                <title>Sentinel-Core v0.0.29</title>
                <updated>2026-12-01T12:00:00Z</updated>
              </entry>
            </feed>
            """;

        var atomStable = CoreUpdateService.ParseAtomReleasesXml("sentinel_core", "blackalex1/sentinel-core", atomXml, includePrereleases: false);
        Assert(atomStable.Count == 1 && atomStable[0].TagName == "v0.0.29", "Atom parser extracts stable tag without prerelease");
        var coreAsset = CoreUpdateService.Instance.FindWindowsAsset(atomStable[0].Assets, "sentinel_core");
        Assert(coreAsset != null && coreAsset.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase), "Atom parser synthesizes Windows DLL asset");

        const string geoAtomXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry>
                <id>tag:github.com,2008:Repository/2/202612142204</id>
                <link rel="alternate" type="text/html" href="https://github.com/Loyalsoldier/v2ray-rules-dat/releases/tag/202612142204" />
                <title>Released on 202612142204</title>
                <updated>2026-12-14T22:04:00Z</updated>
              </entry>
            </feed>
            """;

        var geoParsed = CoreUpdateService.ParseAtomReleasesXml("geodata", "Loyalsoldier/v2ray-rules-dat", geoAtomXml, includePrereleases: false);
        Assert(geoParsed.Count == 1 && geoParsed[0].TagName == "202612142204", "GeoData Atom parser preserves numeric tag without adding 'v'");
        Assert(geoParsed[0].Assets.Any(a => a.Name == "geoip.dat") && geoParsed[0].Assets.Any(a => a.Name == "geosite.dat"),
            "GeoData Atom parser synthesizes both geoip.dat and geosite.dat");

        var card = new CoreCardViewModel("singbox", "Sing-box", "sub", "desc", UiTone.Info);
        card.InstalledVersion = "v1.14.3";
        card.SelectedRelease = new GithubReleaseInfo { TagName = "v1.14.30" };
        Assert(!card.IsSelectedVersionInstalled, "v1.14.3 must not falsely match v1.14.30");
    }
}
