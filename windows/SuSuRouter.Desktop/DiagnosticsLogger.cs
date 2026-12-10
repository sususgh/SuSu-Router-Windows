using System.IO;
using System.Text.Json;

namespace SuSuRouter.Desktop;

internal static class DiagnosticsLogger
{
    private static readonly object Gate = new();
    private const long MaxLogBytes = 5 * 1024 * 1024;
    private const int RetainedFiles = 5;

    private static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SuSuRouter", "logs");

    public static string CurrentLogPath => Path.Combine(LogDirectory, "susu-router.jsonl");

    public static void Info(string eventName, string message) => Write("info", eventName, message, null);
    public static void Warning(string eventName, string message, Exception? exception = null) =>
        Write("warning", eventName, message, exception);
    public static void Error(string eventName, string message, Exception? exception = null) =>
        Write("error", eventName, message, exception);

    private static void Write(string level, string eventName, string message, Exception? exception)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                RotateIfNeeded();
                var record = new
                {
                    timestamp_utc = DateTimeOffset.UtcNow,
                    level,
                    event_name = eventName,
                    message = Sanitize(message),
                    exception_type = exception?.GetType().FullName,
                    exception_message = exception is null ? null : Sanitize(exception.Message),
                    stack_trace = exception?.StackTrace
                };
                File.AppendAllText(CurrentLogPath, JsonSerializer.Serialize(record) + Environment.NewLine);
            }
        }
        catch
        {
            // Diagnostics must never crash or block the router UI.
        }
    }

    private static void RotateIfNeeded()
    {
        if (!File.Exists(CurrentLogPath) || new FileInfo(CurrentLogPath).Length < MaxLogBytes)
            return;

        var oldest = Path.Combine(LogDirectory, $"susu-router.{RetainedFiles}.jsonl");
        if (File.Exists(oldest)) File.Delete(oldest);

        for (var i = RetainedFiles - 1; i >= 1; i--)
        {
            var source = Path.Combine(LogDirectory, $"susu-router.{i}.jsonl");
            var destination = Path.Combine(LogDirectory, $"susu-router.{i + 1}.jsonl");
            if (File.Exists(source)) File.Move(source, destination, true);
        }

        File.Move(CurrentLogPath, Path.Combine(LogDirectory, "susu-router.1.jsonl"), true);
    }

    private static string Sanitize(string value)
    {
        // Avoid writing URL query strings or common credential assignments to local logs.
        var sanitized = System.Text.RegularExpressions.Regex.Replace(
            value, @"(?i)(token|password|secret|api[_-]?key)\s*[:=]\s*[^\s&;]+", "$1=[REDACTED]");
        return System.Text.RegularExpressions.Regex.Replace(sanitized, @"https?://[^\s?]+\?[^\s]+", "[URL_WITH_QUERY_REDACTED]");
    }
}
