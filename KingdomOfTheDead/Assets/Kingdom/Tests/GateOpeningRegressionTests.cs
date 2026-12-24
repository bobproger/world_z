using System.Linq;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class GateOpeningRegressionTests
    {
        const float Dt=.05f;
        static Enemy Raise(GameSession s, Vec2 pos, Vec2 target)
        {
            var d=ZombieDef.Get(ZombieType.Ordinary);
            var e=new Enemy { Id=9001,Def=d,Health=d.Health,Position=pos,Elevation=s.Grid.Elevation(pos),
                Yaw=(target-pos).Yaw,Brain=new ZombieBrain(d,9001) };
            s.Enemies.Add(e);return e;
        }
        static GameSession Camp(out Building heart, out Building gate, out Enemy e)
        {
            var s=Game.New(57);
            heart=Game.Heart(s,TestMap.Shared);
            Assert.NotNull(heart);
            var pos=heart.Position+new Vec2(0,5);
            gate=new Building(801,BuildingDef.Get(BuildingType.Gate),pos,heart.Elevation,0);
            s.RestoreBuilding(gate);
            s.Hero.Position=heart.Position+new Vec2(200,0);
            e=Raise(s,pos+new Vec2(0,.8f),heart.Position);
            return s;
        }
        static ZombieSenses Senses(GameSession s, Building gate, Enemy e)
            => new ZombieSenses { Self=e.Position,Yaw=e.Yaw,Hero=s.Hero.Position,HeroAlive=true,
                Heart=s.Heart,PathComplete=false,Barrier=gate }; // deliberately stale plan: closed gate was the obstacle

        [Test] public void CachedOpenGateIsNotAnObstacleAndCanBlockAgainWhenClosed()
        {
            var s=Camp(out var heart,out var gate,out var e);
            s.ToggleDoor(gate);
            Assert.IsFalse(gate.BlocksPath);
            var plan=Senses(s,gate,e);
            var intent=e.Brain.Tick(.25f,plan);
            Assert.AreEqual(TargetKind.Heart,e.Brain.Target,"устаревший маршрут не должен заставлять бить открытые ворота");
            Assert.AreSame(heart,e.Brain.TargetBuilding);
            Assert.IsTrue(intent.Move);
            s.ToggleDoor(gate);
            Assert.IsTrue(gate.BlocksPath);
            intent=e.Brain.Tick(.25f,plan);
            Assert.AreSame(gate,e.Brain.TargetBuilding,"закрытый проход снова настоящая преграда");
        }

        [Test] public void OpenedDuringSwingStopsTheGateStrikeAndMovesOn()
        {
            var s=Camp(out var heart,out var gate,out var e);
            var plan=Senses(s,gate,e);
            var swing=e.Brain.Tick(.25f,plan);
            Assert.That(swing.AttackStarted,Is.GreaterThanOrEqualTo(0));
            Assert.AreSame(gate,e.Brain.TargetBuilding);
            float contact=e.Def.Attacks[swing.AttackStarted].Contact, whole=gate.Health;
            s.ToggleDoor(gate);
            var intent=e.Brain.Tick(contact+.01f,plan);
            if(intent.Contact)s.ResolveEnemyContact(e);
            Assert.AreEqual(whole,gate.Health,"ворота открыли до контакта");
            Assert.AreEqual(TargetKind.Heart,e.Brain.Target);
            Assert.IsFalse(intent.Contact);
            Assert.IsTrue(intent.Move);
        }

        [Test] public void OpeningBetweenIntentAndContactResolutionDoesNotDamageTheOpenGate()
        {
            var s=Camp(out _,out var gate,out var e);
            var plan=Senses(s,gate,e);
            var swing=e.Brain.Tick(.25f,plan);
            Assert.That(swing.AttackStarted,Is.GreaterThanOrEqualTo(0));
            Assert.IsTrue(e.Brain.Tick(e.Def.Attacks[swing.AttackStarted].Contact+.01f,plan).Contact);
            float whole=gate.Health;
            s.ToggleDoor(gate);
            var hit=s.ResolveEnemyContact(e);
            Assert.IsFalse(hit.Landed);
            Assert.AreEqual(whole,gate.Health);
        }

        [Test] public void InHeadlessRingOpeningDuringWindupLeadsThroughGate()
        {
            var g=new HeadlessGame(TestMap.Fresh(),7) {Bot=null};
            var s=g.S;s.Folk.Enter(g.Map);
            var heart=g.Heart(g.Map.Camps[0].Position);
            g.Ring(heart.Position,6.2f,true);
            var gate=s.Buildings.Single(x=>x.Def.Type==BuildingType.Gate);
            foreach (var wall in s.Buildings.Where(x=>x.Def.IsWall && x!=gate))wall.SetLevel(3,true);
            s.Hero.Position=heart.Position+new Vec2(200,0);
            var away=(gate.Position-heart.Position).Normalized;
            var e=Raise(s,gate.Position+away*.85f,heart.Position);
            for(float t=0;t<10f && !(e.Brain.State==ZombieState.Attack&&e.Brain.TargetBuilding==gate);t+=Dt)g.Step(Dt);
            Assert.AreEqual(ZombieState.Attack,e.Brain.State);
            Assert.AreSame(gate,e.Brain.TargetBuilding,"сначала воспринял закрытые ворота как преграду");
            Assert.That(e.Brain.StateTime,Is.LessThan(e.Def.Attacks[e.Brain.AttackIndex].Contact));
            float hp=gate.Health, home=heart.Health;
            s.ToggleDoor(gate);
            for(float t=0;t<20f && heart.Health==home;t+=Dt)g.Step(Dt);
            Assert.AreEqual(hp,gate.Health,"после открытия прекратил ломать свободный вход");
            Assert.That(heart.Health,Is.LessThan(home),"прошёл открытые ворота и возобновил исходную цель");
        }
    }
}
