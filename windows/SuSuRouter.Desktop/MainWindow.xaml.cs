using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace SuSuRouter.Desktop;

public partial class MainWindow : Window
{
    private readonly HttpListener _server = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _uptime = Stopwatch.StartNew();
    private readonly NetworkPathDiagnostic _pathDiagnostic = new();
    private readonly AsnLookup _asnLookup = new();
    private readonly DualStackDiagnostic _dualStackDiagnostic = new();
    private string _wwwRoot = "";
    private const string BaseUrl = "http://127.0.0.1:17890/";

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += (_, _) => { _stop.Cancel(); _server.Close(); };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            DiagnosticsLogger.Info("window_loaded", "Initializing local dashboard host.");
            _wwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (!File.Exists(Path.Combine(_wwwRoot, "index.html")))
                throw new FileNotFoundException("未找到主分支 Quickstart UI 文件。");
            _server.Prefixes.Add(BaseUrl);
            _server.Start();
            _ = Task.Run(() => ServeAsync(_stop.Token));
            await Dashboard.EnsureCoreWebView2Async();
            Dashboard.CoreWebView2.Settings.AreDevToolsEnabled = false;
            Dashboard.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            Dashboard.CoreWebView2.Navigate(BaseUrl);
            StartupOverlay.Visibility = Visibility.Collapsed;
            DiagnosticsLogger.Info("dashboard_ready", $"Dashboard is serving on {BaseUrl}.");
        }
        catch (Exception ex)
        {
            DiagnosticsLogger.Error("startup_failed", "Desktop startup failed.", ex);
            MessageBox.Show("SuSu Router 启动失败：\n" + ex.Message, "启动错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
        }
    }

    private async Task ServeAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && _server.IsListening)
        {
            HttpListenerContext context;
            try { context = await _server.GetContextAsync(); }
            catch (Exception ex)
            {
                if (!cancellationToken.IsCancellationRequested)
                    DiagnosticsLogger.Warning("http_listener_stopped", "Local dashboard listener stopped unexpectedly.", ex);
                break;
            }
            _ = Task.Run(() => HandleAsync(context), cancellationToken);
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var path = Uri.UnescapeDataString(context.Request.Url?.AbsolutePath ?? "/");
            if (path == "/cgi-bin/susu-topology-validate")
            {
                var wanId = context.Request.QueryString["wan_id"] ?? "";
                var lanId = context.Request.QueryString["lan_id"] ?? "";
                await WriteJsonAsync(context, NetworkTopologyValidator.Validate(wanId, lanId));
                return;
            }
            if (path == "/cgi-bin/susu-diagnostics")
            {
                await WriteJsonAsync(context, new
                {
                    schema_version = 1,
                    sample_time_utc = DateTimeOffset.UtcNow,
                    application_version = typeof(MainWindow).Assembly.GetName().Version?.ToString(),
                    uptime_seconds = (long)_uptime.Elapsed.TotalSeconds,
                    log_file = DiagnosticsLogger.CurrentLogPath,
                    log_file_exists = File.Exists(DiagnosticsLogger.CurrentLogPath)
                });
                return;
            }
            if (path == "/cgi-bin/susu-status")
            {
                await WriteJsonAsync(context, BuildTelemetry());
                return;
            }
            if (path == "/cgi-bin/susu-network-status")
            {
                await WriteJsonAsync(context, new
                {
                    schema_version = 1,
                    sample_time_epoch = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    network_interfaces = new { @interface = NetworkAdapterInventory.Read() },
                    services = new
                    {
                        forwarding_backend = "not_implemented",
                        routing_enabled = false,
                        dhcp_server_enabled = false,
                        dns_forwarding_enabled = false
                    }
                });
                return;
            }
            if (path == "/cgi-bin/susu-asn-lookup")
            {
                var ip = context.Request.QueryString["ip"] ?? "";
                var allowOnlineFallback = string.Equals(
                    context.Request.QueryString["online"], "1", StringComparison.Ordinal);
                try
                {
                    var result = await _asnLookup.LookupAsync(ip, allowOnlineFallback, _stop.Token);
                    await WriteJsonAsync(context, result);
                }
                catch (Exception ex)
                {
                    context.Response.StatusCode = 400;
                    await WriteJsonAsync(context, new { error = ex.Message });
                }
                return;
            }
            if (path == "/cgi-bin/susu-dualstack-diagnostic")
            {
                try
                {
                    var result = await _dualStackDiagnostic.RunAsync(_stop.Token);
                    await WriteJsonAsync(context, result);
                }
                catch (Exception ex)
                {
                    context.Response.StatusCode = 500;
                    await WriteJsonAsync(context, new { error = ex.Message });
                }
                return;
            }
            if (path == "/cgi-bin/susu-path-diagnostic")
            {
                var target = context.Request.QueryString["target"] ?? "1.1.1.1";
                var hopsText = context.Request.QueryString["max_hops"];
                var maxHops = int.TryParse(hopsText, out var parsedHops) ? parsedHops : 12;
                try
                {
                    var result = await _pathDiagnostic.RunAsync(target, maxHops, _stop.Token);
                    await WriteJsonAsync(context, result);
                }
                catch (Exception ex)
                {
                    context.Response.StatusCode = 400;
                    await WriteJsonAsync(context, new { error = ex.Message });
                }
                return;
            }
            if (path == "/ubus")
            {
                context.Response.StatusCode = 501;
                await WriteTextAsync(context, "Windows preview shell: OpenWrt ubus management bridge is not implemented yet.");
                return;
            }

            var relative = path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(relative)) relative = "index.html";
            var fullPath = Path.GetFullPath(Path.Combine(_wwwRoot, relative));
            var root = Path.GetFullPath(_wwwRoot) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }
            context.Response.ContentType = MimeType(Path.GetExtension(fullPath));
            context.Response.Headers["Cache-Control"] = "no-store";
            await using var stream = File.OpenRead(fullPath);
            context.Response.ContentLength64 = stream.Length;
            await stream.CopyToAsync(context.Response.OutputStream);
            context.Response.Close();
        }
        catch (Exception ex)
        {
            DiagnosticsLogger.Warning("http_request_failed", "A local dashboard request could not be completed.", ex);
            try { context.Response.Abort(); } catch { }
        }
    }

    private object BuildTelemetry()
    {
        var interfaces = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n =>
            {
                var stats = n.GetIPStatistics();
                return new { name = n.Name, rx_bytes = (long)stats.BytesReceived, tx_bytes = (long)stats.BytesSent };
            }).ToArray();
        return new
        {
            sample_time_epoch = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            interfaces,
            uptime_seconds = (long)_uptime.Elapsed.TotalSeconds
        };
    }

    private static async Task WriteJsonAsync(HttpListenerContext context, object value)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers["Cache-Control"] = "no-store";
        await WriteTextAsync(context, JsonSerializer.Serialize(value));
    }

    private static async Task WriteTextAsync(HttpListenerContext context, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes);
        context.Response.Close();
    }

    private static string MimeType(string ext) => ext.ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".json" => "application/json; charset=utf-8",
        _ => "application/octet-stream"
    };
}
