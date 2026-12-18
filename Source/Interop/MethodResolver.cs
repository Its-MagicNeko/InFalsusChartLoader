using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Finds the native entry point and MethodInfo of an IL2CPP method.</summary>
    internal static unsafe class MethodResolver
    {
        private static readonly Dictionary<(string, string, int), IntPtr> MethodInfoCache = new();

        /// <summary>MethodInfo on a class, or zero.</summary>
        internal static IntPtr MethodOn(IntPtr klass, string methodName, int parameters = -1) =>
            klass == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_get_method_from_name(klass, methodName, parameters);

        /// <summary>Native code address from a MethodInfo, inflating generic definitions when needed.</summary>
        internal static IntPtr CodeOf(IntPtr klass, IntPtr method, string label)
        {
            if (method == IntPtr.Zero) return IntPtr.Zero;

            if (IL2CPP.il2cpp_method_is_generic(method) && !IL2CPP.il2cpp_method_is_inflated(method))
            {
                IntPtr inflated = InflatedMethod(klass, method, label, IntPtr.Zero);
                return inflated == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)inflated;
            }

            return *(IntPtr*)method;
        }

        /// <summary>The runtime's MethodInfo for a method, or zero.</summary>
        internal static IntPtr MethodInfoOf(string typeName, string methodName, int parameters = -1)
        {
            var key = (typeName, methodName, parameters);
            if (MethodInfoCache.TryGetValue(key, out IntPtr cached)) return cached;

            IntPtr klass = FieldResolver.ClassPointer(typeName);
            if (klass == IntPtr.Zero) return IntPtr.Zero;

            IL2CPP.il2cpp_runtime_class_init(klass);
            IntPtr info = IL2CPP.il2cpp_class_get_method_from_name(klass, methodName, parameters);
            if (info != IntPtr.Zero) MethodInfoCache[key] = info;
            return info;
        }

#if DEBUG
        /// <summary>A method's native address reached through the runtime, inflating generics.</summary>
        internal static IntPtr ByRuntime(string typeName, string methodName)
        {
            IntPtr klass = FieldResolver.ClassPointer(typeName);
            if (klass == IntPtr.Zero) return IntPtr.Zero;

            IntPtr matched = MethodInfoOf(typeName, methodName);
            IntPtr code = CodeOf(klass, matched, $"{typeName}.{methodName}");
            if (code != IntPtr.Zero)
            {
                Diagnostics.Info($"{typeName}.{methodName} -> 0x{code.ToInt64():X}");
                return code;
            }

            Diagnostics.Error($"{typeName}.{methodName}: method not found");
            return IntPtr.Zero;
        }
#endif

        /// <summary>The native MethodInfo of a generic method's instantiation.</summary>
        internal static IntPtr InflatedMethod(IntPtr klass, IntPtr method, string label, IntPtr typeArgument)
        {
            try
            {
                IntPtr argument = typeArgument;
                if (argument == IntPtr.Zero)
                {
                    argument = klass;
                    for (IntPtr parent = IL2CPP.il2cpp_class_get_parent(argument);
                         parent != IntPtr.Zero; )
                    {
                        argument = parent;
                        parent = IL2CPP.il2cpp_class_get_parent(argument);
                    }
                }

                IntPtr argumentType = IL2CPP.il2cpp_type_get_object(IL2CPP.il2cpp_class_get_type(argument));
                if (argumentType == IntPtr.Zero) return IntPtr.Zero;

                IntPtr typeArrayClass = IL2CPP.il2cpp_array_class_get(
                    IL2CPP.il2cpp_object_get_class(argumentType), 1);
                if (typeArrayClass == IntPtr.Zero) return IntPtr.Zero;

                IntPtr arguments = IL2CPP.il2cpp_array_new(typeArrayClass, 1);
                if (arguments == IntPtr.Zero) return IntPtr.Zero;
                *(IntPtr*)(arguments + RuntimeOffsets.ArrayDataOffset) = argumentType;

                IntPtr reflection = IL2CPP.il2cpp_method_get_object(method, klass);
                if (reflection == IntPtr.Zero) return IntPtr.Zero;

                IntPtr make = IL2CPP.il2cpp_class_get_method_from_name(
                    IL2CPP.il2cpp_object_get_class(reflection), "MakeGenericMethod", 1);
                if (make == IntPtr.Zero) return IntPtr.Zero;

                IntPtr* args = stackalloc IntPtr[1];
                args[0] = arguments;

                IntPtr raised = IntPtr.Zero;
                IntPtr inflated = IL2CPP.il2cpp_runtime_invoke(make, reflection, (void**)args, ref raised);
                if (raised != IntPtr.Zero || inflated == IntPtr.Zero)
                {
                    if (raised != IntPtr.Zero)
                        Diagnostics.Warn($"MakeGenericMethod raised for {label}: {Raised.Text(raised)}");
                    return IntPtr.Zero;
                }

                return IL2CPP.il2cpp_method_get_from_reflection(inflated);
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"inflating {label} failed: {Diagnostics.Describe(e)}");
                return IntPtr.Zero;
            }
        }

        /// <summary>The native MethodInfo of a generic method instantiated with a named type argument.</summary>
        internal static IntPtr InflatedMethod(IntPtr klass, IntPtr method, string typeName, string methodName,
                                              IntPtr typeArgument) =>
            InflatedMethod(klass, method, $"{typeName}.{methodName}", typeArgument);
    }
}
