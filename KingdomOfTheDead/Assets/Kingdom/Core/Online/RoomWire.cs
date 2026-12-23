using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Kotd.Core
{
    /// <summary>Одно соединение с сервером комнат.</summary>
    abstract class RoomWire : IDisposable
    {
        public const int MaxMessage = 1 << 20;
        /// <summary>Чем сервер закончил разговор. 0 — просто оборвалось.</summary>
        public int CloseCode { get; protected set; }
        public abstract Task Connect(Uri address, CancellationToken stop);
        /// <summary>Следующее сообщение. data = null — разговор окончен.</summary>
        public abstract Task<(byte[] data, bool text)> Read(CancellationToken stop);
        /// <summary>Отправляет всё сразу, одной посылкой: у каждой посылки в сети около 80 лишних байт.</summary>
        public abstract Task Write(List<byte[]> messages, bool ping, CancellationToken stop);
        public abstract Task Close(CancellationToken stop);
        public abstract void Dispose();
        protected static readonly byte[] Ping = Encoding.ASCII.GetBytes("ping");
    }

    /// <summary>
    /// WebSocket на своём сокете. Готовый не даёт двух вещей, без которых голос на слабой сети рвётся: отправлять мелкие посылки сразу,
    /// не дожидаясь ответа на прошлые, и держать в телефоне короткую очередь, чтобы старое не копилось перед новым.
    /// </summary>
    sealed class FastWire : RoomWire
    {
        const int Queue = 12 * 1024;
        readonly byte[] _in = new byte[8192], _head = new byte[14];
        int _at, _end;
        Socket _socket;
        Stream _s;
        readonly MemoryStream _out = new MemoryStream();
        readonly ConcurrentQueue<byte[]> _pongs = new ConcurrentQueue<byte[]>();
        readonly Random _mask = new Random();

        public override async Task Connect(Uri address, CancellationToken stop)
        {
            bool tls = address.Scheme == "wss";
            var all = await Dns.GetHostAddressesAsync(address.DnsSafeHost).ConfigureAwait(false);
            Exception last = null;
            foreach (var ip in all)
            {
                stop.ThrowIfCancellationRequested();
                var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, SendBufferSize = Queue };
                try
                {
                    var go = s.ConnectAsync(new IPEndPoint(ip, address.Port));
                    if (await Task.WhenAny(go, Task.Delay(4000, stop)).ConfigureAwait(false) != go)
                    {
                        _ = go.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                        throw new TimeoutException("сервер не ответил");
                    }
                    await go.ConfigureAwait(false);
                    _socket = s;
                    break;
                }
                catch (Exception e) { last = e; s.Dispose(); }
            }
            if (_socket == null) throw last ?? new IOException("адрес сервера не найден");
            using (stop.Register(Dispose))
            {
                Stream plain = new NetworkStream(_socket, true);
                if (tls)
                {
                    var secure = new SslStream(plain, false);
                    _s = secure;
                    await secure.AuthenticateAsClientAsync(address.DnsSafeHost, null, SslProtocols.Tls12, false).ConfigureAwait(false);
                }
                else _s = plain;
                await Shake(address).ConfigureAwait(false);
            }
            stop.ThrowIfCancellationRequested();
        }

        async Task Shake(Uri address)
        {
            var nonce = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
            string key = Convert.ToBase64String(nonce);
            var ask = Encoding.ASCII.GetBytes($"GET {address.PathAndQuery} HTTP/1.1\r\nHost: {address.Authority}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\n\r\n");
            await _s.WriteAsync(ask, 0, ask.Length).ConfigureAwait(false);
            await _s.FlushAsync().ConfigureAwait(false);
            var text = new StringBuilder();
            var one = new byte[1];
            while (text.Length < 4 || text[text.Length - 1] != '\n' || text[text.Length - 2] != '\r' || text[text.Length - 3] != '\n')
            {
                if (text.Length > 16000) throw new IOException("ответ сервера не разобрать");
                await Exactly(one, 0, 1).ConfigureAwait(false);
                text.Append((char)one[0]);
            }
            var lines = text.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            var status = lines[0].Split(' ');
            if (status.Length < 2 || status[1] != "101") throw new IOException("сервер ответил " + (status.Length > 1 ? status[1] : "непонятно"));
            string want;
            using (var sha = SHA1.Create()) want = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            foreach (var line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon > 0 && line.Substring(0, colon).Trim().Equals("Sec-WebSocket-Accept", StringComparison.OrdinalIgnoreCase) && line.Substring(colon + 1).Trim() == want) return;
            }
            throw new IOException("ответил не сервер игры");
        }

        async Task Exactly(byte[] to, int at, int count)
        {
            while (count > 0)
            {
                int have = Math.Min(count, _end - _at);
                if (have > 0) { Buffer.BlockCopy(_in, _at, to, at, have); _at += have; at += have; count -= have; continue; }
                if (count >= _in.Length)
                {
                    int got = await _s.ReadAsync(to, at, count).ConfigureAwait(false);
                    if (got <= 0) throw new EndOfStreamException();
                    at += got; count -= got;
                    continue;
                }
                _at = 0; _end = 0;
                int n = await _s.ReadAsync(_in, 0, _in.Length).ConfigureAwait(false);
                if (n <= 0) throw new EndOfStreamException();
                _end = n;
            }
        }

        public override async Task<(byte[] data, bool text)> Read(CancellationToken stop)
        {
            MemoryStream parts = null;
            bool text = false;
            while (true)
            {
                try { await Exactly(_head, 0, 2).ConfigureAwait(false); }
                catch (EndOfStreamException) { return (null, false); }
                bool fin = (_head[0] & 0x80) != 0, masked = (_head[1] & 0x80) != 0;
                int op = _head[0] & 15;
                long size = _head[1] & 127;
                if (size == 126) { await Exactly(_head, 2, 2).ConfigureAwait(false); size = _head[2] << 8 | _head[3]; }
                else if (size == 127) { await Exactly(_head, 2, 8).ConfigureAwait(false); size = 0; for (int i = 2; i < 10; i++) size = size << 8 | _head[i]; }
                if (size < 0 || size + (parts?.Length ?? 0) > MaxMessage || masked) throw new IOException("сообщение сервера повреждено");
                var body = new byte[size];
                await Exactly(body, 0, (int)size).ConfigureAwait(false);
                if (op == 8) { CloseCode = size >= 2 ? body[0] << 8 | body[1] : 0; return (null, false); }
                if (op == 9) { _pongs.Enqueue(body); continue; }
                if (op == 10) continue;
                if (op != 0) text = op == 1;
                if (fin && parts == null) return (body, text);
                parts = parts ?? new MemoryStream();
                parts.Write(body, 0, body.Length);
                if (fin) return (parts.ToArray(), text);
            }
        }

        void Put(int op, byte[] body)
        {
            int n = body.Length;
            _out.WriteByte((byte)(0x80 | op));
            if (n < 126) _out.WriteByte((byte)(0x80 | n));
            else if (n < 65536) { _out.WriteByte(0x80 | 126); _out.WriteByte((byte)(n >> 8)); _out.WriteByte((byte)n); }
            else { _out.WriteByte(0x80 | 127); for (int i = 7; i >= 0; i--) _out.WriteByte((byte)((long)n >> (8 * i))); }
            uint mask = (uint)_mask.Next();
            for (int i = 0; i < 4; i++) _out.WriteByte((byte)(mask >> (8 * i)));
            for (int i = 0; i < n; i++) _out.WriteByte((byte)(body[i] ^ (byte)(mask >> (8 * (i & 3)))));
        }

        async Task Push(CancellationToken stop)
        {
            if (_out.Length == 0) return;
            await _s.WriteAsync(_out.GetBuffer(), 0, (int)_out.Length, stop).ConfigureAwait(false);
            await _s.FlushAsync(stop).ConfigureAwait(false);
            _out.SetLength(0);
        }

        public override Task Write(List<byte[]> messages, bool ping, CancellationToken stop)
        {
            while (_pongs.TryDequeue(out var p)) Put(10, p);
            foreach (var m in messages) Put(2, m);
            if (ping) Put(1, Ping);
            return Push(stop);
        }

        public override Task Close(CancellationToken stop) { Put(8, new byte[] { 1000 >> 8, 1000 & 255 }); return Push(stop); }
        public override void Dispose() { try { _s?.Dispose(); } catch (Exception) { } try { _socket?.Dispose(); } catch (Exception) { } }
    }

    /// <summary>Готовый WebSocket платформы: запасной путь, если свой сокет на этом телефоне не соединился.</summary>
    sealed class PlainWire : RoomWire
    {
        readonly ClientWebSocket _ws = new ClientWebSocket();
        readonly byte[] _buffer = new byte[16384];

        public override Task Connect(Uri address, CancellationToken stop) { _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15); return _ws.ConnectAsync(address, stop); }

        public override async Task<(byte[] data, bool text)> Read(CancellationToken stop)
        {
            using (var whole = new MemoryStream())
                while (true)
                {
                    var r = await _ws.ReceiveAsync(new ArraySegment<byte>(_buffer), stop).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) { CloseCode = _ws.CloseStatus.HasValue ? (int)_ws.CloseStatus.Value : 0; return (null, false); }
                    whole.Write(_buffer, 0, r.Count);
                    if (whole.Length > MaxMessage) throw new IOException("сообщение сервера повреждено");
                    if (r.EndOfMessage) return (whole.ToArray(), r.MessageType == WebSocketMessageType.Text);
                }
        }

        public override async Task Write(List<byte[]> messages, bool ping, CancellationToken stop)
        {
            foreach (var m in messages) await _ws.SendAsync(new ArraySegment<byte>(m), WebSocketMessageType.Binary, true, stop).ConfigureAwait(false);
            if (ping) await _ws.SendAsync(new ArraySegment<byte>(Ping), WebSocketMessageType.Text, true, stop).ConfigureAwait(false);
        }

        public override Task Close(CancellationToken stop) => _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", stop);
        public override void Dispose() { try { _ws.Abort(); _ws.Dispose(); } catch (Exception) { } }
    }
}
