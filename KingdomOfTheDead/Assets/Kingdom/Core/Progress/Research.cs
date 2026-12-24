using System;
namespace Kotd.Core
{
    /// <summary>Stable blueprint bits saved with the world. Each belongs to one physical artifact on the island.</summary>
    public sealed class ResearchDef
    {
        public readonly int Bit;
        public readonly string SiteId, PropId, Title, Unlock;
        public readonly BuildingType Building;
        public readonly int Level;
        public readonly ItemStack Reward;
        ResearchDef(int bit,string site,string title,string unlock,BuildingType building,int level,ItemId reward,int count)
        { Bit=bit;SiteId=site;PropId="KD-BP-"+site.Substring(5);Title=title;Unlock=unlock;Building=building;Level=level;Reward=new ItemStack(reward,count); }
        public static readonly ResearchDef[] All=
        {
            new ResearchDef(0,"KD-E-NW","Чертёж дозорного","Сигнальный пост: дальность башен",BuildingType.SignalPost,1,ItemId.Iron,1),
            new ResearchDef(1,"KD-E-W","Записки лесорубов","Лесной двор: больше древесины при рубке",BuildingType.LumberCamp,1,ItemId.Wood,8),
            new ResearchDef(2,"KD-E-E","Книга земледельца","Ферма уровня 4: больший урожай",BuildingType.Farm,4,ItemId.Food,6),
            new ResearchDef(3,"KD-E-S","Травник лекаря","Лазарет: изготовление повязок",BuildingType.HealingTent,1,ItemId.Cloth,3),
            new ResearchDef(4,"KD-E-SW","Торговая книга","Амбар уровня 4: 100 ячеек",BuildingType.Storage,4,ItemId.Gold,4),
            new ResearchDef(5,"KD-E-SE","Промысловый чертёж","Рыбный двор: продовольствие",BuildingType.FishRack,1,ItemId.Water,3),
            new ResearchDef(6,"KD-E-GR","Каменная руна","Оберег: защищает сердце ночью",BuildingType.WardStone,1,ItemId.Crystal,2),
            new ResearchDef(7,"KD-E-BU","Чертёж кузнеца","Кузница: изготовление железных инструментов",BuildingType.ForgeWorkshop,1,ItemId.Iron,3),
            new ResearchDef(8,"KD-E-AL","Печать королевства","Сердце уровня 4: городская ступень",BuildingType.Heart,4,ItemId.Crystal,1)
        };
        public const int AllMask=(1<<9)-1;
        public static ResearchDef ForProp(string id) { foreach(var x in All) if(x.PropId==id)return x;return null; }
        public static ResearchDef ForSite(string id) { foreach(var x in All) if(x.SiteId==id)return x;return null; }
        public static ResearchDef ForBuilding(BuildingType type,int level) { foreach(var x in All) if(x.Building==type && x.Level==level)return x;return null; }
        public static bool ReservedStorage(BuildingType t) => t==BuildingType.HealingTent || t==BuildingType.ForgeWorkshop || t==BuildingType.WardStone || t==BuildingType.Campfire || t==BuildingType.Market || t==BuildingType.Treasury;
    }

    /// <summary>Статус только известной игроку точки; не меняет туман, лут или состояние логова.</summary>
    public enum SiteMark { Hidden, Unfinished, Hostile, Complete }

    public sealed partial class GameSession
    {
        public SiteMark MarkSite(MapPoint site)
        {
            if (!Explored.IsSeen(site.Position)) return SiteMark.Hidden;
            var lair = Lairs.Get(site.Id);
            if (lair != null && !lair.Cleared) return SiteMark.Hostile;
            var research = ResearchDef.ForSite(site.Id);
            if (research != null) return HasResearch(research) ? SiteMark.Complete : SiteMark.Unfinished;
            return lair != null && lair.Cleared ? SiteMark.Complete : SiteMark.Unfinished;
        }

