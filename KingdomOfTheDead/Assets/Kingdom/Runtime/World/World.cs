using System;
using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Остров Вейрхольм: загружается один раз и остаётся между партиями. Партия приносит в него только своё состояние.</summary>
    public sealed class World
    {
        public readonly GameContent Content;
        public readonly OrbitCamera Camera;
        public readonly Transform Root;
        public GameMap Map { get; private set; }
        public FieldRenderer Field { get; private set; }
        public FieldStreamer Stream { get; private set; }
        public Ground Ground { get; private set; }
        public Village Village { get; private set; }
        public NearColliders Near { get; private set; }
        public MeadowRenderer Meadow { get; private set; }
        public LitterRenderer Litter { get; private set; }
        public SettlementGround Yard { get; private set; }
        public SmallLife Small { get; private set; }
        public DayLight Light { get; private set; }
        public Effects Effects { get; private set; }
        public Wounds Wounds { get; private set; }
        Skyfall _skyfall;
        /// <summary>Кто мнёт траву и где по воде идут круги.</summary>
        public readonly Treads Treads = new Treads();
        public Atmosphere Atmosphere { get; private set; }
        /// <summary>Погода последнего кадра: по ней звучит ветер и дождь.</summary>
        public Climate Air { get; private set; }
        /// <summary>Герой под крышей: дождь и снег туда не идут.</summary>
        public bool Indoors;
        public LodProfile Profile { get; private set; } = LodProfile.Medium;
        readonly UnityEngine.Light _sun;
        static readonly int HeroId = Shader.PropertyToID("_KotdHero");
        FilmLook _film;
        Vector3? _lamp;
        float _lampWait, _windWait;
        readonly System.Collections.Generic.List<VhmpRecord> _windTrees = new System.Collections.Generic.List<VhmpRecord>();

        public World(GameContent content, Camera camera, UnityEngine.Light sun, Transform root)
        {
            Content = content;
            Camera = new OrbitCamera(camera);
            Root = root;
            _sun = sun;
        }

        public IEnumerator Load(Action<float, string> progress)
        {
            progress(0.02f, "Читаю карту острова");
            yield return null;
            Map = new GameMap(new ContentMapFiles(Content));
            progress(0.18f, "Собираю рельеф и воду");
            yield return null;
            Field = new FieldRenderer(Content.Models);
            Ground = new Ground();
            var ground = Ground.Build(Content, Root, k => progress(0.18f + 0.5f * k, "Собираю рельеф и воду"));
            while (ground.MoveNext()) yield return ground.Current;
            Map.HasGround = true;
            // Физика видит новые коллайдеры со следующего шага.
            Physics.SyncTransforms();
            progress(0.7f, "Расставляю дома Старого Брода");
            yield return null;
            Village = new Village(Content, Map, Root);
            progress(0.82f, "Сажаю лес");
            yield return null;
            Stream = new FieldStreamer(Map, Field.Models, Field.IndexOf);
            Near = new NearColliders(Map, Field, Stream, Root);
            Meadow = new MeadowRenderer(Content, Map);
            Litter = new LitterRenderer(Content, Map, Meadow);
            Small = new SmallLife(Content, Map);
            Meadow.Worn.AddRange(Village.Towns.Worn);
            Yard = new SettlementGround(Content, Map, Root) { Changed = Meadow.Refresh };
            Meadow.Worn.Add(p => Yard.Worn(p) * 1.35f);
            Light = new DayLight(_sun, Camera.Camera, Content, Map, Root);
            _film = Root.Child("Film look").AddComponent<FilmLook>(); _film.Init(Camera.Camera, Content.FilmProfile); _film.ApplyQuality(Profile);
            Effects = new Effects(Content, Root) { Shake = Camera.Shake };
            _skyfall = new Skyfall(Content.Weather, Map.Towns);
            Atmosphere = new Atmosphere(Content, Map, Effects);
            Wounds = new Wounds(Content, Map, Field, Stream, Effects, Root);
            Near.Shape = Wounds.Shape;
            progress(0.9f, "Сажаю лес");
            yield return null;
        }

        /// <summary>Лес вокруг точки готов целиком: вызывается за экраном загрузки.</summary>
        public IEnumerator Fill(Vec2 center, Action<float, string> progress)
        {
            int step = 0;
            while (!Stream.Update(center, Profile.MaxRange + 24f, 1)) { progress(Mathf.Min(0.99f, 0.9f + ++step * 0.012f), "Сажаю лес"); yield return null; }
        }

        public void SetProfile(LodProfile profile)
        {
            Profile = profile;
            if (_film != null) _film.ApplyQuality(profile);
            Camera.Camera.farClipPlane = profile.Land + 60f;
        }

        /// <summary>Показ мира вокруг камеры; session может быть null в главном меню.</summary>
        public void Show(float dt, GameSession session, Vec2 focus, float daylight, float sun)
        {
            var eye = Camera.Camera.transform.position;
            Falling.Eye = eye;
            Stream.Update(eye.ToMap(), Profile.MaxRange + 24f, 1);
            Meter.Lap("участки");
            Ground.Cull(eye, Profile.Land, Profile.BuildingFar);
            Village.Tick(dt, eye, Profile, session);
            Village.Towns.Tick(dt, eye, Profile, Time.time, Effects, session);
            Village.Landmarks.Tick(dt, eye, Profile);
            Meter.Lap("земля и деревня");
            Effects.Tick(dt);
            // Modest world-life effect, cosmetic and not synchronized. Off on weak-device profile.
            if(session!=null && Profile!=LodProfile.Low && daylight>.20f && (_windWait-=dt)<=0f)
            {
                // Осенью и в порыв листья летят чаще.
                _windWait=Mathf.Lerp(1.3f,.45f,Mathf.Clamp01(.6f*Air.Autumn+.7f*Air.Wind*Gale.At(focus.ToWorld(0f))));_windTrees.Clear();Map.Nearby(focus,12f,_windTrees,null);
                if(_windTrees.Count>0)
                {
                    var t=_windTrees[(int)(Time.time*2f)%_windTrees.Count];
                    if(session.Harvest.StateOf(t.Id)==HarvestState.Intact)
                    {
                        var p=t.Position + Vec2.FromYaw((Time.time*41f)%360f)*1.8f;
                        Effects.WindLeaf(p.ToWorld(Map.Elevation(p)+3.1f), Map.SpeciesOf(t).Name, Air.Autumn);
                    }
                }
            }
            Wounds.Tick(dt, eye);
            Meter.Lap("эффекты");
            Air = session != null ? session.Climate : default;
            Gale.Tick(Mathf.Min(dt, .1f), Time.time, Air, Profile.Level);
            Light.Apply(daylight, sun, Profile.Land, Time.time, Air, focus.ToWorld(0f));
            _skyfall.Draw(dt, Camera.Camera, Air, daylight, session != null && Indoors, Profile == LodProfile.Low ? 0.45f : Profile == LodProfile.Medium ? 0.75f : 1f);
            if (session != null) Yard.Tick(dt);
            if (session != null) Small.Tick(dt, Camera.Camera, focus.ToWorld(Map.Elevation(focus)), Air, daylight, Indoors, Profile);
            if (session != null) Atmosphere.Tick(dt, Camera.Camera, focus.ToWorld(Map.Elevation(focus)), Air, daylight, sun, Indoors, Light, Profile);
            Treads.Send(dt, Profile);
            if (_film != null) _film.Daylight(daylight);
            _lampWait -= dt;
            if (_lampWait <= 0f) { _lampWait = 0.4f; _lamp = session != null ? NearestLamp(session, focus) : null; }
            Meter.Lap("свет");
            if (session != null) foreach (var hall in CastleHallLayer.Active) hall.ClearView(Camera.Camera.transform.position, Camera.Hero);
            Shader.SetGlobalVector(HeroId, session != null ? Camera.Hero : Vector4.zero);
            Field.Render(Camera.Camera, Stream, Profile, dt);
            Meadow.Render(Camera.Camera, Profile, dt, Field.Detail * Pace.Lush);
            Litter.Render(Camera.Camera, Profile, Pace.Lush);
            Meter.Lap("лес");
            Meter.Frame();
        }

        public Vector3? Lamp => _lamp;

        Vector3? NearestLamp(GameSession session, Vec2 focus)
        {
            Vector3? best = null;
            float bestDistance = 26f;
            foreach (var p in Map.Props)
            {
                if (MapData.KindOf(p) != PropKind.Lamp || !session.Opened.Contains(p.Id)) continue;
                float d = Vec2.Distance(p.Position, focus);
                if (d < bestDistance) { bestDistance = d; best = p.Position.ToWorld(p.Elevation + 0.3f); }
            }
            if (Village.Towns.Lamp(focus, bestDistance) is Vector3 town) { best = town; bestDistance = Vec2.Distance(town.ToMap(), focus); }
            // Свой горящий костёр светит так же, как фонарь.
            foreach (var b in session.Buildings)
            {
                if (!Hearth.Is(b) || !Hearth.Lit(b)) continue;
                float d = Vec2.Distance(b.Position, focus);
                if (d < bestDistance) { bestDistance = d; best = b.Position.ToWorld(b.Elevation + 0.75f); }
            }
            return best;
        }
    }
}
