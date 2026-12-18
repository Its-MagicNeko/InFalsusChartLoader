using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>IL2CPP runtime layout metrics, static field access, and PE direct-call checks.</summary>
    internal static unsafe class RuntimeOffsets
    {
        private static int _objectHeader = -1;
        private static int _arrayDataOffset = -1;

        private static readonly Dictionary<IntPtr, (int items, int size)> ListCache = new();
        private static readonly Dictionary<IntPtr, int> DictCountCache = new();
        private static readonly Dictionary<IntPtr, (int size, int ptr, int len)> SpanCache = new();

        internal static int ObjectHeader
        {
            get
            {
                if (_objectHeader >= 0) return _objectHeader;
                if (!InteropTypeIndex.Resolve("System.Byte", out IntPtr byteClass)) return -1;
                byte zero = 0;
                IntPtr boxed = IL2CPP.il2cpp_value_box(byteClass, (IntPtr)(&zero));
                IntPtr unboxed = IL2CPP.il2cpp_object_unbox(boxed);
                return _objectHeader = (int)(unboxed.ToInt64() - boxed.ToInt64());
            }
        }

        internal static int BoxedData => ObjectHeader;

        internal static int ArrayDataOffset
        {
            get
            {
                if (_arrayDataOffset >= 0) return _arrayDataOffset;
                if (!InteropTypeIndex.Resolve("System.Byte", out IntPtr byteClass)) return -1;
                IntPtr arr = IL2CPP.il2cpp_array_new(byteClass, 1);
                return _arrayDataOffset = (int)(IL2CPP.il2cpp_object_get_size(arr) -
                                                IL2CPP.il2cpp_array_get_byte_length(arr));
            }
        }

        internal static int ArrayLength(IntPtr array) =>
            Memory.LooksLikeObject(array) ? (int)IL2CPP.il2cpp_array_length(array) : 0;

        internal static int ValueSize(IntPtr klass)
        {
            if (klass == IntPtr.Zero || !IL2CPP.il2cpp_class_is_valuetype(klass)) return -1;
            uint align = 0;
            return IL2CPP.il2cpp_class_value_size(klass, ref align);
        }

        internal static int FieldOffset(IntPtr klass, IntPtr field)
        {
            if (klass == IntPtr.Zero || field == IntPtr.Zero) return -1;
            int raw = (int)IL2CPP.il2cpp_field_get_offset(field);
            return IL2CPP.il2cpp_class_is_valuetype(klass) ? raw - ObjectHeader : raw;
        }

        internal static IntPtr ReadStaticPtr(IntPtr field)
        {
            if (field == IntPtr.Zero) return IntPtr.Zero;
            IntPtr value = IntPtr.Zero;
            IL2CPP.il2cpp_field_static_get_value(field, &value);
            return value;
        }

        internal static void ReadStaticBytes(IntPtr field, void* destination)
        {
            if (field == IntPtr.Zero || destination == null) return;
            IL2CPP.il2cpp_field_static_get_value(field, destination);
        }

        internal static int EnumValue(IntPtr enumClass, string memberName)
        {
            if (enumClass == IntPtr.Zero || !IL2CPP.il2cpp_class_is_enum(enumClass)) return -1;
            IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(enumClass, memberName);
            if (field == IntPtr.Zero) return -1;
            long value = 0;
            IL2CPP.il2cpp_field_static_get_value(field, &value);
            return (int)value;
        }

        internal static bool TryListFields(IntPtr list, out int itemsOffset, out int sizeOffset)
        {
            itemsOffset = -1;
            sizeOffset = -1;
            if (!Memory.LooksLikeObject(list)) return false;

            IntPtr klass = IL2CPP.il2cpp_object_get_class(list);
            if (klass == IntPtr.Zero) return false;

            if (ListCache.TryGetValue(klass, out var cached))
            {
                itemsOffset = cached.items;
                sizeOffset = cached.size;
                return itemsOffset >= 0 && sizeOffset >= 0;
            }

            IntPtr itemsField = IL2CPP.il2cpp_class_get_field_from_name(klass, "_items");
            IntPtr sizeField = IL2CPP.il2cpp_class_get_field_from_name(klass, "_size");
            itemsOffset = itemsField == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(itemsField);
            sizeOffset = sizeField == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(sizeField);
            ListCache[klass] = (itemsOffset, sizeOffset);
            return itemsOffset >= 0 && sizeOffset >= 0;
        }

        internal static int CollectionCount(IntPtr collection)
        {
            if (!Memory.LooksLikeObject(collection)) return -1;
            IntPtr klass = IL2CPP.il2cpp_object_get_class(collection);
            if (klass == IntPtr.Zero) return -1;

            if (!DictCountCache.TryGetValue(klass, out int offset))
            {
                IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(klass, "_count");
                offset = field == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(field);
                DictCountCache[klass] = offset;
            }

            return offset >= 0 ? Memory.I32(collection + offset) : -1;
        }

        internal static bool TrySpanLayout(IntPtr spanClass, out int size, out int ptrOffset, out int lengthOffset)
        {
            size = -1;
            ptrOffset = -1;
            lengthOffset = -1;
            if (spanClass == IntPtr.Zero) return false;

            if (SpanCache.TryGetValue(spanClass, out var cached))
            {
                size = cached.size;
                ptrOffset = cached.ptr;
                lengthOffset = cached.len;
                return size > 0 && ptrOffset >= 0 && lengthOffset >= 0;
            }

            size = ValueSize(spanClass);
            ptrOffset = FieldOffset(spanClass, IL2CPP.il2cpp_class_get_field_from_name(spanClass, "_pointer"));
            lengthOffset = FieldOffset(spanClass, IL2CPP.il2cpp_class_get_field_from_name(spanClass, "_length"));
            SpanCache[spanClass] = (size, ptrOffset, lengthOffset);
            return size > 0 && ptrOffset >= 0 && lengthOffset >= 0;
        }
    }

    /// <summary>Exact x64 PE exception-table function bounds and direct-call checks.</summary>
    internal static unsafe class PeCalls
    {
        private static IntPtr _imageBase;
        private static uint _pdataRva;
        private static int _pdataCount;
        private static bool _initialized;

        private static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            _imageBase = GameAssembly.Base;
            if (_imageBase == IntPtr.Zero) return;

            byte* b = (byte*)_imageBase;
            if (*(ushort*)b != 0x5A4D) return;
            int peOffset = *(int*)(b + 0x3C);
            byte* pe = b + peOffset;
            if (*(uint*)pe != 0x00004550) return;

            byte* opt = pe + 24;
            if (*(ushort*)opt != 0x20B) return;

            byte* excDir = opt + 112 + 3 * 8;
            _pdataRva = *(uint*)excDir;
            uint excSize = *(uint*)(excDir + 4);
            _pdataCount = (int)(excSize / 12);
        }

        internal static bool Calls(IntPtr callerAddress, IntPtr targetAddress)
        {
            if (callerAddress == IntPtr.Zero || targetAddress == IntPtr.Zero) return false;
            if (!TryRange(callerAddress, out uint beginRva, out uint endRva)) return false;

            long baseAddr = _imageBase.ToInt64();
            long targetRva = targetAddress.ToInt64() - baseAddr;
            if (targetRva <= 0) return false;

            byte* basePtr = (byte*)_imageBase;
            for (uint rva = beginRva; rva + 5 <= endRva; rva++)
            {
                byte op = basePtr[rva];
                if (op != 0xE8 && op != 0xE9) continue;
                int rel = *(int*)(basePtr + rva + 1);
                if (rva + 5L + rel == targetRva) return true;
            }

            return false;
        }

        private static bool TryRange(IntPtr functionAddress, out uint beginRva, out uint endRva)
        {
            beginRva = 0;
            endRva = 0;
            Init();
            if (_pdataCount <= 0 || _imageBase == IntPtr.Zero) return false;

            long rvaLong = functionAddress.ToInt64() - _imageBase.ToInt64();
            if (rvaLong <= 0 || rvaLong > uint.MaxValue) return false;
            uint rva = (uint)rvaLong;

            uint* entries = (uint*)((byte*)_imageBase + _pdataRva);
            int lo = 0;
            int hi = _pdataCount - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                uint* e = entries + mid * 3;
                uint begin = e[0];
                uint end = e[1];
                if (rva < begin) hi = mid - 1;
                else if (rva >= end) lo = mid + 1;
                else
                {
                    beginRva = begin;
                    endRva = end;
                    return true;
                }
            }

            return false;
        }
    }
}
