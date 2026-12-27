using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Server.MirObjects;

namespace Server.MirEnvir;

internal static partial class ScriptExternalData
{
    private const int MaxBodyBytes = 16 * 1024;
    private const int MaxRequests = 16;
    private static readonly Regex LegacyString = new(@"<\$STR\((S[0-9]{1,4})\)>", RegexOptions.IgnoreCase);
    private static readonly Regex LegacyDestination = new(@"^S[0-9]{1,4}$", RegexOptions.IgnoreCase);
    private static readonly Regex TrustedLabel = new(@"^@[\p{L}\p{N}_]{1,25}$");
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Dictionary<PlayerObject, Request> pending = new();
    private static readonly ConcurrentQueue<Completion> finished = new();
    private static HttpClient client;
    private static HashSet<string> allowedOrigins = new(StringComparer.OrdinalIgnoreCase);
    private static int timeoutMs;
    private static bool allowLoopback;

    private sealed record Request(PlayerObject Player, uint NpcId, int ScriptId, string Callback, string Output);
    private sealed record Completion(Request Request, int Status, string Body, string Error);

    internal static bool IsCallbackLabel(string label) => TrustedLabel.IsMatch(label);

    internal static void Start()
    {
        Stop();
        string path = Path.Combine(Settings.ConfigPath, "ScriptExternalData.ini");
        if (!File.Exists(path)) return;

        var ini = new InIReader(path);
        if (!ini.ReadBoolean("HTTP", "Enabled", false)) return;
        allowLoopback = ini.ReadBoolean("HTTP", "AllowLoopback", false);
        timeoutMs = Math.Clamp(ini.ReadInt32("HTTP", "TimeoutMs", 3000), 200, 15000);
        allowedOrigins = ini.ReadString("HTTP", "AllowedOrigins", string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(value => Uri.TryCreate(value, UriKind.Absolute, out Uri uri) && AllowedScheme(uri, allowLoopback) &&
                uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0 ? Origin(uri) : null)
            .Where(value => value != null).ToHashSet(StringComparer.OrdinalIgnoreCase);

        bool loopback = allowLoopback;
        client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            ConnectCallback = (context, ct) => Connect(context.DnsEndPoint, loopback, ct)
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    internal static void Stop()
    {
        client?.Dispose();
        client = null;
        pending.Clear();
        finished.Clear();
        allowedOrigins.Clear();
    }

    internal static void Process(Envir world)
    {
        for (int count = 0; count < MaxRequests && finished.TryDequeue(out Completion result); count++)
        {
            Request request = result.Request;
            PlayerObject player = request.Player;
            if (!pending.TryGetValue(player, out Request current) || !ReferenceEquals(request, current)) continue;
            pending.Remove(player);
            if (player.Node == null || player.Connection == null) continue;

            SetNamed(player, "HttpStatus", result.Status);
            SetNamed(player, "HttpError", result.Error);
            if (request.Output.Length != 0) SetOutput(player, request.Output, result.Body);
            if (request.Callback.Length == 0 || !world.Scripts.TryGetValue(request.ScriptId, out NPCScript script) ||
                script.LoadedObjectID != request.NpcId || !script.NPCPages.Any(page => page.Key.Equals(request.Callback, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (world.DefaultNPC != script && (NPCObject.Get(request.NpcId) is not { } actor ||
                actor.CurrentMap != player.CurrentMap || !Functions.InRange(actor.CurrentLocation, player.CurrentLocation, Globals.DataRange)))
                continue;

            player.NPCDelayed = true;
            script.Call(player, request.NpcId, request.Callback);
        }
    }

    internal static bool StartRequest(PlayerObject player, string url, string body, string contentType, string label, string output)
    {
        if (pending.ContainsKey(player)) return false;
        if (player.Node == null || pending.Count >= MaxRequests ||
            (label.Length != 0 && !IsCallbackLabel(label)) ||
            (output.Length != 0 && !ValidOutput(output)) ||
            (body != null && Encoding.UTF8.GetByteCount(body) > MaxBodyBytes))
            return false;

        var request = new Request(player, player.NPCObjectID, player.NPCScriptID, label.Length == 0 ? "" : "[" + label + "]", output);
        pending.Add(player, request);

        if (client == null || !Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
            !AllowedScheme(uri, allowLoopback) || !allowedOrigins.Contains(Origin(uri)))
        {
            finished.Enqueue(new Completion(request, 0, string.Empty, "blocked"));
            return true;
        }

        _ = RunRequest(client, request, uri, body, contentType, timeoutMs);
        return true;
    }

    private static async Task RunRequest(HttpClient http, Request request, Uri uri, string body, string contentType, int milliseconds)
    {
        using var timeout = new CancellationTokenSource(milliseconds);
        using var message = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, uri);
        if (body != null) message.Content = new StringContent(body, Encoding.UTF8, contentType);

        try
        {
            using HttpResponseMessage reply = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            using Stream stream = await reply.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var output = new MemoryStream();
            byte[] buffer = new byte[4096];
            while (true)
            {
                int count = await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                if (count == 0) break;
                if (output.Length + count > MaxBodyBytes)
                {
                    finished.Enqueue(new Completion(request, (int)reply.StatusCode, "", "too-large"));
                    return;
                }
                output.Write(buffer, 0, count);
            }
            finished.Enqueue(new Completion(request, (int)reply.StatusCode, Utf8.GetString(output.GetBuffer(), 0, (int)output.Length),
                reply.IsSuccessStatusCode ? "" : "http"));
        }
        catch (OperationCanceledException)
        {
            finished.Enqueue(new Completion(request, 0, "", timeout.IsCancellationRequested ? "timeout" : "stopped"));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or DecoderFallbackException)
        {
            finished.Enqueue(new Completion(request, 0, "", "network"));
        }
    }

    private static bool AllowedScheme(Uri uri, bool loopback)
    {
        return uri.UserInfo.Length == 0 && (uri.Scheme == Uri.UriSchemeHttps ||
            (loopback && uri.Scheme == Uri.UriSchemeHttp && IsLocalName(uri.IdnHost)));
    }

    private static bool IsLocalName(string host)
    {
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            (IPAddress.TryParse(host, out IPAddress ip) && IPAddress.IsLoopback(ip));
    }

    private static string Origin(Uri uri) => uri.GetLeftPart(UriPartial.Authority);

    private static async ValueTask<Stream> Connect(DnsEndPoint endpoint, bool loopback, CancellationToken token)
    {
        var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, token).ConfigureAwait(false);
        foreach (IPAddress address in addresses)
        {
            IPAddress ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
            if (!IsPublic(ip) && !(loopback && IsLocalName(endpoint.Host) && IPAddress.IsLoopback(ip))) continue;

            var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(ip, endpoint.Port, token).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException) { socket.Dispose(); }
            catch { socket.Dispose(); throw; }
        }
        throw new HttpRequestException("Domain did not yield a permitted and reachable address.");
    }

    private static bool IsPublic(IPAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        if (bytes.Length == 4)
        {
            return bytes[0] is not (0 or 10 or 127) && bytes[0] < 224 &&
                !(bytes[0] == 100 && bytes[1] is >= 64 and < 128) &&
                !(bytes[0] == 169 && bytes[1] == 254) &&
                !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
                !(bytes[0] == 192 && bytes[1] is 0 or 168) &&
                !(bytes[0] == 198 && bytes[1] is 18 or 19);
        }
        return (bytes[0] & 0xe0) == 0x20 && !(bytes[0] == 0x20 && bytes[1] == 0x02) &&
            !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0);
    }

    private static bool ValidOutput(string variable)
    {
        return LegacyDestination.IsMatch(variable) || ScriptVars.TryParseVar(variable, out var parsed) && parsed.IsString;
    }

    /// <param name="number">变量是 @@InputInteger 的 N1 这种，和 S1 存在一起（claude/gom-cmd5-small）。</param>
    internal static bool SetOutput(PlayerObject player, string variable, string value, bool number = false)
    {
        if (number || LegacyDestination.IsMatch(variable))
        {
            string key = variable.ToUpperInvariant();
            int existing = player.NPCVar.FindIndex(entry => entry.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            var updated = new KeyValuePair<string, string>(key, value);
            if (existing < 0) player.NPCVar.Add(updated);
            else player.NPCVar[existing] = updated;
            return true;
        }
        if (!ScriptVars.TryParseVar(variable, out var output)) return false;
        ScriptVars.SetString(player, output, value);
        return true;
    }

    internal static bool TryLegacyValue(PlayerObject player, string spec, out string value)
    {
        value = null;
        if (player == null || !LegacyDestination.IsMatch(spec)) return false;
        value = player.NPCVar.FirstOrDefault(entry => entry.Key.Equals(spec, StringComparison.OrdinalIgnoreCase)).Value;
        return value != null;
    }

    internal static string ReplaceTokens(PlayerObject player, string text)
    {
        if (player == null || !text.Contains("<$", StringComparison.Ordinal)) return text;
        return LegacyString.Replace(text, match => TryLegacyValue(player, match.Groups[1].Value, out string value) ? value : match.Value);
    }

    private static void SetNamed(PlayerObject player, string name, string value)
    {
        ScriptVars.SetString(player, ScriptVars.Named(player, ScriptVars.VarScope.Player, name, true), value);
    }

    private static void SetNamed(PlayerObject player, string name, int value)
    {
        ScriptVars.SetInt(player, ScriptVars.Named(player, ScriptVars.VarScope.Player, name, false), value);
    }
}
