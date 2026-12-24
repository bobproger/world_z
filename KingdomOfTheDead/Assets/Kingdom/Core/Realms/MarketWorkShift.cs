using System;

namespace Kotd.Core
{
    public enum MarketWorkAct { Shelter, Walk, Take, Carry, Put }
    /// <summary>Saved or networked inventory is NEVER modified by these two visual errands.</summary>
    public readonly struct MarketWorkPose
    {
        public readonly Vec2 At;
        public readonly float Yaw, Beat;
        public readonly MarketWorkAct Act;
        public MarketWorkPose(Vec2 p,float yaw,MarketWorkAct act,float beat=0f) {At=p;Yaw=yaw;Act=act;Beat=beat;}
        public bool Moving => Act == MarketWorkAct.Walk || Act == MarketWorkAct.Carry;
        public bool Holding => Act == MarketWorkAct.Carry || Act == MarketWorkAct.Take && Beat >= .55f || Act == MarketWorkAct.Put && Beat < .55f;
    }

    /// <summary>Two residents already in Town.People. Authored local metres; path centres checked against all actual city solids, including Living.
    /// Regenerated once when the town changes, never searches for paths or allocates in the frame loop.
    /// Start/end at shelter, including every phase transition and late join.</summary>
    public sealed class MarketWorkShift
    {
        public readonly Resident Worker;
        public const float Speed = 1.18f;
        const float Take = 2.1f, Put = 2.5f, Rest = 8.5f;
        readonly Vec2[][] _legs;
        readonly float[] _time=new float[3];
        readonly float _cycle, _bias, _homeYaw, _loadYaw, _dropYaw;
        // Rows per leg generated from actual KD_CL_* employee/approach nodes (shelter → material → handbarrow → shelter).
        static readonly Vec2[][] North = { new[]{new Vec2(21.781f,2.990f),new Vec2(18.578f,1.730f),new Vec2(17.618f,4.370f),new Vec2(19.538f,8.450f),new Vec2(29.351f,8.975f)},
            new[]{new Vec2(29.351f,8.975f),new Vec2(19.298f,8.450f),new Vec2(17.618f,3.890f),new Vec2(18.818f,1.730f),new Vec2(19.603f,1.745f)},
            new[]{new Vec2(19.603f,1.745f),new Vec2(21.781f,2.990f)} };
        static readonly Vec2[][] Gold = { new[]{new Vec2(-23.057f,2.130f),new Vec2(-18.521f,1.861f),new Vec2(-17.801f,4.501f),new Vec2(-19.481f,8.581f),new Vec2(-27.903f,10.228f)},
            new[]{new Vec2(-27.903f,10.228f),new Vec2(-19.241f,8.341f),new Vec2(-17.801f,4.021f),new Vec2(-18.521f,1.861f),new Vec2(-19.603f,1.745f)},
            new[]{new Vec2(-19.603f,1.745f),new Vec2(-23.057f,2.130f)} };
        public MarketWorkShift(Town t)
        {
            Worker=t.People.Find(r=>r.Role==ResidentRole.Folk);
            var rt=Vec2.FromYaw(t.GateYaw-90f);var fd=Vec2.FromYaw(t.GateYaw+180f);
            bool gold=t.Key=="Gold";var src=gold?Gold:North;_legs=new Vec2[3][];
            _bias=gold?8.3f:2.1f;
            _homeYaw=t.GateYaw+(gold?155f:-155f); _loadYaw=t.GateYaw+(gold?143f:-143f);
            _dropYaw=t.GateYaw+(gold?198f:162f);
            for(int j=0;j<3;j++){var dst=_legs[j]=new Vec2[src[j].Length];
                for(int i=0;i<dst.Length;i++){var p=src[j][i];dst[i]=t.Center+rt*p.X+fd*p.Z;if(i>0)_time[j]+=Vec2.Distance(dst[i-1],dst[i])/Speed;}}
            _cycle=_time[0]+Take+_time[1]+Put+_time[2]+Rest;
        }
        MarketWorkPose Travel(int leg,float seconds,bool laden)
        {
            var pts=_legs[leg];float m=Math.Max(0f,seconds)*Speed;
            for(int i=1;i<pts.Length;i++)
            {
                var ray=pts[i]-pts[i-1];float d=ray.Length;
                if(m<=d || i==pts.Length-1) return new MarketWorkPose(pts[i-1]+ray*(d<1e-5f?0f:Math.Min(1f,m/d)),ray.Yaw,laden?MarketWorkAct.Carry:MarketWorkAct.Walk);
                m-=d;
            }
            return new MarketWorkPose(pts[0],_homeYaw,MarketWorkAct.Shelter);
        }
        public MarketWorkPose At(int day, DayPhase phase, float phaseTime, float dayLength)
        {
            var home=new MarketWorkPose(_legs[0][0],_homeYaw,MarketWorkAct.Shelter); if(phase!=DayPhase.Day || dayLength<=0)return home;
            float startDelay=_bias+(day%3)*2.3f;
            float finish=Math.Max(0f,dayLength-(6f+_bias));int count=(int)Math.Floor(Math.Max(0f,finish-startDelay)/_cycle);
            if(count<=0)return home;
            float elapsed=phaseTime-(finish-count*_cycle);if(elapsed<=0f||elapsed>=count*_cycle)return home;
            float at=elapsed%_cycle;
            if(at<_time[0])return Travel(0,at,false);at-=_time[0];
            if(at<Take)return new MarketWorkPose(_legs[1][0],_loadYaw,MarketWorkAct.Take,at/Take);at-=Take;
            if(at<_time[1])return Travel(1,at,true);at-=_time[1];
            if(at<Put)return new MarketWorkPose(_legs[2][0],_dropYaw,MarketWorkAct.Put,at/Put);at-=Put;
            return at<_time[2]?Travel(2,at,false):home;
        }
    }
}
