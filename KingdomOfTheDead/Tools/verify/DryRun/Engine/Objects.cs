using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    // ---------------------------------------------------------------- атрибуты

    [AttributeUsage(AttributeTargets.Class)] public sealed class DefaultExecutionOrder : Attribute { public readonly int order; public DefaultExecutionOrder(int order) { this.order = order; } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class RequireComponent : Attribute { public readonly Type Type; public RequireComponent(Type type) { Type = type; } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DisallowMultipleComponent : Attribute { }
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string text) { } }
    public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }
    public sealed class SerializeField : Attribute { }

    public sealed class MissingReferenceException : Exception { public MissingReferenceException(string text) : base(text) { } }
    public sealed class MissingComponentException : Exception { public MissingComponentException(string text) : base(text) { } }

    [Flags] public enum HideFlags { None = 0, HideInHierarchy = 1, DontSave = 52, HideAndDontSave = 61 }

    // ---------------------------------------------------------------- Object

    public class Object
    {
        static int _next;
        internal readonly int Id = ++_next;
        internal bool Dead;
        string _name = "";
        public virtual string name { get { Alive(); return _name; } set { Alive(); _name = value; } }
        public HideFlags hideFlags { get; set; }

        /// <summary>Обращение к уничтоженному объекту в Unity — исключение, а не тишина.</summary>
        internal void Alive() { if (Dead) throw new MissingReferenceException($"Объект «{Label}» ({GetType().Name}) уже уничтожен, но к нему обращаются"); }

        public static void Destroy(Object o)
        {
            if (o == null) return;
            if (!Engine.Playing) { Debug.LogError("Destroy may not be called from edit mode! Use DestroyImmediate instead."); return; }
            if (o is Transform) { Debug.LogError($"Can't destroy Transform component of '{o._name}'. If you want to destroy the game object, please call 'Destroy' on the game object instead."); return; }
            Engine.Doomed.Add(o);
        }
        public static void DestroyImmediate(Object o) { if (o != null) o.Kill(); }

        internal virtual void Kill() { Dead = true; }

        public static T Instantiate<T>(T original, Transform parent) where T : Object
        {
            if (original == null) throw new ArgumentException("The Object you want to instantiate is null.");
            if (original is GameObject g) return (T)(Object)g.Copy(parent, true);
            throw new NotSupportedException("Instantiate " + typeof(T).Name);
        }

        static bool Gone(Object o) => o is null || o.Dead;
        public static bool operator ==(Object a, Object b) => Gone(a) ? Gone(b) : !Gone(b) && ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public static implicit operator bool(Object o) => !Gone(o);
        public override bool Equals(object o) => o is Object b ? this == b : Gone(this) && o is null;
        public override int GetHashCode() => Id;
        public override string ToString() => Dead ? "null" : $"{Label} ({GetType().Name})";
        internal virtual string Label => _name;
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject => (T)Activator.CreateInstance(typeof(T), true);
        public static ScriptableObject CreateInstance(Type type) => (ScriptableObject)Activator.CreateInstance(type, true);
    }

    // ---------------------------------------------------------------- компоненты

    public class Component : Object
    {
        internal GameObject Owner;
        internal override string Label => Owner is null ? "" : Owner.Label;
        /// <summary>У компонента нет своего имени: это имя объекта.</summary>
        public override string name { get { Alive(); return Owner.name; } set { Alive(); Owner.name = value; } }
        public GameObject gameObject { get { Alive(); return Owner; } }
        public Transform transform { get { Alive(); return Owner.transform; } }
        public string tag { get; set; } = "Untagged";
        public T GetComponent<T>() { Alive(); return Owner.GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool includeInactive = false) { Alive(); return Owner.GetComponentInChildren<T>(includeInactive); }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) { Alive(); return Owner.GetComponentsInChildren<T>(includeInactive); }
        /// <summary>Компонент встал на объект.</summary>
        internal virtual void Attached() { }
        /// <summary>Видимость объекта или самого компонента изменилась.</summary>
        internal virtual void Switched(bool on) { }
        internal override void Kill()
        {
            if (Dead) return;
            Owner.Parts.Remove(this);
            Detach();
        }
        internal void Detach()
        {
            if (Dead) return;
            if (Owner.activeInHierarchy) Switched(false);
            Gone();
            Dead = true;
        }
        internal virtual void Gone() { }
        internal virtual Component Twin(GameObject to, Dictionary<Transform, Transform> map)
        {
            var c = (Component)MemberwiseClone();
            c.Owner = to;
            return c;
        }
    }

    public class Behaviour : Component
    {
        bool _enabled = true;
        public bool enabled
        {
            get { Alive(); return _enabled; }
            set { Alive(); if (_enabled == value) return; _enabled = value; if (Owner != null && Owner.activeInHierarchy) Switched(value); }
        }
        public bool isActiveAndEnabled => !Dead && _enabled && Owner.activeInHierarchy;
    }

    public class YieldInstruction { }
    public sealed class WaitForEndOfFrame : YieldInstruction { }
    public class AsyncOperation : YieldInstruction { internal int Ready; public bool isDone => Engine.Frame >= Ready; }

    public sealed class Coroutine : YieldInstruction
    {
        internal MonoBehaviour Owner;
        internal readonly Stack<IEnumerator> Stack = new Stack<IEnumerator>();
        internal object Wait;
        internal bool Done;

        /// <summary>Шагает до следующей паузы. Вложенный перечислитель выполняется сразу, как в Unity.</summary>
        internal void Step()
        {
            while (!Done)
            {
                bool more;
                try { more = Stack.Peek().MoveNext(); }
                catch (Exception e) { Done = true; Debug.LogException(e); return; }
                if (!more) { Stack.Pop(); if (Stack.Count == 0) Done = true; continue; }
                Wait = Stack.Peek().Current;
                if (Wait is IEnumerator inner) { Stack.Push(inner); continue; }
                return;
            }
        }
        internal bool Ready(bool endOfFrame) => Wait is WaitForEndOfFrame ? endOfFrame : !endOfFrame && (Wait is not AsyncOperation a || a.isDone) && (Wait is not Coroutine c || c.Done);
    }

    public class MonoBehaviour : Behaviour
    {
        internal sealed class Calls
        {
            public Action<MonoBehaviour> Awake, OnEnable, Start, Update, LateUpdate, OnDisable, OnDestroy, OnApplicationQuit;
            public Action<MonoBehaviour, bool> OnApplicationPause;
            public int Order;
            static readonly Dictionary<Type, Calls> Known = new Dictionary<Type, Calls>();
            public static Calls Of(Type t)
            {
                if (Known.TryGetValue(t, out var c)) return c;
                MethodInfo Find(string name) { for (var k = t; k != typeof(MonoBehaviour); k = k.BaseType) { var m = k.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); if (m != null) return m; } return null; }
                Action<MonoBehaviour> Call(string name)
                {
                    var m = Find(name);
                    if (m == null) return null;
                    if (m.ReturnType == typeof(IEnumerator)) return b => b.StartCoroutine((IEnumerator)Run(m, b));
                    return b => Run(m, b);
                }
                var pause = Find("OnApplicationPause");
                return Known[t] = new Calls
                {
                    Awake = Call("Awake"), OnEnable = Call("OnEnable"), Start = Call("Start"), Update = Call("Update"), LateUpdate = Call("LateUpdate"), OnDisable = Call("OnDisable"),
                    OnDestroy = Call("OnDestroy"), OnApplicationQuit = Call("OnApplicationQuit"),
                    OnApplicationPause = pause == null ? null : (b, on) => Run(pause, b, on),
                    Order = t.GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0
                };
            }
            static object Run(MethodInfo m, MonoBehaviour b, params object[] args)
            {
                try { return m.Invoke(b, args); }
                catch (TargetInvocationException e) { Debug.LogException(e.InnerException); return null; }
            }
        }

        internal readonly Calls Call;
        internal bool Awoken, Started;
        internal readonly List<Coroutine> Routines = new List<Coroutine>();
        public MonoBehaviour() { Call = Calls.Of(GetType()); }

        internal override void Attached() { Engine.Behaviours.Add(this); if (Engine.Playing && Owner.activeInHierarchy) { Wake(); if (enabled) Switched(true); } }
        internal void Wake() { if (Awoken) return; Awoken = true; Call.Awake?.Invoke(this); }
        internal override void Switched(bool on) { if (!Engine.Playing) return; if (on) { Wake(); Call.OnEnable?.Invoke(this); } else if (Awoken) Call.OnDisable?.Invoke(this); }
        internal override void Gone() { if (Awoken) Call.OnDestroy?.Invoke(this); Engine.Behaviours.Remove(this); Routines.Clear(); }

        public Coroutine StartCoroutine(IEnumerator routine)
        {
            Alive();
            if (!Owner.activeInHierarchy) { Debug.LogError($"Coroutine couldn't be started because the game object '{Owner.name}' is inactive!"); return null; }
            var c = new Coroutine { Owner = this };
            c.Stack.Push(routine);
            c.Step();
            if (!c.Done) Routines.Add(c);
            return c;
        }
    }

    // ---------------------------------------------------------------- GameObject

    public sealed class GameObject : Object
    {
        internal readonly List<Component> Parts = new List<Component>();
        Transform _transform;
        bool _active = true;
        public int layer { get; set; }
        public Transform transform { get { Alive(); return _transform; } }
        public bool activeSelf { get { Alive(); return _active; } }
        public bool activeInHierarchy { get { if (Dead) return false; for (var t = _transform; t != null; t = t.Up) if (!t.Owner._active) return false; return !Prefab; } }
        /// <summary>Объекты из файлов проекта на сцену не попадают.</summary>
        internal bool Prefab { get { var t = _transform; while (t.Up != null) t = t.Up; return Engine.Prefabs.Contains(t.Owner); } }

        public GameObject(string name) : this(name, Array.Empty<Type>()) { }
        public GameObject(string name, params Type[] components)
        {
            this.name = name;
            bool rect = components.Any(NeedsRect);
            _transform = rect ? new RectTransform() : new Transform();
            _transform.Owner = this;
            Parts.Add(_transform);
            Engine.Roots.Add(_transform);
            foreach (var t in components) if (!typeof(Transform).IsAssignableFrom(t)) Add(t);
        }

        static bool NeedsRect(Type t) => t == typeof(RectTransform) || t.GetCustomAttributes<RequireComponent>(true).Any(a => a.Type != t && NeedsRect(a.Type));

        public T AddComponent<T>() where T : Component => (T)Add(typeof(T));

        internal Component Add(Type type)
        {
            Alive();
            if (type.IsAbstract) throw new InvalidOperationException("Нельзя добавить абстрактный компонент " + type.Name);
            if (NeedsRect(type) && _transform is not RectTransform)
            {
                // Unity меняет обычный Transform на RectTransform; ссылка на старый после этого мертва.
                var old = _transform;
                var r = new RectTransform { Owner = this };
                r.Take(old);
                Parts[Parts.IndexOf(old)] = _transform = r;
                old.Dead = true;
            }
            for (var k = type; k != typeof(Component); k = k.BaseType)
                if (k.GetCustomAttribute<DisallowMultipleComponent>(false) != null && Parts.Any(k.IsInstanceOfType))
                {
                    Debug.LogError($"Can't add '{type.Name}' to {name} because a '{Parts.First(k.IsInstanceOfType).GetType().Name}' is already added to the game object!");
                    return null;
                }
            foreach (var need in type.GetCustomAttributes<RequireComponent>(true))
                if (!typeof(Transform).IsAssignableFrom(need.Type) && !Parts.Any(need.Type.IsInstanceOfType)) Add(need.Type);
            var c = (Component)Activator.CreateInstance(type, true);
            c.Owner = this;
            Parts.Add(c);
            c.Attached();
            return c;
        }

        public T GetComponent<T>() { Alive(); foreach (var p in Parts) if (p is T t) return t; return default; }
        public T[] GetComponents<T>() { Alive(); return Parts.OfType<T>().ToArray(); }

        /// <summary>Без includeInactive Unity не смотрит на выключенные объекты, даже если выключен сам корень поиска.</summary>
        public T[] GetComponentsInChildren<T>(bool includeInactive = false)
        {
            Alive();
            var list = new List<T>();
            void Visit(Transform t)
            {
                if (!includeInactive && !(Prefab ? t.Owner._active : t.Owner.activeInHierarchy)) return;
                foreach (var p in t.Owner.Parts) if (p is T c) list.Add(c);
                foreach (var child in t.Children) Visit(child);
            }
            Visit(_transform);
            return list.ToArray();
        }
        public T GetComponentInChildren<T>(bool includeInactive = false) { var all = GetComponentsInChildren<T>(includeInactive); return all.Length > 0 ? all[0] : default; }

        public void SetActive(bool on)
        {
            Alive();
            if (_active == on) return;
            bool was = activeInHierarchy;
            if (!on && was) Tell(false);
            _active = on;
            if (on && activeInHierarchy) Tell(true);
        }

        void Tell(bool on)
        {
            foreach (var p in Parts.ToArray()) if (!p.Dead && (p is not Behaviour b || b.enabled || p is MonoBehaviour { Awoken: false })) { if (p is MonoBehaviour m && on && !m.enabled) m.Wake(); else p.Switched(on); }
            foreach (var c in _transform.Children.ToArray()) if (c.Owner._active) c.Owner.Tell(on);
        }

        internal override void Kill()
        {
            if (Dead) return;
            foreach (var c in _transform.Children.ToArray()) c.Owner.Kill();
            foreach (var p in Parts.ToArray()) if (p != _transform) p.Detach();
            if (_transform.Up != null) _transform.Up.Children.Remove(_transform); else Engine.Roots.Remove(_transform);
            _transform.Dead = Dead = true;
        }

        internal GameObject Copy(Transform parent, bool root)
        {
            var map = new Dictionary<Transform, Transform>();
            GameObject Clone(GameObject from, Transform to)
            {
                var g = new GameObject(from.name) { layer = from.layer };
                g._active = from._active;
                if (to != null) g._transform.SetParent(to, false);
                g._transform.localPosition = from._transform.localPosition;
                g._transform.localRotation = from._transform.localRotation;
                g._transform.localScale = from._transform.localScale;
                map[from._transform] = g._transform;
                foreach (var c in from._transform.Children) Clone(c.Owner, g._transform);
                return g;
            }
            var copy = Clone(this, parent);
            foreach (var kv in map)
                foreach (var p in kv.Key.Owner.Parts)
                    if (p is not Transform) { var t = p.Twin(kv.Value.Owner, map); kv.Value.Owner.Parts.Add(t); t.Attached(); }
            if (root) copy.name += "(Clone)";
            return copy;
        }
    }

    // ---------------------------------------------------------------- Transform

    public class Transform : Component, IEnumerable
    {
        internal Transform Up;
        internal readonly List<Transform> Children = new List<Transform>();
        Vector3 _position, _scale = Vector3.one;
        Quaternion _rotation = Quaternion.identity;

        internal void Take(Transform old)
        {
            Up = old.Up;
            if (Up != null) Up.Children[Up.Children.IndexOf(old)] = this; else Engine.Roots[Engine.Roots.IndexOf(old)] = this;
            foreach (var c in old.Children) { c.Up = this; Children.Add(c); }
            _position = old._position; _rotation = old._rotation; _scale = old._scale;
        }

        static void Sane(Vector3 v, string what) { if (!v.Finite) throw new ArgumentException($"{what}: не число ({v.x}, {v.y}, {v.z})"); }

        public virtual Vector3 localPosition { get { Alive(); return _position; } set { Alive(); Sane(value, "localPosition"); _position = value; } }
        public Quaternion localRotation { get { Alive(); return _rotation; } set { Alive(); Sane(new Vector3(value.x + value.w, value.y, value.z), "localRotation"); _rotation = value; } }
        public Vector3 localScale { get { Alive(); return _scale; } set { Alive(); Sane(value, "localScale"); _scale = value; } }
        public Transform parent { get { Alive(); return Up; } }
        public Transform root { get { Alive(); var t = this; while (t.Up != null) t = t.Up; return t; } }
        public int childCount => Children.Count;
        public Transform GetChild(int i) { Alive(); return Children[i]; }
        IEnumerator IEnumerable.GetEnumerator() => Children.GetEnumerator();

        public Matrix4x4 localToWorldMatrix { get { Alive(); var m = Matrix4x4.TRS(localPosition, _rotation, _scale); return Up != null ? Up.localToWorldMatrix * m : m; } }
        public Vector3 position
        {
            get { var m = localToWorldMatrix; return new Vector3(m.m03, m.m13, m.m23); }
            set { Sane(value, "position"); localPosition = Up != null ? Up.localToWorldMatrix.inverse.MultiplyPoint3x4(value) : value; }
        }
        public Quaternion rotation
        {
            get { Alive(); return Up != null ? Up.rotation * _rotation : _rotation; }
            set { localRotation = Up != null ? Quaternion.Inverse(Up.rotation) * value : value; }
        }
        public Vector3 lossyScale => Up != null ? Vector3.Scale(Up.lossyScale, _scale) : _scale;
        public Vector3 forward => rotation * Vector3.forward;
        public Vector3 right => rotation * Vector3.right;
        public void SetPositionAndRotation(Vector3 p, Quaternion r) { position = p; rotation = r; }
        public Vector3 TransformPoint(Vector3 p) => localToWorldMatrix.MultiplyPoint3x4(p);
        public Vector3 InverseTransformPoint(Vector3 p) => localToWorldMatrix.inverse.MultiplyPoint3x4(p);

        public void SetParent(Transform p, bool worldPositionStays)
        {
            Alive();
            p?.Alive();
            bool was = Owner.activeInHierarchy;
            Vector3 at = default; Quaternion turn = default;
            if (worldPositionStays) { at = position; turn = rotation; }
            if (Up != null) Up.Children.Remove(this); else Engine.Roots.Remove(this);
            Up = p;
            if (p != null) p.Children.Add(this); else Engine.Roots.Add(this);
            if (worldPositionStays) SetPositionAndRotation(at, turn);
            if (was && !Owner.activeInHierarchy) foreach (var c in Owner.GetComponentsInChildren<Component>(true)) c.Switched(false);
        }
        public void SetAsFirstSibling() { var list = Up != null ? Up.Children : Engine.Roots; list.Remove(this); list.Insert(0, this); }
        public void SetAsLastSibling() { var list = Up != null ? Up.Children : Engine.Roots; list.Remove(this); list.Add(this); }
        public bool IsChildOf(Transform t) { for (var k = this; k != null; k = k.Up) if (k == t) return true; return false; }
        public Transform Find(string name) { foreach (var c in Children) if (c.Owner.name == name) return c; return null; }
        internal override void Kill() => throw new InvalidOperationException("Can't destroy Transform component of '" + Owner.name + "'");
    }

    // ---------------------------------------------------------------- служебное

    public enum LogType { Error, Assert, Warning, Log, Exception }

    public static class Debug
    {
        public static void Log(object o) => Engine.Print(LogType.Log, o?.ToString(), "");
        public static void LogWarning(object o) => Engine.Print(LogType.Warning, o?.ToString(), "");
        public static void LogError(object o) => Engine.Print(LogType.Error, o?.ToString(), Environment.StackTrace);
        public static void LogException(Exception e) => Engine.Print(LogType.Exception, $"{e.GetType().Name}: {e.Message}", e.StackTrace);
    }

    public static class Application
    {
        public delegate void LogCallback(string condition, string stackTrace, LogType type);
        public static event LogCallback logMessageReceived;
        internal static void Tell(string text, string stack, LogType type) => logMessageReceived?.Invoke(text, stack, type);
        public static string persistentDataPath => Engine.DataPath;
        public static string version => UnityEditor.PlayerSettings.bundleVersion;
        public static string unityVersion => "6000.3.0f1 (сухой прогон)";
        public static bool isMobilePlatform => Engine.Mobile;
        public static bool isBatchMode => true;
        public static bool isPlaying => Engine.Playing;
        public static int targetFrameRate { get; set; } = -1;
        public static void Quit() => Quit(0);
        public static void Quit(int code) { Engine.Quit = code; }
    }

    public static class Time
    {
        public static float deltaTime => Engine.Delta * _scale;
        public static float unscaledDeltaTime => Engine.Delta;
        public static float time => Engine.Scaled;
        public static float unscaledTime => Engine.Real;
        public static float realtimeSinceStartup => Engine.Real;
        public static int frameCount => Engine.Frame;
        /// <summary>Не ноль — игра идёт равными шагами этой длины.</summary>
        public static float captureDeltaTime { get; set; }
        static float _scale = 1f;
        public static float timeScale { get => _scale; set { if (value < 0f || value > 100f) throw new ArgumentOutOfRangeException(nameof(timeScale)); _scale = value; } }
    }

    public static class Screen
    {
        public static int width { get; internal set; } = 2400;
        public static int height { get; internal set; } = 1080;
        public static Rect safeArea { get; internal set; } = new Rect(0f, 0f, 2400f, 1080f);
        public static int sleepTimeout { get; set; }
    }
    public static class SleepTimeout { public const int NeverSleep = -1; }

    public enum KeyCode { None, Escape, Space, LeftShift, LeftControl, A, C, D, E, F, H, Q, R, S, W }

    public static class Input
    {
        internal static readonly HashSet<KeyCode> Pressed = new HashSet<KeyCode>();
        public static bool multiTouchEnabled { get; set; }
        public static Vector3 mousePosition => default;
        public static bool GetKey(KeyCode k) => false;
        public static bool GetKeyDown(KeyCode k) => Pressed.Contains(k);
        public static bool GetKeyUp(KeyCode k) => false;
        public static bool GetMouseButton(int b) => false;
        public static bool GetMouseButtonDown(int b) => false;
    }

    public static class PlayerPrefs
    {
        static readonly Dictionary<string, object> Values = new Dictionary<string, object>();
        public static int GetInt(string key, int fallback = 0) => Values.TryGetValue(key, out var v) ? (int)v : fallback;
        public static float GetFloat(string key, float fallback = 0f) => Values.TryGetValue(key, out var v) ? (float)v : fallback;
        public static void SetInt(string key, int v) => Values[key] = v;
        public static void SetFloat(string key, float v) => Values[key] = v;
        public static void DeleteKey(string key) => Values.Remove(key);
        public static void Save() { }
    }

    public static class SystemInfo
    {
        public static string deviceModel => "сухой прогон";
        public static string graphicsDeviceName => "нет видеокарты";
        public static Rendering.GraphicsDeviceType graphicsDeviceType => Rendering.GraphicsDeviceType.Null;
        public static int graphicsMemorySize => 2048;
        public static int systemMemorySize => 4096;
        public static int processorCount => 8;
        public static string operatingSystem => Environment.OSVersion.ToString();
    }

    public class TextAsset : Object
    {
        internal byte[] Data;
        public byte[] bytes { get { Alive(); return (byte[])Data.Clone(); } }
        public string text { get { Alive(); return new System.IO.StreamReader(new System.IO.MemoryStream(Data), System.Text.Encoding.UTF8).ReadToEnd(); } }
    }

    namespace Profiling { public static class Profiler { public static long GetTotalAllocatedMemoryLong() => GC.GetTotalMemory(false); } }
    namespace SceneManagement { public struct Scene { internal string Name; } }
}
