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
        readonly AudioSource[] _pool = new AudioSource[22];
        readonly Queue<AudioClip> _dialogue = new Queue<AudioClip>();
        AudioSource _voice, _forest, _stream, _birds, _fire, _stinger;
        GameSession _s; MapData _map;
        float _wild=12f, _ambWait, _zombieWait, _water, _forestLevel, _birdLevel;
        int _variation; int _duskDay = -1; DayPhase _phase;
        public void Init(GameSession s, MapData map)
        {
            _s=s; _map=map; _phase=s.Cycle.Phase;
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
            ["Arrow_Shot"] = "Sword_Swing", ["Bow_Draw"] = "Equip", ["Arrow_Hit"] = "Flesh_Hit", ["Arrow_Stuck"] = "Wood_Impact", ["Hammer"] = "Wood_Impact", ["Dig"] = "Footstep_Ground", ["Chest_Open"] = "Door_Open", ["Building_Collapse"] = "Build_Impact",
            ["Villager_Hurt"] = "Hero_Hurt", ["Hero_Death"] = "Hero_Hurt", ["Footstep_Water"] = "Footstep_Ground", ["Footstep_Soil"] = "Footstep_Ground", ["Footstep_Wood"] = "Footstep_Ground", ["Footstep_Stone"] = "Footstep_Ground", ["Hoof_Hard"] = "Hoof_Walk", ["Coins"] = "Equip"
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
        /// <summary>keep — сколько источников этот звук обязан оставить свободными: чужие шаги не глушат удары.</summary>
        public void Effect(string stem,Vector3 at,float volume=.7f,float pitch=1f,int keep=0)
        {
            if(_s==null || Master<=0 || Vec2.Distance(at.ToMap(),_s.Hero.Position)>Far(stem)) return;
            // Два одинаковых звука в один миг сливаются в один слишком громкий.
            if(_when.TryGetValue(stem,out float when) && Time.unscaledTime-when<.045f) return;
            _when[stem]=Time.unscaledTime;
            var takes=Takes(stem);
            Played?.Invoke(stem,takes.Length>0 && takes[0].name.StartsWith(stem));
            if(takes.Length==0) return;
            AudioSource a=null; int free=0;
            foreach(var candidate in _pool) if(!candidate.isPlaying) { free++; a=candidate; }
            // Источников ограниченное число: тихие шаги не занимают последние, они нужны ударам и падениям.
            if(a==null || free<=keep || free<4 && volume<.5f) return;
            // Подряд одна и та же запись не звучит.
            _last.TryGetValue(stem,out int last);
            int take=takes.Length<2?0:(last+1+Random.Range(0,takes.Length-1))%takes.Length;
            _last[stem]=take;
            a.transform.position=at; a.pitch=pitch*Random.Range(.94f,1.06f);
            a.maxDistance=Far(stem); a.volume=Loud*volume; a.clip=takes[take]; a.Play();
        }
        readonly Dictionary<string, float> _when = new Dictionary<string, float>();
        readonly Dictionary<string, int> _last = new Dictionary<string, int>();
        /// <summary>Падение дерева, ржание и лесные голоса слышны издалека.</summary>
        static float Far(string stem) => stem=="Tree_Crack" || stem=="Tree_Land" || stem=="Building_Collapse" || stem=="Horse_Neigh" || stem.StartsWith("Dragon_") || stem.StartsWith("Wild_") ? 60f : 25f;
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
            // Один треск огня на всех: он у ближайшего из горящих — сердца или костра.
            var blaze=_s.Heart; float near=blaze!=null?Vec2.Distance(blaze.Position,_s.Hero.Position):float.MaxValue;
            foreach(var b in _s.Buildings)
                if(Hearth.Is(b) && Hearth.Lit(b)) { float d=Vec2.Distance(b.Position,_s.Hero.Position); if(d<near) { near=d; blaze=b; } }
            _fire.volume=Mathf.MoveTowards(_fire.volume,Loud*(blaze!=null?.5f:0f),Time.unscaledDeltaTime*.35f);
            if(blaze!=null) _fire.transform.position=blaze.Position.ToWorld(blaze.Elevation+(blaze==_s.Heart?1f:.3f));
            _stream.volume=Mathf.MoveTowards(_stream.volume,Loud*_water,Time.unscaledDeltaTime*.35f);
        }
        /// <summary>Голоса леса поодиночке и с разных сторон: днём дятел и вороны, ночью сова и волки, у воды лягушки.</summary>
        void Wild(Vec2 p)
        {
            _wild=Random.Range(9f,24f);
            bool night=_s.Cycle.Daylight<.35f; float roll=Random.value;
            string stem=_water>.25f && roll<.45f ? "Wild_Frog" : night ? (roll<.7f ? "Wild_Owl" : "Wild_Wolf") : roll<.6f ? "Wild_Woodpecker" : "Wild_Crow";
            float away=stem=="Wild_Wolf" ? 46f : stem=="Wild_Frog" ? 14f : Random.Range(18f,32f);
            var from=p+Vec2.FromYaw(Random.Range(0f,360f))*away;
            Effect(stem,from.ToWorld(_s.Hero.Elevation+(stem=="Wild_Frog"?0f:5f)),stem=="Wild_Wolf"?.9f:.6f,1f,6);
        }
        public void WorldTick(float dt)
        {
            if(_s==null)return;
            var p=_s.Hero.Position;
            var phase=_s.Cycle.Phase;
            if(phase!=_phase)
            {
                _phase=phase;
                if(phase==DayPhase.Night && _s.Wave.Active) { Stinger("Night_Horn"); Narrate(_s.Wave.Level==WaveTable.Goal?"LastNight":"Night"); }
                if(phase==DayPhase.Dawn) { Stinger("Dawn_Bell",.6f); Narrate("Dawn"); }
            }
            if(phase==DayPhase.Day && _s.Cycle.IsDusk && _duskDay!=_s.Cycle.Day)
            { _duskDay=_s.Cycle.Day; Narrate("Dusk"); if(_s.Raids.Tonight) Effect("Wild_Wolf",(p+Vec2.FromYaw(_s.Cycle.Day*97f)*30f).ToWorld(_s.Hero.Elevation),1f,.8f,6); }
            _ambWait-=dt; _zombieWait-=dt; _wild-=dt;
            if(_wild<=0f) Wild(p);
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
                foreach(var e in _s.Enemies) if(e.Alive && e.Brain.State!=ZombieState.Asleep)
                {
                    float to=Vec2.Distance(p,e.Position);
                    if(to<dist){dist=to;close=e;}
                }
                if(close!=null) Effect("Zombie_Grunt", close.Position.ToWorld(close.Elevation+1.25f),.72f,Throat(close.Def));
            }
        }
    }
}
