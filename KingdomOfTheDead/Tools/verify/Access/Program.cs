using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// dotnet run --project Tools/verify/Access -- <Kotd.Runtime.dll> [ещё сборки]
// Печатает: закрытые типы и методы (ошибка), защищённые (можно только из наследника) и то, чего в версии 2021.1 ещё не было.
static class Program
{
    sealed class Names : ISignatureTypeProvider<string, object>
    {
        public static string Full(MetadataReader r, TypeReferenceHandle h)
        {
            var t = r.GetTypeReference(h);
            string name = r.GetString(t.Name);
            if (t.ResolutionScope.Kind == HandleKind.TypeReference) return Full(r, (TypeReferenceHandle)t.ResolutionScope) + "/" + name;
            string space = r.GetString(t.Namespace);
            return space.Length > 0 ? space + "." + name : name;
        }
        public static string Full(MetadataReader r, TypeDefinitionHandle h)
        {
            var t = r.GetTypeDefinition(h);
            string name = r.GetString(t.Name);
            if (!t.GetDeclaringType().IsNil) return Full(r, t.GetDeclaringType()) + "/" + name;
            string space = r.GetString(t.Namespace);
            return space.Length > 0 ? space + "." + name : name;
        }
        public string GetPrimitiveType(PrimitiveTypeCode c) => c.ToString();
        public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte raw) => Full(r, h);
        public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte raw) => Full(r, h);
        public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte raw) => r.GetTypeSpecification(h).DecodeSignature(this, c);
        public string GetArrayType(string e, ArrayShape s) => e + "[,]";
        public string GetByReferenceType(string e) => e + "&";
        public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
        public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
        public string GetGenericMethodParameter(object c, int i) => "!!" + i;
        public string GetGenericTypeParameter(object c, int i) => "!" + i;
        public string GetModifiedType(string m, string u, bool req) => u;
        public string GetPinnedType(string e) => e;
        public string GetPointerType(string e) => e + "*";
        public string GetSZArrayType(string e) => e + "[]";
    }

    static readonly Names Provider = new Names();
    static readonly Dictionary<string, (MetadataReader Reader, TypeDefinitionHandle Handle)> Types = new();

    static MetadataReader Open(string path) => new PEReader(ImmutableArray.Create(File.ReadAllBytes(path))).GetMetadataReader();

    static string Signature(MethodSignature<string> s) => $"{s.ReturnType}({string.Join(",", s.ParameterTypes)})";

    static bool Hidden(TypeAttributes a)
    {
        var v = a & TypeAttributes.VisibilityMask;
        return v != TypeAttributes.Public && v != TypeAttributes.NestedPublic;
    }

    static int Main(string[] args)
    {
        string sdk = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "Sdk").Value;
        foreach (string dll in new[] { "UnityEngine.dll", "UnityEditor.dll" })
        {
            var r = Open(Path.Combine(sdk, dll));
            foreach (var h in r.TypeDefinitions) Types[Names.Full(r, h)] = (r, h);
        }
        var closed = new SortedSet<string>();
        var guarded = new SortedSet<string>();
        var newer = new SortedSet<string>();
        int seen = 0;
        foreach (string path in args)
        {
            var r = Open(path);
            string Scope(TypeReferenceHandle h)
            {
                var t = r.GetTypeReference(h);
                return t.ResolutionScope.Kind == HandleKind.TypeReference ? Scope((TypeReferenceHandle)t.ResolutionScope)
                    : t.ResolutionScope.Kind == HandleKind.AssemblyReference ? r.GetString(r.GetAssemblyReference((AssemblyReferenceHandle)t.ResolutionScope).Name) : "";
            }
            bool Ours(string assembly) => assembly == "UnityEngine" || assembly == "UnityEditor" || assembly.StartsWith("UnityEngine.") && assembly != "UnityEngine.UI";
            foreach (var h in r.TypeReferences)
            {
                if (!Ours(Scope(h))) continue;
                seen++;
                string name = Names.Full(r, h);
                if (!Types.TryGetValue(name, out var t)) newer.Add("тип " + name);
                else if (Hidden(t.Reader.GetTypeDefinition(t.Handle).Attributes)) closed.Add("тип " + name);
            }
            foreach (var h in r.MemberReferences)
            {
                var m = r.GetMemberReference(h);
                TypeReferenceHandle parent;
                if (m.Parent.Kind == HandleKind.TypeReference) parent = (TypeReferenceHandle)m.Parent;
                else continue; // обобщённые типы движка в игре не наследуются и закрытых членов не имеют
                if (!Ours(Scope(parent))) continue;
                seen++;
                string type = Names.Full(r, parent), member = r.GetString(m.Name);
                if (!Types.TryGetValue(type, out var t)) continue;
                bool field = m.GetKind() == MemberReferenceKind.Field;
                string want = field ? m.DecodeFieldSignature(Provider, null) : Signature(m.DecodeMethodSignature(Provider, null));
                string label = $"{type}.{member} {want}";
                bool found = false;
                var holder = t;
                // Член может быть объявлен в базовом типе.
                while (!found)
                {
                    var def = holder.Reader.GetTypeDefinition(holder.Handle);
                    if (field)
                    {
                        foreach (var fh in def.GetFields())
                        {
                            var f = holder.Reader.GetFieldDefinition(fh);
                            if (holder.Reader.GetString(f.Name) != member) continue;
                            found = true;
                            var a = f.Attributes & FieldAttributes.FieldAccessMask;
                            if (a == FieldAttributes.Family || a == FieldAttributes.FamORAssem) guarded.Add(label); else if (a != FieldAttributes.Public) closed.Add(label);
                        }
                    }
                    else
                    {
                        foreach (var mh in def.GetMethods())
                        {
                            var d = holder.Reader.GetMethodDefinition(mh);
                            if (holder.Reader.GetString(d.Name) != member || Signature(d.DecodeSignature(Provider, null)) != want) continue;
                            found = true;
                            var a = d.Attributes & MethodAttributes.MemberAccessMask;
                            if (a == MethodAttributes.Family || a == MethodAttributes.FamORAssem) guarded.Add(label); else if (a != MethodAttributes.Public) closed.Add(label);
                            break;
                        }
                    }
                    if (found || def.BaseType.IsNil) break;
                    string up = def.BaseType.Kind == HandleKind.TypeDefinition ? Names.Full(holder.Reader, (TypeDefinitionHandle)def.BaseType)
                        : def.BaseType.Kind == HandleKind.TypeReference ? Names.Full(holder.Reader, (TypeReferenceHandle)def.BaseType) : "";
                    if (!Types.TryGetValue(up, out holder)) break;
                }
                if (!found) newer.Add(label);
            }
        }
        void Print(string title, SortedSet<string> set) { Console.WriteLine($"{title}: {set.Count}"); foreach (string s in set) Console.WriteLine("  " + s); }
        Console.WriteLine($"Проверено обращений к Unity: {seen}");
        Print("ЗАКРЫТО, в настоящей Unity не соберётся", closed);
        Print("Защищено, допустимо только в наследнике", guarded);
        Print("Нет в 2021.1 или другая подпись, сверить отдельно", newer);
        return closed.Count > 0 ? 1 : 0;
    }
}
