using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Карта острова: рисуется из высот, неразведанное скрыто, метки — герой, сердце, конь, деревня и места для лагеря.</summary>
    public sealed class MapScreen : Modal
    {
        const float Width = 1700f, Height = Width * PlanningGrid.SpanNorth / PlanningGrid.SpanEast;
        readonly RawImage _land, _fog;
        readonly RectTransform _marks;
        readonly System.Collections.Generic.List<UnityEngine.UI.Image> _friends = new System.Collections.Generic.List<UnityEngine.UI.Image>();
        readonly List<RectTransform> _pins = new List<RectTransform>();
        readonly List<(MapPoint Site, RectTransform Pin)> _exploration = new List<(MapPoint, RectTransform)>();
        readonly List<(Vector2 At, bool LabelAbove)> _spots = new List<(Vector2, bool)>();
        readonly Image _hero, _heart;
        /// <summary>Свои лошади светлые, дикие, которых уже видели, — бледные.</summary>
        readonly Image[] _steeds = new Image[Stud.Count];
        readonly Image[] _sides = new Image[4];
        /// <summary>Свои телеги и караваны торговцев.</summary>
        readonly List<Image> _carts = new List<Image>();
        readonly Text _where, _siteInfo, _routeText;
        readonly Button _routeButton;
        readonly Color32[] _fogPixels = new Color32[ExplorationMap.Columns * ExplorationMap.Rows];
        int _lastFogCount=-1;
        MapPoint? _selected;
        Texture2D _landTexture, _fogTexture;
        Play _play;

        public MapScreen(UiKit ui) : base(ui, "Вейрхольм", 1790f, 900f, true, 0.72f)
        {
            Title.rectTransform.anchoredPosition = new Vector2(44f, -14f);
            var frame = UiKit.Rect(Panel, "Карта");
            UiKit.Top(frame, 45f, 96f, Width, Height);
            _land = UiKit.Rect(frame, "Остров").gameObject.AddComponent<RawImage>();
            UiKit.Stretch(_land.rectTransform);
            _fog = UiKit.Rect(frame, "Неизвестное").gameObject.AddComponent<RawImage>();
            UiKit.Stretch(_fog.rectTransform);
            _land.raycastTarget = _fog.raycastTarget = false;
            _marks = UiKit.Rect(frame, "Метки");
            UiKit.Stretch(_marks);
            _heart = ui.Picture(_marks, "I_Heart", new Color32(255, 140, 70, 255));
            for (int i = 0; i < _sides.Length; i++) _sides[i] = ui.Picture(_marks, "I_Arrow", new Color32(232, 74, 58, 255));
            for (int i = 0; i < _steeds.Length; i++) _steeds[i] = ui.Picture(_marks, "I_Horse", new Color32(236, 214, 176, 255));
            _hero = ui.Picture(_marks, "I_Arrow", Color.white);
            _where = UiKit.Top(ui.Label(Panel, "", 25, TextAnchor.MiddleCenter, UiKit.Dim), 45f, 744f, Width, 42f);
            _siteInfo=UiKit.Top(ui.Label(Panel,"",24,TextAnchor.MiddleCenter,UiKit.Ink),45f,790f,1320f,80f);
            _siteInfo.horizontalOverflow=HorizontalWrapMode.Wrap;
            UiKit.Fit(_siteInfo,19);
            _routeButton=UiKit.Top(ui.TextButton(Panel,"Отметить",ToggleRoute,"I_Target",32),1400f,786f,345f,92f);
            _routeText=_routeButton.GetComponentInChildren<Text>();
            UiKit.Show(_routeButton,false);
        }

        public void Open(Play play)
        {
            if (_play != play) { _lastFogCount=-1; _selected=null; }
            _play = play;
            if (_landTexture == null) Paint(play.World.Map);
        }

        void ToggleRoute()
        {
            if (_play == null || !_selected.HasValue) return;
            string id = _selected.Value.Id;
            if (_play.SiteRoute.Selected == id) _play.SiteRoute.Clear();
            else _play.SiteRoute.Choose(_play.Session, id);
            Refresh();
        }

        void Paint(GameMap map)
        {
            const int w = 1360, h = 510;
            _landTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _landTexture.LoadRawTextureData(MapPainter.Paint(map.Grid, map.Village, w, h, map.Roads.Values));
            _landTexture.Apply(false, true);
            _land.texture = _landTexture;
            _fogTexture = new Texture2D(ExplorationMap.Columns, ExplorationMap.Rows, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _fog.texture = _fogTexture;
            Pin(map.VillageCenter, "Старый Брод", "I_Pin", UiKit.Amber, false);
            foreach (var town in map.Towns) Pin(town.Center, Array.Find(RealmDef.All, d => d.Key == town.Key).Name, "I_Crown", town.Key == "Gold" ? new Color32(255, 206, 92, 255) : new Color32(168, 196, 232, 255), true);
            // Речной плёс рядом с деревней: подпись под меткой легла бы на её значок.
            foreach (var c in map.Camps) Pin(c.Position, c.Name, "I_Target", new Color(0.8f, 0.92f, 0.7f), Vec2.Distance(c.Position, map.VillageCenter) < 220f);
            foreach (var site in map.ExplorationSites)
            {
                Pin(site.Position, ShortName(site), "I_Pin", new Color32(214, 168, 116, 255), true, true);
                var pin = _pins[_pins.Count - 1];
                var button=pin.gameObject.AddComponent<Button>();
                button.targetGraphic=pin.GetComponent<Image>();
                var picked=site;
                button.onClick.AddListener(()=> { _selected=picked; Refresh(); });
                pin.gameObject.SetActive(false);
                _exploration.Add((site, pin));
            }
            _heart.transform.SetAsLastSibling();
            foreach (var x in _steeds) x.transform.SetAsLastSibling();
            _hero.transform.SetAsLastSibling();
        }

        static string ShortName(MapPoint site)
        {
            switch(site.Id)
            {
                case "KD-E-NW": return "Северный дозор";
                case "KD-E-W": return "Лесной стан";
                case "KD-E-S": return "Часовня";
                case "KD-E-SE": return "Рыбацкий приют";
                case "KD-N-MN": return "Шахта";
                default:return site.Name;
            }
        }
        void Pin(Vec2 at, string name, string icon, Color color, bool above, bool touch=false)
        {
            var pin = Ui.Picture(_marks, icon, color, touch);
            Place(pin.rectTransform, at, touch ? 46f : 34f);
            var label = Ui.Label(pin.transform, name, touch ? 22 : 26, TextAnchor.MiddleCenter, UiKit.Ink, true, true);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Center(label, 0f, above ? 36f : -34f, touch ? 220f : 280f, 38f);
            _pins.Add(pin.rectTransform);
            _spots.Add((OnMap(at), above));
        }

        static Vector2 OnMap(Vec2 p) => new Vector2((p.X - PlanningGrid.OriginEast) / PlanningGrid.SpanEast * Width, (p.Z - PlanningGrid.OriginNorth) / PlanningGrid.SpanNorth * Height);

        /// <summary>Метка коня не ложится на другие: рядом с ними она отходит вбок и в сторону от подписи.</summary>
        Vector2 Aside(Vector2 at, GameSession s)
        {
            float near = 42f;
            var shift = Vector2.zero;
            void Avoid(Vector2 spot, float down)
            {
                float d = Vector2.Distance(spot, at);
                if (d >= near) return;
                near = d;
                shift = spot + new Vector2(at.x < spot.x ? -46f : 46f, down) - at;
            }
            foreach (var (spot, above) in _spots) Avoid(spot, above ? -14f : 14f);
            if (s.Heart != null) Avoid(OnMap(s.Heart.Position), 0f);
            Avoid(OnMap(s.Hero.Position), 0f);
            return shift;
        }

        static void Place(RectTransform r, Vec2 p, float size)
        {
            r.anchorMin = r.anchorMax = new Vector2((p.X - PlanningGrid.OriginEast) / PlanningGrid.SpanEast, (p.Z - PlanningGrid.OriginNorth) / PlanningGrid.SpanNorth);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(size, size);
        }

        public override void Refresh()
        {
            if (_play == null) return;
            var s = _play.Session;
            if(_lastFogCount!=s.Explored.SeenCount)
            {
                _lastFogCount=s.Explored.SeenCount;
                for(int r=0;r<ExplorationMap.Rows;r++) for(int c=0;c<ExplorationMap.Columns;c++)
                    _fogPixels[r*ExplorationMap.Columns+c]=new Color32(24,22,22,s.Explored.IsSeen(c,r)?(byte)0:(byte)226);
                _fogTexture.SetPixels32(_fogPixels);_fogTexture.Apply(false);
            }
            int discovered=0;
            foreach(var item in _exploration)
            {
                var mark=s.MarkSite(item.Site);
                bool seen=mark!=SiteMark.Hidden;
                if(seen)discovered++;
                item.Pin.gameObject.SetActive(seen);
                var picture=item.Pin.GetComponent<Image>();
                picture.color=_play.SiteRoute.Selected==item.Site.Id ? new Color32(120,220,245,255) :
                    _selected.HasValue && _selected.Value.Id==item.Site.Id ? Color.white :
                    mark==SiteMark.Hostile ? new Color32(226,104,84,255) :
                    mark==SiteMark.Complete ? new Color32(125,211,139,255) : new Color32(214,168,116,255);
            }
            Place(_hero.rectTransform, s.Hero.Position, 46f);
            _hero.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -s.Hero.Yaw);
            while (_friends.Count < s.Friends.Count) _friends.Add(Ui.Picture(_marks, "I_Folk", new Color32(120, 215, 255, 255)));
            for (int i = 0; i < _friends.Count; i++)
            {
                bool here = i < s.Friends.Count && s.Friends[i].Here;
                UiKit.Show(_friends[i], here);
                if (here) Place(_friends[i].rectTransform, s.Friends[i].Position, 44f);
            }
            int wagons = s.Carts.All.Count + s.Realms.Caravans.Count;
            while (_carts.Count < wagons) { var mark = Ui.Picture(_marks, "I_Cart", Color.white); mark.transform.SetSiblingIndex(0); _carts.Add(mark); }
            for (int i = 0; i < _carts.Count; i++)
            {
                bool own = i < s.Carts.All.Count, shown = i < wagons && (own ? s.Carts.All[i].Horse == null : s.Realms.Caravans[i - s.Carts.All.Count].Placed);
                UiKit.Show(_carts[i], shown);
                if (!shown) continue;
                _carts[i].color = own ? new Color32(236, 214, 176, 255) : s.Realms.Caravans[i - s.Carts.All.Count].From.Index == 0 ? new Color32(168, 196, 232, 230) : new Color32(255, 206, 92, 230);
                Place(_carts[i].rectTransform, own ? s.Carts.All[i].Position : s.Realms.Caravans[i - s.Carts.All.Count].Position, own ? 38f : 32f);
            }
            UiKit.Show(_heart, s.Heart != null);
            if (s.Heart != null) Place(_heart.rectTransform, s.Heart.Position, 42f);
            // Красные стрелы: с этих сторон мертвецы идут или пойдут, если о нападении уже слышно.
            int raid = s.Wave.Active ? s.Wave.Level : s.Raids.Warned ? s.Raids.Next.Level : 0;
            for (int i = 0; i < _sides.Length; i++)
            {
                bool shown = s.Heart != null && raid > 0 && i < WaveTable.Fronts(raid);
                UiKit.Show(_sides[i], shown);
                if (!shown) continue;
                float yaw = WaveTable.SideYaw(s.Seed, raid, i);
                Place(_sides[i].rectTransform, s.Heart.Position, 44f);
                var from = Vec2.FromYaw(yaw);
                _sides[i].rectTransform.anchoredPosition = new Vector2(from.X, from.Z) * 74f;
                _sides[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -(yaw + 180f));
            }
            // Своего коня видно всегда, чужого — только там, где герой уже был. Под седлом его метка легла бы под героя.
            foreach (var h in s.Stud.All)
            {
                var mark = _steeds[h.Index];
                bool shown = !h.Ridden && h.Rider == null && (h.Owned || (h.Index > 0 ? h.Seen : s.Explored.IsSeen(h.Position)));
                UiKit.Show(mark, shown);
                if (!shown) continue;
                mark.color = h.Owned ? new Color32(236, 214, 176, 255) : new Color32(190, 170, 140, 170);
                Place(mark.rectTransform, h.Position, h.Owned ? 48f : 38f);
                mark.rectTransform.anchoredPosition = Aside(OnMap(h.Position), s);
            }
            string where = s.Heart != null ? $"До сердца {Vec2.Distance(s.Heart.Position, s.Hero.Position):0} м. Разведано {s.Explored.SeenCount * 100 / (ExplorationMap.Columns * ExplorationMap.Rows)}% острова"
                : "Кружки — удобные места для лагеря";
            
            if (_exploration.Count > 0) where += $" · Места {discovered}/{_exploration.Count} · Чертежи {s.ResearchCount}/{ResearchDef.All.Length}";
            _where.text = s.Steed.Owned && !s.Steed.Ridden ? $"{where}. Конь: {s.Steed.Status.ToLowerInvariant()}, {Vec2.Distance(s.Steed.Position, s.Hero.Position):0} м" : where;
            bool picked=_selected.HasValue && s.MarkSite(_selected.Value)!=SiteMark.Hidden;
            _siteInfo.text=picked ? s.KnownSiteSummary(_selected.Value) :
                "Выбери открытую метку · красная — опасность, охра — осмотр или чертёж, зелёная — очищено/изучено";
            UiKit.Show(_routeButton,picked);
            _routeButton.interactable=picked && s.Heart!=null;
            if (picked) UiKit.Set(_routeText,_play.SiteRoute.Selected==_selected.Value.Id ? "Убрать метку" :
                s.Heart==null ? "Сначала Сердце" : "Отметить");
        }
    }
}
