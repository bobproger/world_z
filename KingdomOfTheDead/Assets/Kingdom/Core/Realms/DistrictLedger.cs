using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Читаем существующие запасы, не добавляем новых складов, товаров, профессий, заданий или сделок.</summary>
    public sealed class DistrictLedger
    {
        public const float Reach = 1.45f, VerticalReach = .78f;
        public enum Kind { Board, Wood, Repair, Bread, Cloth, Water, Guild, Factor }
        public readonly struct Desk
        {
            public readonly CityLivingLayout.Spot Spot;
            public readonly Vec2 FacingPoint;
            public readonly Kind Type;
            internal Desk(CityLivingLayout.Spot spot, Vec2 aim, Kind type) { Spot=spot; FacingPoint=aim; Type=type; }
            public string Title => Type==Kind.Guild ? "Книга мастера" : Type==Kind.Factor ? "Книга мер и цен" : Type==Kind.Water ? "Городской колодец" : Type==Kind.Board ? "Доска ремесленников" : Type==Kind.Wood ? "Лесной двор" :
                Type==Kind.Repair ? "Мастерская колёсника" : Type==Kind.Bread ? "Городская пекарня" : "Красильня";
            public string Verb => Type==Kind.Guild || Type==Kind.Factor ? "Открыть книгу" : Type==Kind.Water ? "Узнать о воде" : Type==Kind.Board ? "Прочесть указатель" : "Посмотреть запасы";
        }
        readonly List<Desk> _desks = new List<Desk>(8);
        public IReadOnlyList<Desk> Desks => _desks;
        public DistrictLedger(CityLivingLayout layout)
        {
            foreach (var s in layout.Spots)
            {
                Kind k;
                switch(s.Action) {
                    case "At_GuildBook": k=Kind.Guild; break;
                    case "At_FactorsBook": k=Kind.Factor; break;
                    case "At_DrawWater": k=Kind.Water; break;
                    case "At_ReadNotice": k=Kind.Board; break;
                    case "At_TimberDispatch": k=Kind.Wood; break;
                    case "At_Repair": k=Kind.Repair; break;
                    case "At_BreadOven": k=Kind.Bread; break;
                    case "At_TradeTextile": k=Kind.Cloth; break;
                    default: continue;
                }
                if(!s.Player) continue;
                string id=s.Id.Substring(0,s.Id.LastIndexOf('/'));
                foreach(var p in s.Town.Pieces)
                    if(p.Id==id) { _desks.Add(new Desk(s,PublicVenueLayout.IsPublic(p.Id)?PublicVenueLayout.Aim(p):p.At,k)); break; }
            }
        }

        /// <summary>Фронтальная точка, не фасад, проверяется на видимость. Другие действия HUD имеют приоритет.</summary>
        public bool Find(Town town, Vec2 p, float height, float yaw, Func<Vec2,float,bool> sight, out Desk desk)
        {
            desk=default;
            if(town==null || !Finite(height) || !Finite(yaw) || !Finite(p.X) || !Finite(p.Z) ||
               MathF.Abs(height-town.Elevation)>VerticalReach) return false;
            float best=float.MaxValue; bool found=false;
            foreach(var d in _desks)
            {
                if(!SameTown(d.Spot.Town,town))continue;
                Vec2 from=p-d.Spot.Approach;
                if(from.SqrLength>Reach*Reach)continue;
                Vec2 side=(d.Spot.Approach-d.FacingPoint).Normalized;
                if(Vec2.Dot(from,side)<-.40f)continue; // нельзя читать сквозь табличку сзади
                float turn=MathF.Abs(Angles.Delta(yaw,(d.FacingPoint-p).Yaw));
                if(turn>78f)continue;
                if(sight!=null && !sight(d.Spot.Approach,town.Elevation+.67f))continue; // Hero.Sees добавляет 35см
                float score=from.Length+turn*.008f;
                if(score>=best)continue;
                desk=d;best=score;found=true;
            }
            return found;
        }
        // Session deserialization or headless tooling can construct a second Town object for the identical map.
        // Match a town identity and its physical layout, never a reference or an index alone.
        static bool SameTown(Town a,Town b) => a!=null && b!=null && a.Key==b.Key &&
            Vec2.SqrDistance(a.Center,b.Center)<.0001f && MathF.Abs(Angles.Delta(a.GateYaw,b.GateYaw))<.01f &&
            MathF.Abs(a.Elevation-b.Elevation)<.01f;
        static bool Finite(float a)=>!float.IsNaN(a)&&!float.IsInfinity(a);

        static string Direction(Vec2 towards)
        {
            var angle=(towards.Yaw%360f+360f+22.5f)%360f;
            switch((int)(angle/45f)) { case 0:return "С";case 1:return "СВ";case 2:return "В";case 3:return "ЮВ";
                case 4:return "Ю";case 5:return "ЮЗ";case 6:return "З";default:return "СЗ"; }
        }
        // No map markers or new resources. Mention only author-placed approaches in cells the player has actually seen.
        // Verify the exact fresh-water query used by InteractionKind.Water (sea never qualifies).
        public static bool KnownBank(MapData map, ExplorationMap fog, Vec2 at, out Vec2 nearest)
        {
            nearest=default;if(map==null || fog==null)return false;
            float best=float.MaxValue;
            foreach(var bank in map.WaterAccess) {
                Vec2 p=bank.Position;if(!fog.IsSeen(p))continue;
                bool wet=map.IsFreshWater(p);
                for(int step=1;step<=3 && !wet;step++)
                    for(int angle=0;angle<360 && !wet;angle+=45) {
                        Vec2 edge=p+Vec2.FromYaw(angle)*(step*1.5f);
                        if(fog.IsSeen(edge)&&map.IsFreshWater(edge))wet=true;
                    }
                if(!wet)continue;
                float dist=Vec2.SqrDistance(p,at);
                if(dist<best) {best=dist;nearest=p;}
            }
            return best<float.MaxValue;
        }
        public static string Read(in Desk d, Realm r, bool networkGuest=false, MapData map=null, ExplorationMap fog=null)
        {
            if(r==null || !SameTown(r.Town,d.Spot.Town)) return "";
            Vec2 at=d.Spot.Approach,towards=default;float near=float.MaxValue;
            foreach(var v in r.Town.Counters){float n=Vec2.Distance(v,at);if(n<near){near=n;towards=v-at;}}
            string market=near==float.MaxValue ? "" : $"Рыночный прилавок: {(int)MathF.Round(near)} м ({Direction(towards)}).";
            if(d.Type==Kind.Guild || d.Type==Kind.Factor) {
                bool forge=d.Type==Kind.Guild;
                ItemId a=forge?ItemId.RepairKit:ItemId.Food,b=forge?ItemId.Iron:ItemId.Cloth;
                if(!r.HasConfirmedDisplayCount(a,networkGuest) || !r.HasConfirmedDisplayCount(b,networkGuest))
                    return "Ведомость ещё не получена.\n"+market;
                string Line(ItemId id,string name) {
                    int amount=r.ConfirmedDisplayCount(id,networkGuest),lot=Trade.Lot(id);
                    // On a joiner do not show r.Ask: it can see predicted stock/standing before confirmation.
                    return name+": "+amount+" (партия "+lot+")."+(networkGuest||amount<lot?"":" Цена партии: "+r.Ask(id)+" зол.");
                }
                return (forge?"Ремонт и железо · ":"Товар и мера · ")+r.Name+"\n"+
                    Line(a,forge?"Ремонтные наборы":"Еда")+"\n"+Line(b,forge?"Железо":"Ткань")+"\n"+market;
            }
            if(d.Type==Kind.Board)return (r.Town.Key=="North" ? "Под синей кровлей чинят колёса. За мастерской сложена древесина." :
                "Под зелёным навесом красят ткань. Печь пекарни стоит за навесом.")+"\n"+market;
            ItemId item=d.Type==Kind.Wood ? ItemId.Wood : d.Type==Kind.Repair ? ItemId.RepairKit :
                d.Type==Kind.Bread ? ItemId.Food : d.Type==Kind.Water ? ItemId.Water : ItemId.Cloth;
            bool known=r.HasConfirmedDisplayCount(item,networkGuest);
            // RealmSection.Put sends the full stock, not a sparse list of changed items. North begins without
            // a Water key; once the always-present first staple arrives from that same full snapshot,
            // omitted water means zero. Local predicted trades never mark a staple as confirmed.
            if(!known && d.Type==Kind.Water && r.Def.Goods.Length>0 &&
               r.HasConfirmedDisplayCount(r.Def.Goods[0].Item,networkGuest)) known=true;
            int count=r.ConfirmedDisplayCount(item,networkGuest);
            const string pending="Ведомость ещё не получена.";
            if(d.Type==Kind.Water) {
                int lot=Trade.Lot(item);
                string stock=!known ? pending : count<lot ? "На рынке нет полной партии воды." : $"На рынке: {count} воды, партия {lot}.";
                string river=KnownBank(map,fog,at,out var bank) ?
                    $"Известный берег: {(int)MathF.Round(Vec2.Distance(at,bank))} м по прямой ({Direction(bank-at)})." :
                    "У ручья доступно действие «Набрать воды».";
                return stock+"\n"+market+"\n"+river;
            }
            string label=d.Type==Kind.Wood ? "Древесина" : d.Type==Kind.Repair ? "Ремонтные наборы" : d.Type==Kind.Bread ? "Еда" : "Ткань";
            return $"Городской запас · {r.Name}\n"+(known ? $"{label}: {count}"+(count==0 ? " (нет в наличии)." : ".") : pending)+"\n"+market;
        }
    }
}
