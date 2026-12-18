using System;
using System.Collections.Generic;

namespace InFalsusChartLoader
{
    /// <summary>Class lookup by name and full class list.</summary>
    internal static unsafe class InteropTypeIndex
    {
        private static Dictionary<string, IntPtr> _lookup;
        private static IntPtr[] _all;

        /// <summary>All IL2CPP classes across loaded images.</summary>
        internal static IntPtr[] AllClasses
        {
            get
            {
                Build();
                return _all;
            }
        }

        /// <summary>Resolves a class by name.</summary>
        internal static bool Resolve(string typeName, out IntPtr klass)
        {
            Build();

            if (!_lookup.TryGetValue(typeName, out klass) || klass == IntPtr.Zero)
            {
                Diagnostics.Error($"{typeName}: no single class to ask in this build");
                return false;
            }

            return true;
        }

        /// <summary>Resolves a class by name without logging an error on miss.</summary>
        internal static IntPtr ResolveOptional(string typeName)
        {
            Build();
            return _lookup.TryGetValue(typeName, out IntPtr klass) ? klass : IntPtr.Zero;
        }

        private static void Build()
        {
            if (_lookup != null) return;

            var lookup = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
            var all = new List<IntPtr>(16384);

            IntPtr domain = Il2CppInterop.Runtime.IL2CPP.il2cpp_domain_get();
            uint assemblyCount = 0;
            IntPtr* assemblies = Il2CppInterop.Runtime.IL2CPP.il2cpp_domain_get_assemblies(domain, ref assemblyCount);

            for (uint a = 0; a < assemblyCount; a++)
            {
                IntPtr image = Il2CppInterop.Runtime.IL2CPP.il2cpp_assembly_get_image(assemblies[a]);
                if (image == IntPtr.Zero) continue;

                uint classCount = Il2CppInterop.Runtime.IL2CPP.il2cpp_image_get_class_count(image);
                for (uint i = 0; i < classCount; i++)
                {
                    IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_image_get_class(image, i);
                    if (klass == IntPtr.Zero) continue;

                    string name = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(klass);
                    if (string.IsNullOrEmpty(name)) continue;

                    all.Add(klass);
                    AddLookup(lookup, name, klass);

                    IntPtr declaring = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_declaring_type(klass);
                    if (declaring != IntPtr.Zero)
                    {
                        string parentName = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(declaring);
                        if (!string.IsNullOrEmpty(parentName))
                            AddLookup(lookup, parentName + "." + name, klass);
                    }

                    AddLookup(lookup, FullName(klass, name, declaring), klass);
                }
            }

#if DEBUG
            Diagnostics.Info($"indexed {all.Count} interop types");
#endif
            _all = all.ToArray();
            _lookup = lookup;
        }

        private static string FullName(IntPtr klass, string name, IntPtr declaring)
        {
            if (declaring != IntPtr.Zero)
            {
                string parentName = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(declaring);
                IntPtr grand = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_declaring_type(declaring);
                return FullName(declaring, parentName, grand) + "." + name;
            }

            string ns = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_namespace_(klass);
            return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
        }

        private static void AddLookup(Dictionary<string, IntPtr> lookup, string key, IntPtr klass) =>
            lookup[key] = lookup.TryGetValue(key, out IntPtr existing) && existing != klass ? IntPtr.Zero : klass;
    }
}
