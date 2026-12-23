using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using Kotd.Core;
class Program
{
 static void Check(bool ok, string label) { if(!ok) throw new Exception(label); }
 static async Task Main()
 {
  long time=0;
  var q = new LiveVoiceQueue<int>(3,240,()=>time);
  for(int i=0;i<6;i++) q.Enqueue(i);
  for(int i=3;i<6;i++) Check(q.TryDequeue(out var v)&&v==i,"Bound preserves latest FIFO");
  Check(!q.TryDequeue(out _),"Bound empties");
  q.Enqueue(1);time+=Stopwatch.Frequency*240/1000;Check(!q.TryDequeue(out _),"Expired voice");
  q.Enqueue(2);q.Clear();Check(!q.TryDequeue(out _),"Clear");
  Console.WriteLine("PASS queue cap, FIFO, expiry, clear");
  await CheckRoom(true);
  await CheckRoom(false);
 }
 static async Task CheckRoom(bool host)
 {
  using var listener = new HttpListener();
  int port=host?18387:18388;
  listener.Prefixes.Add($"http://127.0.0.1:{port}/");listener.Start();
  using var link = host?RoomLink.Host($"ws://127.0.0.1:{port}","test"):RoomLink.Join($"ws://127.0.0.1:{port}","test","12345678");
  var ctx=await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(5));
  var ws=(await ctx.AcceptWebSocketAsync(null)).WebSocket;
  await ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("{\"t\":\"hello\",\"n\":1,\"host\":true}")),WebSocketMessageType.Text,true,CancellationToken.None);
  for(int i=0;i<100&&!link.Open;i++) await Task.Delay(5);
  Check(link.Open,"Hello");
  // Same worker relay prefixes in either direction.
  byte[] In(int kind,int i)=>host?new byte[]{1,(byte)kind,(byte)i}:new byte[]{(byte)kind,(byte)i};
  for(int i=0;i<30;i++) await ws.SendAsync(new ArraySegment<byte>(In(Msg.Voice,i)),WebSocketMessageType.Binary,true,CancellationToken.None);
  foreach(int i in new[]{1,2,3}) await ws.SendAsync(new ArraySegment<byte>(In(Msg.World,i)),WebSocketMessageType.Binary,true,CancellationToken.None);
  // Give listener time to drain actual websocket packets.
  await Task.Delay(100);
  var got=new List<Packet>();
  while(link.TryTake(out var p)) got.Add(p);
  Check(got.Count>=4,"received gameplay");
  Check(got[0].Kind==PacketKind.Hello,"hello before data");
  int off=host?1:0;
  for(int i=1;i<=3;i++) Check(got[i].Data[off]==Msg.World && got[i].Data[off+1]==i,"Reliable FIFO prioritized");
  Check(got.Count<=16,"Max 12 voice packets");
  var voice=got.Skip(4).ToArray();
  Check(voice.All(p=>p.Data[off]==Msg.Voice),"Voice only in media queue");
  Check(voice.Length>0&&voice.Last().Data[off+1]==29,"Freshest retained");
  Console.WriteLine($"PASS {(host?"host":"guest")} websocket receive: {voice.Length} voice of 30, all 3 reliable prioritized");
  // Same actual public send path; verify exact wire bytes for game and voice.
  byte[] game=host?new byte[]{0,Msg.World,42}:new byte[]{Msg.Deeds,42};
  byte[] media=host?new byte[]{1,Msg.Voice,43}:new byte[]{Msg.Voice,43};
  link.Send(game);link.Send(media);
  byte[] buf=new byte[256];var sent=new List<byte[]>();
  using var cancel=new CancellationTokenSource(3000);
  while(sent.Count<2)
  {
   var r=await ws.ReceiveAsync(new ArraySegment<byte>(buf),cancel.Token);
   if(r.MessageType==WebSocketMessageType.Binary) sent.Add(buf.Take(r.Count).ToArray());
  }
  Check(sent[0].SequenceEqual(game)&&sent[1].SequenceEqual(media),"Outgoing exact bytes and game first");
  Console.WriteLine($"PASS {(host?"host":"guest")} outgoing actual Send preserves wire bytes");
  ws.Abort();
 }
}