        public string KnownSiteSummary(MapPoint site)
        {
            if (MarkSite(site) == SiteMark.Hidden) return "";
            var lair = Lairs.Get(site.Id);
            string danger = lair == null ? "Угрозы не отмечены" : lair.Cleared ? "Очищено" : "Там мертвецы";
            var research = ResearchDef.ForSite(site.Id);
            string goal = research == null ? "Осмотр местности и припасы" :
                (HasResearch(research) ? "Изучено: " : "Чертёж: ") + research.Unlock;
            return $"{site.Name} ({Vec2.Distance(Hero.Position,site.Position):0} м) · {danger} · {goal}\n{site.Description}";
        }

        public int ResearchMask { get; private set; }
        public int ResearchCount { get { int n=0;foreach(var r in ResearchDef.All)if(HasResearch(r))n++;return n; } }
        public bool HasResearch(ResearchDef r) => r!=null && (ResearchMask&(1<<r.Bit))!=0;
        public bool ResearchTaken(string id) => HasResearch(ResearchDef.ForProp(id));
        public string ResearchProblem(BuildingType type,int level=1)
        {
            var r=ResearchDef.ForBuilding(type,level);
            if(r==null || HasResearch(r) || Config.Endless)return null;
            string where=r.SiteId;
            if(Folk.Map!=null)foreach(var site in Folk.Map.ExplorationSites)if(site.Id==r.SiteId){where=site.Name;break;}
            return "Найди чертёж: "+where;
        }
        public void RestoreResearch(int mask)
        {
            int next=mask&ResearchDef.AllMask, changed=ResearchMask^next;
            ResearchMask=next;
            foreach(var r in ResearchDef.All) if((changed&(1<<r.Bit))!=0) OnPropChanged(r.PropId);
        }
        public bool StudyResearch(string propId,out string problem)
        {
            if(!Hero.Alive){problem="Герой не может изучать чертёж";return false;}
            if(!CanStudy(propId,Hero.Position,Hero.Elevation,out var r,out problem))return false;
            if(Owner!=null){Owner.Study(propId);return true;}
            return GrantResearch(r);
        }
        internal bool StudyFor(string propId,Vec2 at,float elevation,out string problem)
        {
            if(!CanStudy(propId,at,elevation,out var r,out problem))return false;
            return GrantResearch(r);
        }
        bool CanStudy(string id,Vec2 at,float elevation,out ResearchDef r,out string problem)
        {
            r=ResearchDef.ForProp(id);
            if(r==null){problem="Неизвестный чертёж";return false;}
            if(HasResearch(r)){problem="Этот чертёж уже изучен";return false;}
            var map=Folk.Map;
            PropPlacement prop=map?.Props.Find(p=>p.Id==id);
            if(prop==null || Vec2.Distance(at,prop.Position)>2.35f || MathF.Abs(elevation-prop.Elevation)>1.9f)
            {problem="Подойди к чертежу";return false;}
            problem=null;return true;
        }
        bool GrantResearch(ResearchDef r)
        {
            if(HasResearch(r))return false;
            RestoreResearch(ResearchMask | (1<<r.Bit));
            if(!r.Reward.IsEmpty)Gain(r.Reward);
            Tell("Открыто: "+r.Unlock);
            return true;
        }

        public bool NearFishingWater(Vec2 p)
        {
            var map=Folk.Map;
            if(map==null)return false;
            foreach(var water in map.WaterAccess) if(Vec2.SqrDistance(water.Position,p)<=120f*120f)return true;
            return false;
        }

        internal bool HasOperatingNear(BuildingType type,Vec2 at,float radius)
        {
            float sq=radius*radius;
            foreach(var b in Buildings)if(b.IsAlive && b.Def.Type==type && Vec2.SqrDistance(at,b.Position)<=sq)return true;
            return false;
        }

        /// <summary>Самый высокий уровень такой постройки поблизости. 0 — её нет.</summary>
        internal int BestNear(BuildingType type,Vec2 at,float radius)
        {
            int best=0;
            foreach(var b in Buildings)if(b.IsAlive && b.Def.Type==type && b.Level>best && Vec2.SqrDistance(at,b.Position)<=radius*radius)best=b.Level;
            return best;
        }

