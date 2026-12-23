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
        readonly AudioSource[] _pool = new AudioSource[16];
        readonly Queue<AudioClip> _dialogue = new Queue<AudioClip>();
        AudioSource _voice, _forest, _stream, _birds, _fire, _stinger;
        GameSession _s; MapData _map;
        Vec2 _last; float _step, _ambWait, _zombieWait, _water, _forestLevel, _birdLevel;
        int _variation; int _duskDay = -1; DayPhase _phase;
        public void Init(GameSession s, MapData map)
        {
            _s=s; _map=map; _last=s.Hero.Position; _phase=s.Cycle.Phase;
            for(int i=0;i<_pool.Length;i++) _pool[i]=Make("Foley "+i, true);
            _voice=Make("Речь",false); _forest=Make("Лес",false); _stream=Make("Ручей",false);
            _birds=Make("Птицы",false); _fire=Make("Огонь сердца",true); _stinger=Make("Событие",false);
            Loop(_forest,"DarkForest_Loop"); Loop(_stream,"Stream_Loop"); Loop(_birds,"Birds_Loop"); Loop(_fire,"Fire_Loop");
            Listen(s);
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
        /// <summary>Для проверки: какой звук попросила игра и есть ли у него своя запись.</summary>
        public static System.Action<string, bool> Played;
        /// <summary>Чем заменить звук, пока своей записи у него нет. Пустая строка — промолчать.</summary>
        static readonly Dictionary<string, string> Instead = new Dictionary<string, string>
        {
            ["Flesh_Hit"] = "Sword_Hit", ["Shield_Block"] = "Sword_Hit", ["Zombie_Attack"] = "Zombie_Grunt", ["Zombie_Death"] = "Zombie_Grunt", ["Body_Fall"] = "Land",
            ["Tree_Crack"] = "Wood_Impact", ["Tree_Land"] = "Build_Impact", ["Rock_Break"] = "Stone_Impact", ["Hoof_Walk"] = "Hoof_Ground", ["Axe_Swing"] = "Sword_Swing",
            ["Arrow_Shot"] = "Sword_Swing", ["Hammer"] = "Wood_Impact", ["Dig"] = "Footstep_Ground", ["Chest_Open"] = "Door_Open", ["Building_Collapse"] = "Build_Impact",
            ["Villager_Hurt"] = "Hero_Hurt", ["Hero_Death"] = "Hero_Hurt", ["Footstep_Water"] = "Footstep_Ground"
        };
        readonly Dictionary<string, AudioClip[]> _takes = new Dictionary<string, AudioClip[]>();
        /// <summary>Все записи одного звука: имя_01, имя_02 и дальше, сколько есть.</summary>
        AudioClip[] Takes(string stem)
        {
            if (_takes.TryGetValue(stem, out var known)) return known;
            var found = new List<AudioClip>();
            for (int i = 1; i <= 9; i++) { var c = Clip("Sfx", stem + "_" + i.ToString("00")); if (!c) break; found.Add(c); }
            var takes = found.Count == 0 && Instead.TryGetValue(stem, out string other) ? Takes(other) : found.ToArray();
            return _takes[stem] = takes;
        }
        public void Effect(string stem,Vector3 at,float volume=.7f,float pitch=1f)
        {
            if(_s==null || Master<=0 || Vec2.Distance(at.ToMap(),_s.Hero.Position)>Far(stem)) return;
            var takes=Takes(stem);
            Played?.Invoke(stem,takes.Length>0 && takes[0].name.StartsWith(stem));
            if(takes.Length==0) return;
            AudioSource a=null; int free=0;
            foreach(var candidate in _pool) if(!candidate.isPlaying) { free++; a=candidate; }
            // Источников ограниченное число: тихие шаги не занимают последние, они нужны ударам и падениям.
            if(a==null || free<4 && volume<.5f) return;
            // Подряд одна и та же запись не звучит.
            _variation+=takes.Length>2?1+Random.Range(0,takes.Length-1):1;
            a.transform.position=at; a.pitch=pitch*Random.Range(.94f,1.06f);
            a.maxDistance=Far(stem); a.volume=Loud*volume; a.clip=takes[(_variation & 0x7fffffff)%takes.Length]; a.Play();
        }
        /// <summary>Падение дерева и ржание слышны издалека.</summary>
        static float Far(string stem) => stem=="Tree_Crack" || stem=="Tree_Land" || stem=="Building_Collapse" || stem=="Horse_Neigh" ? 60f : 25f;
        /// <summary>Большой звук без места на сцене: рог ночи, рассвет, победа.</summary>
        public void Stinger(string stem,float volume=.8f)
        {
            var takes=Takes(stem);
            Played?.Invoke(stem,takes.Length>0 && takes[0].name.StartsWith(stem));
            if(takes.Length==0 || Master<=0) return;
            _stinger.volume=Loud*volume; _stinger.clip=takes[0]; _stinger.Play();
        }
        /// <summary>Подсказка рассказчика, одна на всю партию.</summary>
        public void Once(string key) { if(_told.Add(key)) Narrate(key); }
        readonly HashSet<string> _told = new HashSet<string>();
        void Listen(GameSession s)
        {
            s.HeroDied+=()=>{ Effect("Hero_Death",s.Hero.Position.ToWorld(s.Hero.Elevation+1f),.9f); Narrate("HeroDown"); };
            s.StatusChanged+=status=>{ _dialogue.Clear(); if(status==SessionStatus.Victory) { Stinger("Victory"); Narrate("Victory"); } else if(status==SessionStatus.Defeat) { Stinger("Defeat"); Narrate("Defeat"); } };
            s.BuildingHurt+=b=>
            {
                if(b.Def.Type!=BuildingType.Heart || b.Health>b.MaxHealth*.5f || _heartDay==s.Cycle.Day || s.Cycle.Phase!=DayPhase.Night) return;
                _heartDay=s.Cycle.Day; Narrate("HeartHurt");
            };
            s.Folk.Arrived+=v=>Once("FirstVillager");
        }
        int _heartDay=-1;
        /// <summary>Крупный мертвец рычит ниже.</summary>
        public static float Throat(ZombieDef d) => Mathf.Clamp(1.8f/d.Height,.66f,1.2f);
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
            if(_birds.clip && !_birds.isPlaying) _birds.Play();
            if(_fire.clip && !_fire.isPlaying) _fire.Play();
            _voice.volume=Loud*.9f;
            if(!_voice.isPlaying && _dialogue.Count>0)
            {
                _voice.clip=_dialogue.Dequeue();
                if(Master>0) _voice.Play();
            }
            _forest.volume=Mathf.MoveTowards(_forest.volume,Loud*_forestLevel,Time.unscaledDeltaTime*.35f);
            _birds.volume=Mathf.MoveTowards(_birds.volume,Loud*_birdLevel,Time.unscaledDeltaTime*.35f);
            _fire.volume=Mathf.MoveTowards(_fire.volume,Loud*(_s.Heart!=null?.5f:0f),Time.unscaledDeltaTime*.35f);
            if(_s.Heart!=null) _fire.transform.position=_s.Heart.Position.ToWorld(_s.Heart.Elevation+1f);
            _stream.volume=Mathf.MoveTowards(_stream.volume,Loud*_water,Time.unscaledDeltaTime*.35f);
        }
        public void WorldTick(float dt,bool footsteps)
        {
            if(_s==null)return;
            var p=_s.Hero.Position;
            float d=Vec2.Distance(_last,p); _last=p;
            if(footsteps && d<3f) { float stride=Mathf.Lerp(.68f,1.25f,Mathf.Clamp01((d/Mathf.Max(dt,.001f)-1.5f)/4f)); _step+=d; if(_step>stride) { _step%=stride; Effect(_map.IsFreshWater(p)?"Footstep_Water":"Footstep_Ground",p.ToWorld(_s.Hero.Elevation),.48f); } }
            else _step=0;
            var phase=_s.Cycle.Phase;
            if(phase!=_phase)
            {
                _phase=phase;
                if(phase==DayPhase.Night) { Stinger("Night_Horn"); Narrate(_s.Cycle.Day>=WaveTable.Goal?"LastNight":"Night"); }
                if(phase==DayPhase.Dawn) { Stinger("Dawn_Bell",.6f); Narrate("Dawn"); }
            }
            if(phase==DayPhase.Day && _s.Cycle.IsDusk && _duskDay!=_s.Cycle.Day)
            { _duskDay=_s.Cycle.Day; Narrate("Dusk"); }
            _ambWait-=dt; _zombieWait-=dt;
            if(_ambWait<=0)
            {
                _ambWait=.5f;
                _forestLevel=Mathf.Lerp(.21f,.08f,_s.Cycle.Daylight);
                _birdLevel=_birds.clip?.16f*_s.Cycle.Daylight:0f;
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
                if(close!=null) Effect("Zombie_Grunt", close.Position.ToWorld(close.Elevation+1.25f),.72f,Throat(close.Def));
            }
        }
    }
}
