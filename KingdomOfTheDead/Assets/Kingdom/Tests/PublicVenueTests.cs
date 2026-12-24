using System;
using System.Linq;
using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;
namespace Kotd.Tests {
    public sealed class PublicVenueTests {
        static Town MakeTown(string side,float yaw) {
            var c=new Vec2(1321f,-422f);return new Town(side,c,19.3f,c+Vec2.FromYaw(yaw)*Town.Apothem,side=="Gold");
        }
        [Test] public void OnlyTwoPublicBuildingsHaveNewInteriorAndTheTwoLaneGateOpensAtAnyTownAngle() {
            foreach(var side in new[]{"North","Gold"}) foreach(var a in new[]{0f,37f,89f,180f,-53f}) {
                var t=MakeTown(side,a);var p=t.Pieces.Single(x=>PublicVenueLayout.IsPublic(x.Id));bool n=side=="North";
                var h=t.Pieces.Where(x=>x.Model=="House_A"||x.Model=="House_B").ToArray();
                Assert.AreEqual(10,h.Length);Assert.IsTrue(h.All(x=>x.Id==null&&x.Solid.Length==1));
                Assert.AreEqual(1,t.Pieces.Single(x=>x.Model==(n?"Trade":"Works")).Solid.Length);
                Vec2 W(float x,float z)=>PublicVenueLayout.LocalToWorld(p.At,p.Yaw,x,z);
                var ctr=n?-.7582f:0f;var nose=n?-3.1402f:-1.3119f;
                for(int i=0;i<=34;i++){
                    float z=nose-1.9f+.12f*i;
                    foreach(float lane in new[]{-.355f,0f,.355f})
                        Assert.IsFalse(t.Solid(W(ctr+lane,z),.33f),$"{side}/{a} lane {lane} z {z}");
                }
                Assert.IsTrue(t.Solid(W(n?2.3f:2.4f,nose+.15f),.20f),"front not erased");
                Assert.IsTrue(t.Solid(W(n?-3.95f:-4.53f,1f),.20f),"side not erased");
                Assert.IsTrue(t.Solid(W(n?0f:-.2f,n?3.26f:3.51f),.2f),"back not erased");
                Assert.IsTrue(t.Solid(W(n?-.75f:.63f,n?2.56f:2.67f),.20f),"desk solid");
            }
        }
        [Test] public void DeskReallyReachableOnFootAndReadsOnlyAuthoritativeState() {
            foreach(var side in new[]{"North","Gold"}) {
                var t=MakeTown(side,27f);var p=t.Pieces.Single(x=>PublicVenueLayout.IsPublic(x.Id));
                var defs=RealmDef.All;var r=new Realm(0,defs.Single(x=>x.Key==side),t);
                var l=new DistrictLedger(new CityLivingLayout(new[]{t}));var d=l.Desks.Single(x=>x.Type==DistrictLedger.Kind.Guild||x.Type==DistrictLedger.Kind.Factor);
                var seat=d.Spot.Approach;float yaw=(d.FacingPoint-seat).Yaw;
                Assert.IsFalse(t.Solid(seat,.38f));Assert.IsTrue(l.Find(t,seat,t.Elevation+.07f,yaw,(v,y)=>true,out var result));
                Assert.AreEqual(d.Spot.Id,result.Spot.Id);Assert.IsFalse(l.Find(t,seat,t.Elevation,yaw,(v,y)=>false,out _));
                Assert.IsFalse(l.Find(t,seat,t.Elevation+1.8f,yaw,null,out _));Assert.IsFalse(l.Find(t,seat,t.Elevation,yaw+180f,null,out _));
                var before=r.Stock.OrderBy(k=>k.Key).ToArray();float coin=r.Coins;string pending=DistrictLedger.Read(d,r,true);
                StringAssert.Contains("Ведомость ещё не получена",pending);string local=DistrictLedger.Read(d,r,false);
                StringAssert.Contains("Цена партии",local);Assert.IsFalse(local.Contains("Ведомость ещё не получена"));
                Assert.AreEqual(before,r.Stock.OrderBy(k=>k.Key).ToArray());Assert.AreEqual(coin,r.Coins);
                // Search in real Town.Solid, including neighbouring district obstacles, not only this room's meshes.
                Vec2 C(float x,float z)=>PublicVenueLayout.LocalToWorld(p.At,p.Yaw,x,z);
                var start=C(side=="North"?-.7582f:0f,-5f);const float step=.20f;
                var seen=new HashSet<(int,int)>();var todo=new Queue<(int,int)>();todo.Enqueue((0,0));bool found=false;
                while(todo.Count>0 && !found) {var v=todo.Dequeue();if(!seen.Add(v)||Math.Abs(v.Item1)>42||Math.Abs(v.Item2)>44)continue;
                    var at=start+new Vec2(v.Item1*step,v.Item2*step);if(t.Solid(at,.33f))continue;
                    if(Vec2.Distance(at,seat)<.21f) {found=true;break;}
                    todo.Enqueue((v.Item1+1,v.Item2));todo.Enqueue((v.Item1-1,v.Item2));todo.Enqueue((v.Item1,v.Item2+1));todo.Enqueue((v.Item1,v.Item2-1));}
                Assert.IsTrue(found,side+" physical route");
            }
        }
    }
}
