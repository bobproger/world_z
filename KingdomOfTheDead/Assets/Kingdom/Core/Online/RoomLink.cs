using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Kotd.Core
{
    public enum PacketKind { Hello, Peer, Left, Host, Data, Lost }

    /// <summary>Сообщение из комнаты. Data хозяина начинается с номера гостя, который его прислал.</summary>
    public readonly struct Packet
    {
        public readonly PacketKind Kind;
        public readonly int From;
        public readonly bool HostOn;
        public readonly byte[] Data;
        public Packet(PacketKind kind, int from = 0, bool hostOn = false, byte[] data = null) { Kind = kind; From = from; HostOn = hostOn; Data = data; }
    }

    /// <summary>Связь с комнатой. Игра читает и пишет из своего потока и никогда не ждёт сеть.</summary>
    public interface ILink
    {
        bool Open { get; }
        /// <summary>Мой номер в комнате: 0 — хозяин.</summary>
        int Number { get; }
        bool TryTake(out Packet packet);
        void Send(byte[] message);
    }

    public enum LinkState { Connecting, Open, Lost, Refused, Closed }

    /// <summary>Комната на сервере Cloudflare. Обрыв чинит сама: возвращается с тем же ID.</summary>
    public sealed class RoomLink : ILink, IDisposable
    {
        public const string Server = "wss://kingdom-online.bob-dev.workers.dev";
        const int Protocol = 1, MaxMessage = 1 << 20;
        readonly string _server, _name;
        readonly bool _host;
        readonly ConcurrentQueue<Packet> _in = new ConcurrentQueue<Packet>();
        readonly ConcurrentQueue<byte[]> _out = new ConcurrentQueue<byte[]>();
        readonly SemaphoreSlim _wake = new SemaphoreSlim(0);
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        volatile string _id, _key, _problem;
        volatile int _state, _number;
        long _heard;

        RoomLink(string server, bool host, string id, string key, string name)
        {
            _server = server.TrimEnd('/'); _host = host; _id = id; _key = key; _name = name;
            Task.Run(Run);
        }

        /// <summary>Хозяин. Без id сервер заводит новую комнату, с id и key возвращает в прежнюю.</summary>
        public static RoomLink Host(string server, string name, string id = null, string key = null) => new RoomLink(server, true, string.IsNullOrEmpty(key) ? null : id, key, name);
        public static RoomLink Join(string server, string name, string id) => new RoomLink(server, false, id, null, name);

        public string Id => _id;
        public string Key => _key;
        public LinkState State => (LinkState)_state;
        public bool Open => State == LinkState.Open;
        public int Number => _number;
        /// <summary>Почему не вышло, словами для игрока.</summary>
        public string Problem => _problem;

        public bool TryTake(out Packet packet) => _in.TryDequeue(out packet);
        public void Send(byte[] message) { if (!Open) return; _out.Enqueue(message); _wake.Release(); }
        /// <summary>Уходит, дав уже написанному долететь.</summary>
        public void Dispose() { if (State == LinkState.Closed) return; _state = (int)LinkState.Closed; _stop.CancelAfter(1200); _wake.Release(); }

        Uri Address()
        {
            string name = "&name=" + Uri.EscapeDataString(_name ?? ""), v = "&v=" + Protocol;
            return new Uri(!_host ? $"{_server}/rooms/{_id}?role=guest{v}{name}" : _id != null ? $"{_server}/rooms/{_id}?role=host&key={_key}{v}{name}" : $"{_server}/rooms/new?role=host{v}{name}");
        }

        async Task Run()
        {
            int failures = 0;
            while (!_stop.IsCancellationRequested && State != LinkState.Refused && State != LinkState.Closed)
            {
                using (var ws = new ClientWebSocket())
                {
                    try
                    {
                        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
                        {
                            limit.CancelAfter(12000);
                            await ws.ConnectAsync(Address(), limit.Token).ConfigureAwait(false);
                        }
                        Interlocked.Exchange(ref _heard, DateTime.UtcNow.Ticks);
                        using (var session = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
                        {
                            var hear = Hear(ws, session.Token);
                            var say = Say(ws, session.Token);
                            await Task.WhenAny(hear, say).ConfigureAwait(false);
                            if (State == LinkState.Open) failures = 0;
                            session.Cancel();
                            try { await Task.WhenAll(hear, say).ConfigureAwait(false); } catch (Exception) { }
                        }
                        Judge(ws.CloseStatus.HasValue ? (int)ws.CloseStatus.Value : 0);
                    }
                    catch (Exception e) { if (State != LinkState.Closed) _problem = "Нет связи с сервером" + (failures > 2 ? ": " + Short(e) : ""); }
                    try { ws.Abort(); } catch (Exception) { }
                }
                if (State == LinkState.Closed || State == LinkState.Refused) break;
                if (State == LinkState.Open) _in.Enqueue(new Packet(PacketKind.Lost));
                _state = (int)LinkState.Lost;
                while (_out.TryDequeue(out _)) { }
                try { await Task.Delay(Math.Min(5000, 400 << Math.Min(4, failures++)), _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
        }

        static string Short(Exception e) { while (e.InnerException != null) e = e.InnerException; return e.Message.Length > 90 ? e.Message.Substring(0, 90) : e.Message; }

        /// <summary>Сервер закрыл разговор сам и сказал почему.</summary>
        void Judge(int code)
        {
            switch (code)
            {
                // Комната хозяина забыта: заводится новая.
                case 4004 when _host: _id = _key = null; return;
                case 4004: Refuse("Такой игры нет. Проверь ID"); return;
                case 4003: _id = _key = null; return;
                case 4001: Refuse("Версии игры разные: обновите её оба"); return;
                case 4005: Refuse("В этом мире уже нет мест"); return;
                case 4000: Refuse("Этот мир открыт на другом телефоне"); return;
            }
        }
        void Refuse(string why) { _problem = why; _state = (int)LinkState.Refused; }

        async Task Hear(ClientWebSocket ws, CancellationToken stop)
        {
            var buffer = new byte[16384];
            using (var whole = new MemoryStream())
                while (ws.State == WebSocketState.Open)
                {
                    whole.SetLength(0);
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), stop).ConfigureAwait(false);
                        if (r.MessageType == WebSocketMessageType.Close) return;
                        whole.Write(buffer, 0, r.Count);
                        if (whole.Length > MaxMessage) return;
                    } while (!r.EndOfMessage);
                    Interlocked.Exchange(ref _heard, DateTime.UtcNow.Ticks);
                    if (r.MessageType == WebSocketMessageType.Binary) { if (whole.Length > 0) _in.Enqueue(new Packet(PacketKind.Data, _host ? whole.GetBuffer()[0] : 0, false, whole.ToArray())); }
                    else Service(Encoding.UTF8.GetString(whole.GetBuffer(), 0, (int)whole.Length));
                }
        }

        void Service(string text)
        {
            if (text == "pong") return;
            JsonNode n;
            try { n = new JsonNode(Json.Parse(text)); } catch (FormatException) { return; }
            switch (n["t"].Str)
            {
                case "hello":
                    if (n["id"].Exists) { _id = n["id"].Str; _key = n["key"].Str; }
                    _number = n["n"].Int;
                    _problem = null;
                    if (State == LinkState.Closed) return;
                    _in.Enqueue(new Packet(PacketKind.Hello, _number, n["host"].Bool));
                    _state = (int)LinkState.Open;
                    break;
                case "peer": _in.Enqueue(new Packet(PacketKind.Peer, n["n"].Int)); break;
                case "left": _in.Enqueue(new Packet(PacketKind.Left, n["n"].Int)); break;
                case "host": _in.Enqueue(new Packet(PacketKind.Host, 0, n["on"].Bool)); break;
            }
        }

        async Task Say(ClientWebSocket ws, CancellationToken stop)
        {
            var ping = new ArraySegment<byte>(Encoding.ASCII.GetBytes("ping"));
            var beat = DateTime.UtcNow;
            while (ws.State == WebSocketState.Open)
            {
                await _wake.WaitAsync(1000, stop).ConfigureAwait(false);
                while (_out.TryDequeue(out var m)) await ws.SendAsync(new ArraySegment<byte>(m), WebSocketMessageType.Binary, true, stop).ConfigureAwait(false);
                if (State == LinkState.Closed) { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", stop).ConfigureAwait(false); return; }
                var now = DateTime.UtcNow;
                if ((now - beat).TotalSeconds > 6) { beat = now; await ws.SendAsync(ping, WebSocketMessageType.Text, true, stop).ConfigureAwait(false); }
                // Сеть могла пропасть молча: сервер отвечает на каждый удар пульса.
                if (now.Ticks - Interlocked.Read(ref _heard) > TimeSpan.TicksPerSecond * 20) return;
            }
        }
    }
}
