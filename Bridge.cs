using DisCatSharp.Entities;
using DisCatSharp.Voice;

// Holds the voice connection and the per-speaker NDI senders.
// - NDI source names use the account username (stable), so OBS keeps the same source
//   even if someone changes their server nickname.
// - A watchdog rejoins the channel if the bot gets disconnected. NDI sources are kept
//   alive during a rejoin, so OBS does not lose them.
static class Bridge
{
    public static int SampleRate = 48000;   // measured: 50 frames/s x 1920 bytes = 48 kHz mono 16-bit
    public static int Channels = 1;

    // The GUI replaces these; by default they write to the console.
    public static Action<string> Log = Console.WriteLine;
    public static event Action<string>? SourceAdded;

    static readonly Dictionary<ulong, Ndi.Sender> Senders = new();
    static readonly object Gate = new();

    static VoiceConnection? _connection;
    static DiscordChannel? _channel;
    static CancellationTokenSource? _watchdog;
    static volatile bool _needReconnect;

    public static bool IsRunning => _channel is not null;

    public static async Task StartAsync(DiscordChannel channel)
    {
        Stop();   // leave any previous channel first, and reset the sources

        _channel = channel;
        _needReconnect = false;
        try
        {
            await ConnectAsync();
        }
        catch
        {
            _channel = null;   // not running: lets the window go back to "ready"
            throw;
        }

        _watchdog = new CancellationTokenSource();
        _ = Task.Run(() => WatchdogLoop(_watchdog.Token));
    }

    static async Task ConnectAsync()
    {
        var channel = _channel ?? throw new InvalidOperationException("No channel selected.");
        var connection = await ConnectWithTimeoutAsync(channel);
        _connection = connection;

        connection.VoiceReceived += (_, e) =>
        {
            if (e.User is not null)
                OnAudio(e.User, e.PcmData.ToArray());
            return Task.CompletedTask;
        };

        connection.VoiceSocketErrored += (_, _) =>
        {
            Log("[VOICE] socket error, will rejoin.");
            _needReconnect = true;
            return Task.CompletedTask;
        };
    }

    // Joining normally takes 1-3 s. If it hangs (for example a leftover session from a
    // previous run), give up after 20 s with a clear error instead of waiting forever.
    static async Task<VoiceConnection> ConnectWithTimeoutAsync(DiscordChannel channel)
    {
        // Diagnostics: what does the bot think about this channel?
        try
        {
            var me = channel.Guild?.CurrentMember;
            var perms = me is null ? "unknown" : channel.PermissionsFor(me).ToString();
            var users = channel.Users?.Count() ?? -1;
            var limit = channel.UserLimit;
            Log($"[VOICE] joining '{channel.Name}' (type {channel.Type}, user limit {limit}, {users} in channel)");
            Log($"[VOICE] bot permissions here: {perms}");
            var cur = me?.VoiceState?.Channel;
            if (cur is not null) Log($"[VOICE] gateway says the bot is already in '{cur.Name}' (stale session?)");
        }
        catch (Exception ex) { Log($"[VOICE] diagnostics failed: {ex.Message}"); }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var connectTask = channel.ConnectAsync();
        var finished = await Task.WhenAny(connectTask, Task.Delay(TimeSpan.FromSeconds(20)));
        if (finished == connectTask) Log($"[VOICE] connected in {sw.ElapsedMilliseconds} ms");
        if (finished != connectTask)
        {
            // If it eventually completes, drop that stray connection.
            _ = connectTask.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                    try { t.Result.Disconnect(); } catch { /* already gone */ }
            });
            throw new TimeoutException(
                "The voice connection did not finish setting up within 20 seconds (Discord accepted the join, " +
                "but the voice handshake never completed). In Discord, right-click the bot in the voice " +
                "channel and choose Disconnect, then press Start again. If it keeps happening, the cause is " +
                "likely in the voice library or on Discord's side, not in your settings.");
        }
        return await connectTask;
    }

    // Every 5 s: if the bot is no longer in its channel (or the voice socket errored),
    // rejoin. Two misses in a row are required, to ignore short cache hiccups.
    static async Task WatchdogLoop(CancellationToken ct)
    {
        var misses = 0;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
            catch (OperationCanceledException) { return; }

            var channel = _channel;
            if (channel is null) return;

            var inChannel = channel.Guild?.CurrentMember?.VoiceState?.Channel?.Id == channel.Id;
            misses = inChannel ? 0 : misses + 1;

            if (!_needReconnect && misses < 2) continue;

            Log("[VOICE] disconnected, rejoining...");
            try { _connection?.Disconnect(); } catch { /* already gone */ }
            _connection = null;

            try { await Task.Delay(TimeSpan.FromSeconds(2), ct); }
            catch (OperationCanceledException) { return; }

            try
            {
                await ConnectAsync();
                _needReconnect = false;
                misses = 0;
                Log("[VOICE] rejoined.");
            }
            catch (Exception ex)
            {
                Log($"[VOICE] rejoin failed ({ex.Message}), retrying in 5 s.");
                _needReconnect = true;
            }
        }
    }

    static void OnAudio(DiscordUser user, byte[] pcm)
    {
        Ndi.Sender? sender;
        lock (Gate)
        {
            if (!Senders.TryGetValue(user.Id, out sender))
            {
                var name = $"Discord - {user.Username}";
                sender = new Ndi.Sender(name);
                Senders[user.Id] = sender;
                Log($"[NDI] new source: {name}");
                SourceAdded?.Invoke(name);
            }
        }
        sender.Send(pcm, SampleRate, Channels);
    }

    public static void Stop()
    {
        _watchdog?.Cancel();
        _watchdog = null;
        _channel = null;
        _needReconnect = false;

        var connection = _connection;
        _connection = null;
        try { connection?.Disconnect(); } catch { /* already gone */ }

        lock (Gate)
        {
            foreach (var s in Senders.Values) s.Dispose();
            Senders.Clear();
        }
    }
}
