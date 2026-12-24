using Kotd.Core;
using NUnit.Framework;
namespace Kotd.Tests
{
    public class WallSnapMoveTests
    {
        static Building Wall(int id, Vec2 at) => new Building(id, BuildingDef.Get(BuildingType.Palisade), at,0,0);

        [Test] public void MovingAnIsolatedWallNeverSnapsToItsVacatedPosition()
        {
            var b=Wall(1,new Vec2(0,0));
            var aim=new Vec2(2.5f,0);
            var ordinary=aim;
            // Control: this is exactly what the old moving preview did, and wrongly chose x=3.
            Assert.IsTrue(PlacementRules.SnapWall(b.Def,ref ordinary,0,new[]{b}));
            Assert.That(ordinary.X,Is.EqualTo(3f).Within(.001));
            Assert.IsFalse(PlacementRules.SnapWall(b.Def,ref aim,0,new[]{b},ignore:b));
            Assert.That(aim.X,Is.EqualTo(2.5f).Within(.001));
        }

        [Test] public void ExistingNeighbourStillSnapsWhenMoving()
        {
            var b=Wall(1,new Vec2(0,0));var neighbour=Wall(2,new Vec2(6,0));
            var aim=new Vec2(3.4f,0);
            Assert.IsTrue(PlacementRules.SnapWall(b.Def,ref aim,0,new[]{b,neighbour},ignore:b));
            Assert.That(aim.X,Is.EqualTo(3f).Within(.001));
        }
    }
}