        public string WorkshopHint(Building b)
        {
            if(b==null)return "";
            switch(b.Def.Type)
            {
                case BuildingType.HealingTent:return "Положи ткань и воду: 2 ткани + вода → 2 повязки за 35 секунд днём.";
                case BuildingType.ForgeWorkshop:return "Дерево и железо → топор или кирка днём. Забирай готовые инструменты.";
                case BuildingType.Campfire:return "Сырое мясо → еда. Огонь горит, пока есть дрова.";
                case BuildingType.FishTrap:return "Рыба ловится сама весь день. Забирай еду или поставь фермера.";
                case BuildingType.FishRack:return "Днём здесь сушат рыбу: +1 еда за 50 секунд, пока есть место.";
                case BuildingType.WardStone:return b.WardDay==Cycle.Day && Cycle.IsNight ? "Оберег действует: сердце защищено." : "Положи кристалл. Ночью он защитит сердце поблизости.";
                default:return "Коснись стопки, чтобы переложить её.";
            }
        }

        static readonly Cost HealingInputs=Cost.Of(ItemId.Cloth,2,ItemId.Water,1), ForgeAxeInputs=Cost.Of(ItemId.Wood,3,ItemId.Iron,1), ForgePickInputs=Cost.Of(ItemId.Wood,3,ItemId.Iron,2);
        void WorkshopTick(float dt)
        {
            foreach(var b in Buildings)
            {
                if(!b.IsAlive || b.Storage==null)continue;
                if(b.Def.Type==BuildingType.WardStone)
                {
                    if(Cycle.Phase==DayPhase.Night && b.WardDay!=Cycle.Day && Heart!=null &&
                       Vec2.Distance(b.Position,Heart.Position)<=14f && !WardActive(Heart.Position) && b.Storage.Remove(ItemId.Crystal,1))
                    { b.WardDay=Cycle.Day;Tell("Оберег защищает сердце этой ночью"); }
                    continue;
                }
                if(Cycle.Phase!=DayPhase.Day)continue;
                Cost input;ItemStack output;float seconds;
                switch(b.Def.Type)
                {
                    case BuildingType.FishRack:
                        if(!NearFishingWater(b.Position) || b.Storage.Count(ItemId.Food)>=20)continue;
                        input=Cost.Free;output=new ItemStack(ItemId.Food,1);seconds=50;break;
                    case BuildingType.FishTrap:
                        if(b.Storage.Count(ItemId.Food)>=CatchMax || !AtShore(b.Position))continue;
                        input=Cost.Free;output=new ItemStack(ItemId.Food,1);seconds=CatchTime;break;
                    case BuildingType.HealingTent:
                        input=HealingInputs;output=new ItemStack(ItemId.Bandage,2);seconds=35;
                        if(b.Storage.Count(ItemId.Bandage)>=8)continue;break;
                    case BuildingType.ForgeWorkshop:
                        // Produce one of each before repeating. Never consume resources producing unwanted duplicates.
                        bool axe=b.Storage.Count(ItemId.Axe)==0, pick=b.Storage.Count(ItemId.Pickaxe)==0;
                        if(!axe && !pick)continue;
                        bool makeAxe=axe && (!pick || b.WorkCycles%2==0);
                        output=new ItemStack(makeAxe?ItemId.Axe:ItemId.Pickaxe,1);
                        input=makeAxe?ForgeAxeInputs:ForgePickInputs;seconds=60;break;
                    default:continue;
                }
                bool enough=true;
                foreach(var p in input.Parts)if(b.Storage.Count(p.Item)<p.Count){enough=false;break;}
                if(!enough)continue;
                if(b.Storage.SpaceFor(output.Item)<output.Count)continue;
                b.WorkProgress+=dt*Levels.Pace(b.Level);
                if(b.WorkProgress<seconds)continue;
                foreach(var p in input.Parts)b.Storage.Remove(p.Item,p.Count);
                b.Storage.Add(output.Item,output.Count);b.WorkProgress=0;b.WorkCycles++;
            }
        }
        bool WardActive(Vec2 center)
        {
            if(!Cycle.IsNight)return false;
            foreach(var b in Buildings)if(b.IsAlive && b.Def.Type==BuildingType.WardStone && b.WardDay==Cycle.Day && Vec2.Distance(b.Position,center)<=14f)return true;
            return false;
        }
    }
}
