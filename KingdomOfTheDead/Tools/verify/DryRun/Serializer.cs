using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Kotd.DryRun
{
    /// <summary>
    /// Прогоняет собранный ассет через правила сериализации Unity: сохраняются только открытые поля известных типов,
    /// пустая ссылка на класс становится пустым объектом, null-строка — пустой строкой. Всё, что в игре держалось на несохраняемом, здесь пропадёт.
    /// </summary>
    static class Serializer
    {
        public static readonly List<string> Lost = new List<string>();

        public static T Copy<T>(T asset) where T : ScriptableObject
        {
            var copy = (T)Activator.CreateInstance(asset.GetType());
            copy.name = asset.name;
            Fields(asset, copy, asset.GetType().Name);
            return copy;
        }

        static bool Plain(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t.Namespace == "UnityEngine" && t.IsValueType || t == typeof(AnimationCurve) || t == typeof(Gradient) || typeof(UnityEngine.Object).IsAssignableFrom(t);
        static bool Known(Type t) => Plain(t) || t.IsDefined(typeof(SerializableAttribute), false) && !t.IsAbstract && !t.IsGenericType;
        static Type Element(Type t) => t.IsArray && t.GetArrayRank() == 1 ? t.GetElementType() : t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) ? t.GetGenericArguments()[0] : null;

        static void Fields(object from, object to, string where)
        {
            for (var type = from.GetType(); type != null && type != typeof(ScriptableObject) && type != typeof(object); type = type.BaseType)
                foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var value = f.GetValue(from);
                    bool open = (f.IsPublic || f.IsDefined(typeof(SerializeField))) && !f.IsInitOnly && !f.IsDefined(typeof(NonSerializedAttribute));
                    var element = Element(f.FieldType);
                    if (!open || !Known(element ?? f.FieldType))
                    {
                        if (value != null && !(value is ValueType v && v.Equals(Activator.CreateInstance(f.FieldType)))) Lost.Add($"{where}.{f.Name} ({f.FieldType.Name}) не сохраняется");
                        continue;
                    }
                    f.SetValue(to, element == null ? One(value, f.FieldType, where + "." + f.Name) : Many((IList)value, f.FieldType, element, where + "." + f.Name));
                }
        }

        static object One(object value, Type type, string where)
        {
            if (Plain(type)) return type == typeof(string) ? value ?? "" : value;
            var copy = Activator.CreateInstance(type);
            if (value != null) Fields(value, copy, where);
            return copy;
        }

        static object Many(IList value, Type type, Type element, string where)
        {
            int n = value?.Count ?? 0;
            var list = type.IsArray ? (IList)Array.CreateInstance(element, n) : (IList)Activator.CreateInstance(type);
            for (int i = 0; i < n; i++) { var v = One(value[i], element, $"{where}[{i}]"); if (type.IsArray) list[i] = v; else list.Add(v); }
            return list;
        }
    }
}
