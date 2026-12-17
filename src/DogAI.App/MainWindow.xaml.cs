using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DogAI.Core;
using DogAI.Core.Appearance;
using DogAI.Core.Net;
using DogAI.Core.Settings;
using DogAI.UI;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;

namespace DogAI.App;

public partial class MainWindow : Window
{
    private readonly NetworkAudit _audit;

    public MainWindow(IServiceProvider services)
    {
        _audit = services.GetRequiredService<NetworkAudit>();
        var paths = services.GetRequiredService<AppPaths>();

        InitializeComponent();

        // With "keep running in the tray" on, closing the window only hides it; Quit in the tray menu really exits.
        var integration = services.GetRequiredService<WindowsIntegration>();
        Closing += (_, e) =>
        {
            if (!integration.ShouldHideOnClose) return;
            e.Cancel = true;
            Hide();
        };

        WebView.BlazorWebViewInitializing += (_, e) =>
        {
            e.UserDataFolder = paths.WebViewDataDirectory;
            // Turn off the browser engine's own background network features.
            e.EnvironmentOptions = new CoreWebView2EnvironmentOptions(
                "--disable-features=msSmartScreenProtection,msEdgeTranslate,OptimizationHints " +
                "--disable-background-networking --disable-component-update --disable-domain-reliability --no-pings");
        };
        WebView.BlazorWebViewInitialized += (_, e) => LockDown(e.WebView.CoreWebView2);
        WebView.UrlLoading += (_, e) =>
        {
            if (OriginPolicy.IsAppUri(e.Url.AbsoluteUri)) return;
            // External links never open inside the app. (A confirm-then-open-in-browser prompt comes with the real UI.)
            e.UrlLoadingStrategy = UrlLoadingStrategy.CancelLoad;
            _audit.Record("webview", e.Url.GetLeftPart(UriPartial.Path), allowed: false, "external link");
        };

        // Ctrl+L locks DOG.ai (when the lock is on). The page listens for it too (LockKey); whichever sees it first wins,
        // and a second call does nothing.
        var appLock = services.GetRequiredService<DogAI.Core.Privacy.IAppLock>();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.L || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            if (!appLock.CanLock) return;
            e.Handled = true;
            appLock.LockNow();
        };

        // Ctrl+K opens the quick-jump box, and closes it again. The page listens for it too (JumpBox), but the browser
        // control reports Ctrl keys to the window first, so this is the one that usually runs; the box takes two
        // reports of one press as one. Typing must go to the page afterwards, so the focus is moved into it.
        var jumpKey = services.GetRequiredService<DogAI.Core.Search.JumpKey>();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.K || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            WebView.WebView?.Focus();
            jumpKey.Ask();
        };

        // Interface size (Settings › Windows): the browser control's own page zoom, so everything is drawn at the larger
        // size rather than stretched. Ctrl+scroll is the control's own and is followed (held to a size offered, then
        // saved); Ctrl+= / Ctrl+− / Ctrl+0 come here first, as Ctrl+K does, and the page's listener (SizeKeys) is the
        // second report of the same press.
        var size = services.GetRequiredService<InterfaceSize>();
        WebView.BlazorWebViewInitialized += (_, _) =>
        {
            if (WebView.WebView is not { } view) return;
            view.ZoomFactor = size.Factor;
            view.ZoomFactorChanged += (_, _) => FollowZoom(view, size);
        };
        size.Changed += () => Dispatcher.InvokeAsync(() =>
        {
            if (WebView.WebView is { } view && Math.Abs(view.ZoomFactor - size.Factor) > 0.001) view.ZoomFactor = size.Factor;
        });
        PreviewKeyDown += (_, e) =>
        {
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            SizeKey? key = e.Key switch
            {
                System.Windows.Input.Key.OemPlus or System.Windows.Input.Key.Add => SizeKey.Larger,
                System.Windows.Input.Key.OemMinus or System.Windows.Input.Key.Subtract => SizeKey.Smaller,
                System.Windows.Input.Key.D0 or System.Windows.Input.Key.NumPad0 => SizeKey.Reset,
                _ => null,
            };
            if (key is null) return;
            e.Handled = true;
            _ = size.PressAsync(key.Value, "window", DateTimeOffset.Now);
        };

        SourceInitialized += (_, _) => ApplyTitleBar();

        WebView.Services = services;
        WebView.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(Root) });
    }

    /// <summary>Stops the embedded browser from loading or navigating to anything except the app's own pages.</summary>
    private void LockDown(CoreWebView2 core)
    {
        var s = core.Settings;
        s.IsReputationCheckingRequired = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsSwipeNavigationEnabled = false;
#if !DEBUG
        s.AreDevToolsEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
#endif

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (OriginPolicy.IsAppUri(e.Request.Uri)) return;
            e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked by DOG.ai", "");
            _audit.Record("webview", StripQuery(e.Request.Uri), allowed: false, "outside app origin");
        };
        core.NavigationStarting += (_, e) =>
        {
            if (OriginPolicy.IsAppUri(e.Uri)) return;
            e.Cancel = true;
            _audit.Record("webview", StripQuery(e.Uri), allowed: false, "navigation outside app");
        };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, e) => e.Cancel = true;
    }

    /// <summary>
    /// The control's zoom changed (Ctrl+scroll, or DOG.ai setting it): a zoom between or beyond the sizes offered is put
    /// back on the nearest one, and the size is saved. Setting it back raises this again, which then finds nothing to do.
    /// </summary>
    private static void FollowZoom(Microsoft.Web.WebView2.Wpf.WebView2 view, InterfaceSize size)
    {
        var percent = InterfaceSize.OfFactor(view.ZoomFactor);
        if (Math.Abs(view.ZoomFactor - percent / 100.0) > 0.001)
        {
            view.ZoomFactor = percent / 100.0;
            return;
        }
        if (percent == size.Percent) return;
        // A zoom by the wheel is the page's own until DOG.ai sets it too: set by the user only, a reload of the page
        // went back to the size DOG.ai set last.
        view.ZoomFactor = percent / 100.0;
        _ = size.SetAsync(percent);
    }

    /// <summary>Makes the Windows title bar dark to match the app.</summary>
    private void ApplyTitleBar()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = 1;
        _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int));
    }

    private const int UseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static string StripQuery(string uri)
    {
        var i = uri.IndexOfAny(['?', '#']);
        return i < 0 ? uri : uri[..i];
    }
}
