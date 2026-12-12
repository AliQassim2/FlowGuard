using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;

namespace FlowGuard.UI.Services;

/// <summary>
/// Sends a problem report or suggestion straight to the developer's inbox, from inside the app:
/// no email app, browser or account needed on the user's side.
/// <para>
/// Uses FormSubmit (formsubmit.co), a free form-to-email relay that needs no account or key: the
/// very first message sends the inbox owner a one-time "activate" email, and every message after
/// that is forwarded.
/// </para>
/// </summary>
internal static class FeedbackSender
{
    public const string SupportEmail = "aliqassim532@gmail.com";

    private const string Endpoint = "https://formsubmit.co/ajax/" + SupportEmail;

    /// <summary>FormSubmit ties a form to the page it is sent from; this is ours.</summary>
    private const string FormPage = "https://github.com/AliQassim2/FlowGuard";

    private const int LogLines = 150;

    public static string AppVersion()
    {
        string version = typeof(FeedbackSender).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
            ?? typeof(FeedbackSender).Assembly.GetName().Version?.ToString() ?? "?";
        int plus = version.IndexOf('+');
        return plus > 0 ? version[..plus] : version;
    }

    /// <returns>Null when sent, otherwise a short reason.</returns>
    public static async Task<string?> SendAsync(string kind, string message, string? replyTo, bool includeLog,
        CancellationToken cancel = default)
    {
        string version = AppVersion();
        var fields = new Dictionary<string, string>
        {
            ["_subject"] = $"FlowGuard {version}: {kind}",
            ["_template"] = "box",
            ["_captcha"] = "false",
            ["Type"] = kind,
            ["Message"] = message.Trim(),
            ["FlowGuard"] = version,
            ["Windows"] = Environment.OSVersion.VersionString,
        };
        if (!string.IsNullOrWhiteSpace(replyTo))
        {
            fields["email"] = replyTo.Trim();   // FormSubmit makes this the reply-to address
        }
        if (includeLog)
            fields["Log (last lines)"] = LogTail();

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = JsonContent.Create(fields),
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Referrer = new Uri(FormPage);
            request.Headers.TryAddWithoutValidation("Origin", "https://github.com");
            request.Headers.UserAgent.ParseAdd($"FlowGuard/{version}");

            using HttpResponseMessage response = await http.SendAsync(request, cancel);
            string body = await response.Content.ReadAsStringAsync(cancel);
            (bool success, string? serverMessage) = ReadReply(body);
            if (response.IsSuccessStatusCode && success)
            {
                Log.Info($"Feedback sent ({kind}, {message.Length} chars, log {(includeLog ? "included" : "not included")})");
                return null;
            }
            Log.Info($"Feedback not accepted: HTTP {(int)response.StatusCode} {Shorten(body)}");
            return string.IsNullOrWhiteSpace(serverMessage)
                ? $"The server said no (HTTP {(int)response.StatusCode})."
                : $"The server said: {Shorten(serverMessage)}";
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return "No answer from the server. Check your internet and try again.";
        }
        catch (HttpRequestException ex)
        {
            Log.Info($"Feedback failed: {ex.Message}");
            return "Couldn't reach the server. Check your internet and try again.";
        }
    }

    /// <summary>The last lines of FlowGuard's own log (errors and startup info), for diagnosis.</summary>
    private static string LogTail()
    {
        try
        {
            if (!File.Exists(Log.FilePath))
                return "(no log)";
            using var stream = new FileStream(Log.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var lines = new Queue<string>(LogLines + 1);
            while (reader.ReadLine() is { } line)
            {
                lines.Enqueue(line);
                if (lines.Count > LogLines)
                    lines.Dequeue();
            }
            string text = string.Join("\n", lines);
            return text.Length > 20_000 ? text[^20_000..] : text;
        }
        catch (Exception ex)
        {
            return $"(couldn't read the log: {ex.Message})";
        }
    }

    private static string Shorten(string s) => s.Length > 200 ? s[..200] : s;

    /// <summary>Reads {"success": "true"|true, "message": "..."} leniently.</summary>
    private static (bool Success, string? Message) ReadReply(string body)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            var root = doc.RootElement;
            bool ok = root.TryGetProperty("success", out var s) &&
                      (s.ValueKind == System.Text.Json.JsonValueKind.True ||
                       (s.ValueKind == System.Text.Json.JsonValueKind.String && string.Equals(s.GetString(), "true", StringComparison.OrdinalIgnoreCase)));
            string? msg = root.TryGetProperty("message", out var m) && m.ValueKind == System.Text.Json.JsonValueKind.String ? m.GetString() : null;
            return (ok, msg);
        }
        catch (System.Text.Json.JsonException)
        {
            return (false, null);   // e.g. an HTML error page
        }
    }
}
