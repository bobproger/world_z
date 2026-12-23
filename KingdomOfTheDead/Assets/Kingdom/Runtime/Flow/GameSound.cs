using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    // Only local playback. No extra network traffic; authority stays in GameSession.
    public sealed class GameSound : MonoBehaviour
    {
        static public float Master = .8f;
        /// <summary>Пока говорит друг, звуки мира тише: речь важнее.</summary>
        static public float Duck = 1f;
        static float Loud => Master * Duck;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        readonly AudioSource[] _pool = new AudioSource[8];
        readonly Queue<AudioClip> _dialogue = new Queue<AudioClip>();
        AudioSource _voice, _forest, _stream;
        GameSession _s; MapData _map;
        Vec2 _last; float _step, _ambWait, _zombieWait, _water, _forestLevel;
        int _variation; int _duskDay = -1; DayPhase _phase;
        public void Init(GameSession s, MapData map)
        {
            _s=s; _map=map; _last=s.Hero.Position; _phase=s.Cycle.Phase;
            for(int i=0;i<_pool.Length;i++) _pool[i]=Make("Foley "+i, true);
            _voice=Make("Речь",false); _forest=Make("Лес",false); _stream=Make("Ручей",false);
            Loop(_forest,"DarkForest_Loop"); Loop(_stream,"Stream_Loop");
            if(s.Cycle.Day==1 && s.PlayTime<1 && s.Heart==null) Narrate("Intro");
        }
        AudioSource Make(string name,bool spatial)
        {
            var a=new GameObject(name).AddComponent<AudioSource>();
            a.transform.SetParent(transform,false); a.playOnAwake=false;
            a.spatialBlend=spatial?1:0; a.rolloffMode=AudioRolloffMode.Linear;
            a.minDistance=1.8f; a.maxDistance=23f; a.dopplerLevel=0f;
            return a;
        }
        AudioClip Clip(string group,string key)
        {
            string path="KingdomAudio/"+group+"/"+key;
            if(!_clips.TryGetValue(path,out var c)) _clips[path]=c=Resources.Load<AudioClip>(path);
            return c;
        }
        void Loop(AudioSource a,string key)
        {
            a.clip=Clip("Sfx",key); a.loop=true; a.volume=0;
            if(a.clip) a.Play();
        }
        public void Effect(string stem,Vector3 at,int variants=1,float volume=.7f)
        {
            if(_s==null || Master<=0 || Vec2.Distance(at.ToMap(),_s.Hero.Position)>26) return;
            AudioSource a=null;
            foreach(var candidate in _pool) if(!candidate.isPlaying) { a=candidate;break; }
            if(a==null) return; // bounded voices instead of creating sources for a whole horde
            var c=Clip("Sfx",stem+"_"+(1+(_variation++ & 0x7fffffff)%variants).ToString("00"));
            if(!c)return;
            a.transform.position=at; a.pitch=Random.Range(.95f,1.05f);
            a.volume=Loud*volume; a.clip=c; a.Play();
        }
        public void Narrate(string key)
        {
            if(_dialogue.Count>4) return;
            Enqueue(key);
        }
        void Enqueue(string key)
        {
            var clip=Clip("Voice",key); if(clip) _dialogue.Enqueue(clip);
        }
        public void Order(Villager v,Job job)
        {
            // Accept a complete pair only, do not build an endless queue when tapping rapidly.
            if(_dialogue.Count>2)return;
            Enqueue(job.ToString());
            Enqueue(v.Def.Woman?"ReplyW"+(1+(_variation++ & 0x7fffffff)%2):"Reply"+(1+(_variation++ & 0x7fffffff)%3));
        }
        void Update()
        {
            if(_voice==null)return;
            // После смены динамика или наушников Unity сама звуки не возобновляет.
            if(_forest.clip && !_forest.isPlaying) _forest.Play();
            if(_stream.clip && !_stream.isPlaying) _stream.Play();
            _voice.volume=Loud*.9f;
            if(!_voice.isPlaying && _dialogue.Count>0)
            {
                _voice.clip=_dialogue.Dequeue();
                if(Master>0) _voice.Play();
            }
            _forest.volume=Mathf.MoveTowards(_forest.volume,Loud*_forestLevel,Time.unscaledDeltaTime*.35f);
            _stream.volume=Mathf.MoveTowards(_stream.volume,Loud*_water,Time.unscaledDeltaTime*.35f);
        }
        public void WorldTick(float dt,bool footsteps)
        {
            if(_s==null)return;
            var p=_s.Hero.Position;
            float d=Vec2.Distance(_last,p); _last=p;
            if(footsteps && d<3f) { float stride=Mathf.Lerp(.68f,1.25f,Mathf.Clamp01((d/Mathf.Max(dt,.001f)-1.5f)/4f)); _step+=d; if(_step>stride) { _step%=stride; Effect("Footstep_Ground",p.ToWorld(_s.Hero.Elevation),3,.55f); } }
            else _step=0;
            var phase=_s.Cycle.Phase;
            if(phase!=_phase)
            {
                _phase=phase;
                if(phase==DayPhase.Night) Narrate("Night");
                if(phase==DayPhase.Dawn) Narrate("Dawn");
            }
            if(phase==DayPhase.Day && _s.Cycle.IsDusk && _duskDay!=_s.Cycle.Day)
            { _duskDay=_s.Cycle.Day; Narrate("Dusk"); }
            _ambWait-=dt; _zombieWait-=dt;
            if(_ambWait<=0)
            {
                _ambWait=.5f;
                _forestLevel=Mathf.Lerp(.21f,.08f,_s.Cycle.Daylight);
                float nearest=30f;
                foreach(var w in _map.WaterAccess) nearest=Mathf.Min(nearest,Vec2.Distance(p,w.Position));
                // Sample actual river, not sea or just named water access.
                for(int radius=0;radius<=24;radius+=6)
                    for(int i=0;i<8;i++)
                        if(_map.IsFreshWater(p+Vec2.FromYaw(i*45)*radius)) nearest=Mathf.Min(nearest,radius);
                _water=.46f*Mathf.Clamp01(1f-nearest/30f);
            }
            if(_zombieWait<=0)
            {
                _zombieWait=Random.Range(1.7f,3.1f);
                Enemy close=null;float dist=17f;
                foreach(var e in _s.Enemies) if(e.Alive)
                {
                    float to=Vec2.Distance(p,e.Position);
                    if(to<dist){dist=to;close=e;}
                }
                if(close!=null) Effect("Zombie_Grunt", close.Position.ToWorld(close.Elevation+1.25f),2,.72f);
            }
        }
    }
}
