using System;
using System.Collections.Generic;

namespace InFalsusChartLoader
{
    /// <summary>Resolves a game field's offset by name.</summary>
    internal static unsafe class FieldResolver
    {
        /// <summary>The class and monitor pointers every IL2CPP object starts with.</summary>
        private const int ObjectHeader = Offsets.Runtime.ObjectHeader;

        private static int _asked;
        private static int _unresolved;

        private static readonly Dictionary<string, int> Measured = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<(string, string), int> FieldCache = new Dictionary<(string, string), int>();
        private static readonly Dictionary<string, int> ValueSizeCache = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The line a Release build carries: how many names this mod reads by were answered.</summary>
        internal static string Stats() =>
            $"offsets asked={_asked} unresolved={_unresolved}";

        /// <summary>A field's offset by name, or -1 when the name cannot be resolved.</summary>
        internal static int Field(string typeName, string fieldName)
        {
            if (!TryField(typeName, fieldName, out int offset))
            {
                _unresolved++;
                Diagnostics.Error($"{typeName}.{fieldName}: no field by that name in this build");
                return -1;
            }

            _asked++;
            return offset;
        }

        /// <summary>A field's offset by name, or -1 when it may not exist.</summary>
        internal static int Lookup(string typeName, string fieldName) =>
            TryField(typeName, fieldName, out int offset) ? offset : -1;

        /// <summary>An enum member's value by name, or -1 when it cannot be resolved.</summary>
        internal static int EnumValue(string typeName, string memberName)
        {
            if (!InteropTypeIndex.Resolve(typeName, out IntPtr klass) ||
                !Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_enum(klass))
            {
                _unresolved++;
                Diagnostics.Error($"{typeName}.{memberName}: no enum member by that name in this build");
                return -1;
            }

            try
            {
                IntPtr field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, memberName);
                if (field == IntPtr.Zero)
                {
                    _unresolved++;
                    Diagnostics.Error($"{typeName}.{memberName}: no enum member by that name in this build");
                    return -1;
                }

                int value = 0;
                Il2CppInterop.Runtime.IL2CPP.il2cpp_field_static_get_value(field, &value);
                _asked++;
                return value;
            }
            catch (Exception e)
            {
                _unresolved++;
                Diagnostics.Warn($"{typeName}.{memberName} could not be read: {Diagnostics.Describe(e)}");
                Diagnostics.Error($"{typeName}.{memberName}: no enum member by that name in this build");
                return -1;
            }
        }

        /// <summary>The element size of an IL2CPP array, or -1 when it cannot be read.</summary>
        internal static int ElementSize(IntPtr array, string label)
        {
            if (Measured.TryGetValue(label, out int known)) return known;

            string why = null;
            try
            {
                if (Memory.LooksLikeObject(array))
                {
                    uint length = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_length(array);
                    uint bytes = length == 0
                        ? 0
                        : Il2CppInterop.Runtime.IL2CPP.il2cpp_array_get_byte_length(array);

                    if (length > 0 && length <= 1_000_000 && bytes > 0 && bytes % length == 0)
                    {
                        int size = (int)(bytes / length);
                        Measured[label] = size;
                        _asked++;
                        return size;
                    }

                    why = $"the array holds {length} element(s) in {bytes} byte(s)";
                }
                else
                {
                    why = "there is no array to measure";
                }
            }
            catch (Exception e)
            {
                why = Diagnostics.Describe(e);
            }

            _unresolved++;
            Diagnostics.Error($"{label} could not be measured off the live arrays in this build: {why}");
            return -1;
        }

        /// <summary>The class pointer for a game type.</summary>
        internal static IntPtr ClassPointer(string typeName) =>
            InteropTypeIndex.Resolve(typeName, out IntPtr klass) ? klass : IntPtr.Zero;

        /// <summary>A class's statics block.</summary>
        internal static IntPtr Statics(IntPtr klass)
        {
            if (!Memory.LooksLikeObject(klass)) return IntPtr.Zero;
            return Memory.Ptr(klass + Offsets.Runtime.ClassStatics);
        }

        /// <summary>Field offset on a class, or -1.</summary>
        internal static int FieldOn(IntPtr klass, string fieldName)
        {
            if (klass == IntPtr.Zero) return -1;
            IntPtr field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, fieldName);
            return field == IntPtr.Zero ? -1 : (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field);
        }

        /// <summary>The size of a value type, or -1 when it cannot be resolved.</summary>
        internal static int ValueSize(string typeName)
        {
            if (ValueSizeCache.TryGetValue(typeName, out int cached)) return cached;

            IntPtr klass = ClassPointer(typeName);
            if (klass == IntPtr.Zero || !Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_valuetype(klass)) return -1;

            long boxed = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_instance_size(klass);
            if (boxed <= ObjectHeader) return -1;

            int size = (int)(boxed - ObjectHeader);
            ValueSizeCache[typeName] = size;
            return size;
        }

        private static bool TryField(string typeName, string fieldName, out int offset)
        {
            var key = (typeName, fieldName);
            if (FieldCache.TryGetValue(key, out offset)) return offset >= 0;

            offset = 0;

            try
            {
                if (!InteropTypeIndex.Resolve(typeName, out IntPtr klass)) return false;

                IntPtr field = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_field_from_name(klass, fieldName);
                if (field == IntPtr.Zero)
                {
                    FieldCache[key] = -1;
                    return false;
                }

                offset = (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field) -
                         (Il2CppInterop.Runtime.IL2CPP.il2cpp_class_is_valuetype(klass) ? ObjectHeader : 0);
                FieldCache[key] = offset;
                return true;
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"{typeName}.{fieldName} could not be resolved: {Diagnostics.Describe(e)}");
            }

            return false;
        }
    }
}
