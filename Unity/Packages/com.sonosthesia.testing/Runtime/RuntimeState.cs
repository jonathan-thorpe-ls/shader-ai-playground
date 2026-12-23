using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Sonosthesia.Testing
{
    /// <summary>
    /// The private fields of components that a script reload would carry over without anyone
    /// having asked. When scripts are reloaded, Unity serializes the private fields of a live
    /// component too, those whose type it can serialize, and loses the others: a count comes back
    /// beside an array that was rebuilt empty. Such a field is marked <c>[NonSerialized]</c>, or
    /// <c>[SerializeField]</c> if it is to be kept.
    /// </summary>
    public static class RuntimeState
    {
        private const BindingFlags Declared =
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;

        /// <summary>Each such field of the components and assets an assembly declares, as "Type.field".</summary>
        public static List<string> CarriedOver(Assembly assembly)
        {
            List<string> found = new();
            foreach (Type type in assembly.GetTypes())
            {
                if (!typeof(MonoBehaviour).IsAssignableFrom(type) && !typeof(ScriptableObject).IsAssignableFrom(type)) continue;
                foreach (FieldInfo field in type.GetFields(Declared))
                    if (IsCarriedOver(field))
                        found.Add($"{type.Name}.{field.Name}");
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        public static bool IsCarriedOver(FieldInfo field) =>
            !field.IsPublic && !field.IsInitOnly && !field.IsNotSerialized &&
            field.Name[0] != '<' && // the field behind an automatic property
            !field.IsDefined(typeof(SerializeField), true) &&
            !field.IsDefined(typeof(SerializeReference), true) &&
            CanSerialize(field.FieldType, true);

        private static bool CanSerialize(Type type, bool collections)
        {
            if (type.IsArray)
                return collections && type.GetArrayRank() == 1 && CanSerialize(type.GetElementType(), false);
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                return collections && CanSerialize(type.GetGenericArguments()[0], false);
            if (type.IsPrimitive) return type != typeof(IntPtr) && type != typeof(UIntPtr);
            if (type.IsEnum || type == typeof(string)) return true;
            if (typeof(UnityEngine.Object).IsAssignableFrom(type)) return true;
            if (type.IsInterface || type.IsAbstract || typeof(Delegate).IsAssignableFrom(type)) return false;
            if (type.IsValueType && type.Namespace == "UnityEngine")
                return type.Name is "Vector2" or "Vector3" or "Vector4" or "Vector2Int" or "Vector3Int" or "Quaternion" or
                    "Color" or "Color32" or "Matrix4x4" or "Rect" or "RectInt" or "Bounds" or "BoundsInt" or "LayerMask";
            string assembly = type.Assembly.GetName().Name;
            if (assembly == "mscorlib" || assembly.StartsWith("System", StringComparison.Ordinal) || assembly == "netstandard") return false;
            return type.IsSerializable;
        }
    }
}
