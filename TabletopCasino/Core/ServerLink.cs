using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace TabletopCasino.Core;

public enum LinkState { Off, Connecting, Online, Offline, NeedsUpdate }

// The connection to one place on the server. Works in the background and reconnects by itself;
// what arrives waits in Messages until the plugin picks it up. A null message means the connection was lost.
public sealed class ServerLink : IDisposable
{
    private const int Version = 4;
    private const int MaxMessageBytes = 256 * 1024;
    private const int TooOld = 4000; // closing code
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly Uri address;
    private readonly string hello;
    private readonly TimeSpan firstRetry, maxRetry;
    private readonly CancellationTokenSource stop = new();
    private volatile LinkState state = LinkState.Connecting;
    private volatile Channel<string>? outbox; // one per connection, so nothing old is sent after reconnecting

    public ServerLink(string server, string place, string player, bool watch, TimeSpan? firstRetry = null)
    {
        address = new Uri($"ws{server[4..]}/place/{place}/live"); // http -> ws, https -> wss
        hello = JsonSerializer.Serialize(new { type = "hello", version = Version, player, watch });
        this.firstRetry = firstRetry ?? TimeSpan.FromSeconds(2);
        maxRetry = TimeSpan.FromSeconds(address.IsLoopback ? 4 : 60); // the player is waiting for a server they just started
        _ = Task.Run(Run);
    }

    public LinkState State => state;

    public ConcurrentQueue<ServerMessage?> Messages { get; } = new();

    public void Send(object message) => outbox?.Writer.TryWrite(JsonSerializer.Serialize(message));

    // Doesn't wait, so it can be used while playing
    public void Dispose() => stop.Cancel();

    private async Task Run()
    {
        var retry = firstRetry;
        while (!stop.IsCancellationRequested)
        {
            using var socket = new ClientWebSocket();
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(15);
            using var ended = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            try
            {
                using (var patience = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
                {
                    patience.CancelAfter(Patience);
                    await socket.ConnectAsync(address, patience.Token).ConfigureAwait(false);
                }
                var mine = Channel.CreateUnbounded<string>();
                mine.Writer.TryWrite(hello);
                outbox = mine;
                var sending = SendAll(socket, mine.Reader, ended.Token);
                await (await Task.WhenAny(Listen(socket, ended.Token), sending).ConfigureAwait(false)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Any trouble means the same thing here: we're offline, so try again later
            }
            outbox = null;
            ended.Cancel();
            if (stop.IsCancellationRequested)
                return;

            var wasOnline = state == LinkState.Online;
            if ((int?)socket.CloseStatus == TooOld)
            {
                state = LinkState.NeedsUpdate;
                Messages.Enqueue(null);
                return;
            }
            state = LinkState.Offline;
            Messages.Enqueue(null);
            var wait = wasOnline ? firstRetry : retry;
            retry = wait * 2 < maxRetry ? wait * 2 : maxRetry;
            try
            {
                // A little randomness, so not everyone comes back in the same instant
                await Task.Delay(wait * (0.75 + Random.Shared.NextDouble() / 2), stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static async Task SendAll(ClientWebSocket socket, ChannelReader<string> messages, CancellationToken cancel)
    {
        await foreach (var text in messages.ReadAllAsync(cancel).ConfigureAwait(false))
            await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancel).ConfigureAwait(false);
    }

    // Returns when the server says goodbye, throws when the connection breaks
    private async Task Listen(ClientWebSocket socket, CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        using var bytes = new MemoryStream();
        while (true)
        {
            bytes.SetLength(0);
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(), cancel).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close)
                    return;
                bytes.Write(buffer, 0, part.Count);
                if (bytes.Length > MaxMessageBytes)
                    throw new InvalidDataException();
            }
            while (!part.EndOfMessage);

            ServerMessage? message;
            try { message = JsonSerializer.Deserialize<ServerMessage>(bytes.GetBuffer().AsSpan(0, (int)bytes.Length), JsonSerializerOptions.Web); }
            catch (JsonException) { continue; }
            if (message == null)
                continue;
            Messages.Enqueue(message);
            if (message.Type == "welcome")
                state = LinkState.Online;
        }
    }
}
