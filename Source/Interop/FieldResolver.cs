using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Resolves a game field's offset or enum value by name.</summary>
    internal static unsafe class FieldResolver
    {
        private static int _asked;
        private static int _unresolved;

        private static readonly Dictionary<string, int> Measured = new(StringComparer.Ordinal);
        private static readonly Dictionary<(string, string), int> FieldCache = new();
        private static readonly Dictionary<string, int> ValueSizeCache = new(StringComparer.Ordinal);

        /// <summary>Resolution count summary for startup diagnostics.</summary>
        internal static string Stats() =>
            $"offsets asked={_asked} unresolved={_unresolved}";

        /// <summary>A field's offset by name, or -1 when missing.</summary>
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

        /// <summary>A field's offset by name, or -1 when optional and absent.</summary>
        internal static int Lookup(string typeName, string fieldName) =>
            TryField(typeName, fieldName, out int offset) ? offset : -1;

        /// <summary>An enum member's value by name, or -1 when missing.</summary>
        internal static int EnumValue(string typeName, string memberName)
        {
            if (!InteropTypeIndex.Resolve(typeName, out IntPtr klass) ||
                !IL2CPP.il2cpp_class_is_enum(klass))
            {
                _unresolved++;
                Diagnostics.Error($"{typeName}.{memberName}: no enum member by that name in this build");
                return -1;
            }

            try
            {
                int value = RuntimeOffsets.EnumValue(klass, memberName);
                if (value < 0 && IL2CPP.il2cpp_class_get_field_from_name(klass, memberName) == IntPtr.Zero)
                {
                    _unresolved++;
                    Diagnostics.Error($"{typeName}.{memberName}: no enum member by that name in this build");
                    return -1;
                }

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
                    uint length = IL2CPP.il2cpp_array_length(array);
                    uint bytes = length == 0 ? 0 : IL2CPP.il2cpp_array_get_byte_length(array);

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

        /// <summary>Field offset on a class, or -1.</summary>
        internal static int FieldOn(IntPtr klass, string fieldName)
        {
            if (klass == IntPtr.Zero) return -1;
            IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(klass, fieldName);
            return RuntimeOffsets.FieldOffset(klass, field);
        }

        /// <summary>The unboxed size of a value type, or -1 when unavailable.</summary>
        internal static int ValueSize(string typeName)
        {
            if (ValueSizeCache.TryGetValue(typeName, out int cached)) return cached;

            IntPtr klass = ClassPointer(typeName);
            int size = RuntimeOffsets.ValueSize(klass);
            if (size <= 0) return -1;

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

                IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(klass, fieldName);
                if (field == IntPtr.Zero)
                {
                    FieldCache[key] = -1;
                    return false;
                }

                offset = RuntimeOffsets.FieldOffset(klass, field);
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
