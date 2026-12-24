using System;
using System.Collections.Generic;
namespace Kotd.Core
{
    // Shared by collision checks, street/crowd navigation, co-op progression and furniture physics.
    // Ordinary houses, the other city's Works/Trade and private sawmills remain unchanged.
    public static class PublicVenueLayout
    {
        public const string GuildId="N_PublicWorks", FactorsId="G_PublicTrade";
        public readonly struct Hull
        {
            public readonly string Name;
            public readonly float X,Z,Width,Depth,Height,Angle,Bottom;
            public readonly bool Furniture;
            public Hull(string name,float x,float z,float width,float depth,float height,float angle,float bottom,bool furniture)
            {Name=name;X=x;Z=z;Width=width;Depth=depth;Height=height;Angle=angle;Bottom=bottom;Furniture=furniture;}
        }
        static readonly Hull[] North={new Hull("frontL",-2.8702f,-2.9627f,2.4461f,0.3551f,3.55f,0f,0f,false),
            new Hull("frontR",1.7372f,-2.9627f,3.2131f,0.3551f,3.55f,0f,0f,false),
            new Hull("sideL",-3.9306f,0.3221f,0.3254f,6.2144f,3.55f,0f,0f,false),
            new Hull("sideR",3.1811f,0.3221f,0.3254f,6.2144f,3.55f,0f,0f,false),
            new Hull("back",-0.3747f,3.2517f,6.7863f,0.3551f,3.55f,0f,0f,false),
            new Hull("hearth",3.1927f,-0.4642f,2.6146f,2.7901f,1.6f,0f,0f,false),
            new Hull("BankedCharcoal",1.55f,0.51f,1.05f,0.67f,0.945f,90.0f,0.057f,true),
            new Hull("JoinersBench",-0.75f,2.4888f,2.66f,1.0065f,1.102f,0f,0.057f,true),
            new Hull("BenchIron",1.4082f,1.6979f,0.932f,0.7038f,1.01f,14.0f,0.057f,true),
            new Hull("QuenchTub",1.2953f,-0.5301f,0.8495f,0.854f,0.9359f,0f,0.057f,true),
            new Hull("PatternWheel",-2.94f,0.75f,1.3374f,0.32f,1.3071f,-90.0f,0.0195f,true),
            new Hull("FarriersPegs",-1.01f,2.976f,2.34f,0.3099f,1.1005f,0f,1.187f,true)}, Gold={new Hull("frontL",-2.7633f,-1.1299f,3.7326f,0.3641f,3.55f,0f,0f,false),
            new Hull("frontR",2.7633f,-1.1299f,3.7326f,0.3641f,3.55f,0f,0f,false),
            new Hull("sideL",-4.4329f,1.3601f,0.3935f,4.6158f,3.55f,0f,0f,false),
            new Hull("sideR",4.4329f,1.3601f,0.3935f,4.6158f,3.55f,0f,0f,false),
            new Hull("back",0f,3.4859f,8.4722f,0.3641f,3.55f,0f,0f,false),
            new Hull("counterW",-2.6852f,-3.1807f,3.1482f,1.0174f,0.985f,0f,0f,false),
            new Hull("counterE",2.6852f,-3.1807f,3.1482f,1.0174f,0.985f,0f,0f,false),
            new Hull("openedLeaf",-0.8642f,-0.3515f,1.7477f,0.2088f,2.462f,-92f,0.0209f,false),
            new Hull("FactorsTable",0.63f,2.67f,2.5f,0.882f,1.578f,0f,0.074f,true),
            new Hull("DyersSamples",-3.425f,1.48f,2.58f,0.59f,2.145f,-90.0f,0.074f,true),
            new Hull("GrainTests",2.94f,0.9f,1.1f,0.738f,0.895f,90.0f,0.074f,true),
            new Hull("FactorsStores",2.896f,2.69f,1.792f,0.702f,1.1564f,0f,0.074f,true),
            new Hull("ReceiptShelf",-2.26f,3.23f,1.43f,0.36f,1.5f,0f,0.714f,true)};
        public static bool Matches(string side,string model) => (side=="North" && model=="Works") || (side=="Gold" && model=="Trade");
        public static bool IsPublic(string id) => id==GuildId || id==FactorsId;
        public static IReadOnlyList<Hull> Layout(string id) => id==GuildId ? North : id==FactorsId ? Gold : Array.Empty<Hull>();
        public static Vec2 LocalToWorld(Vec2 at,float yaw,float x,float z) => at+Vec2.FromYaw(yaw-90f)*x+Vec2.FromYaw(yaw+180f)*z;
        public static TownPiece Build(string side,string model,Vec2 at,float yaw)
        {
            if(!Matches(side,model))throw new ArgumentException("Not a public town room");
            var arr=side=="North" ? North : Gold;var boxes=new Obb[arr.Length];
            for(int i=0;i<arr.Length;i++) {var h=arr[i];boxes[i]=new Obb(LocalToWorld(at,yaw,h.X,h.Z),h.Width,h.Depth,yaw+180f+h.Angle);}
            return new TownPiece(model,at,yaw,boxes,side=="North"?GuildId:FactorsId);
        }
        public static Vec2 Aim(TownPiece p) => p.Id==GuildId ? LocalToWorld(p.At,p.Yaw,-1.60f,2.52f) : LocalToWorld(p.At,p.Yaw,-.01f,2.62f);
        public static void AddDesk(Town t,List<CityLivingLayout.Spot> spots)
        {
            foreach(var p in t.Pieces) if(IsPublic(p.Id))
            {
                bool n=p.Id==GuildId;string act=n?"At_GuildBook":"At_FactorsBook";
                var approach=n ? LocalToWorld(p.At,p.Yaw,-1.60f,1.53f) : LocalToWorld(p.At,p.Yaw,-.01f,1.67f);
                spots.Add(new CityLivingLayout.Spot(t,p.Id+"/"+act,act,approach,true));
            }
        }
    }
}
