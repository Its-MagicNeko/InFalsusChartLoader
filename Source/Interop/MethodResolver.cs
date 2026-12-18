using System;
using System.Collections.Generic;

namespace InFalsusChartLoader
{
    /// <summary>Finds the native entry point of an IL2CPP method.</summary>
    internal static unsafe class MethodResolver
    {
        private static readonly Dictionary<(string, string, int), IntPtr> MethodInfoCache =
            new Dictionary<(string, string, int), IntPtr>();

        /// <summary><c>MethodInfo</c> on a class, or zero.</summary>
        internal static IntPtr MethodOn(IntPtr klass, string methodName, int parameters = -1) =>
            klass == IntPtr.Zero
                ? IntPtr.Zero
                : Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, methodName, parameters);

        /// <summary>A method's native address by name, or zero.</summary>
        internal static IntPtr ByName(string typeName, string methodName)
        {
            IntPtr info = MethodInfoOf(typeName, methodName);
            IntPtr p = info == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)info;
            if (p != IntPtr.Zero)
            {
                Diagnostics.Info($"{typeName}.{methodName} -> 0x{p.ToInt64():X} (MethodInfo)");
                return p;
            }

            Diagnostics.Error($"{typeName}.{methodName}: no method by that name in this build");
            return IntPtr.Zero;
        }

        /// <summary>The runtime's <c>MethodInfo</c> for a method, or zero.</summary>
        internal static IntPtr MethodInfoOf(string typeName, string methodName, int parameters = -1)
        {
            var key = (typeName, methodName, parameters);
            if (MethodInfoCache.TryGetValue(key, out IntPtr cached)) return cached;

            IntPtr klass = FieldResolver.ClassPointer(typeName);
            if (klass == IntPtr.Zero) return IntPtr.Zero;

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);
            IntPtr info = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, methodName, parameters);
            if (info != IntPtr.Zero) MethodInfoCache[key] = info;
            return info;
        }

        /// <summary>A method's native address, reached through the runtime.</summary>
        internal static IntPtr ByRuntime(string typeName, string methodName)
        {
            IntPtr klass = FieldResolver.ClassPointer(typeName);
            if (klass == IntPtr.Zero) return IntPtr.Zero;

            try
            {
                IntPtr matched = MethodInfoOf(typeName, methodName);
                IntPtr found = matched != IntPtr.Zero ? *(IntPtr*)matched : IntPtr.Zero;

                if (found != IntPtr.Zero)
                {
#if DEBUG
                    Diagnostics.Info($"  {typeName}.{methodName}: code=0x{found.ToInt64():X} " +
                                     $"generic={Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_generic(matched)} " +
                                     $"inflated={Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_inflated(matched)} " +
                                     $"params={(int)Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_param_count(matched)} " +
                                     $"words={JacketFactory.Words(matched, 4)}");
#endif
                    if (Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_generic(matched) &&
                        !Il2CppInterop.Runtime.IL2CPP.il2cpp_method_is_inflated(matched))
                    {
                        IntPtr inflated = Inflated(klass, matched, typeName, methodName);
                        if (inflated == IntPtr.Zero)
                        {
                            Diagnostics.Error($"{typeName}.{methodName}: the generic instantiation is not in this build");
                            return IntPtr.Zero;
                        }

                        Diagnostics.Info($"{typeName}.{methodName} -> 0x{inflated.ToInt64():X} " +
                                         "(the instantiation, not the definition)");
                        return inflated;
                    }

                    Diagnostics.Info($"{typeName}.{methodName} -> 0x{found.ToInt64():X} (runtime walk)");
                    return found;
                }

                Diagnostics.Warn($"the runtime walk of {typeName} found no {methodName} with a code " +
                                 "pointer of its own");
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"the runtime walk for {typeName}.{methodName} failed: {Diagnostics.Describe(e)}");
            }

            return IntPtr.Zero;
        }

        /// <summary>The code pointer of a generic method's instantiation.</summary>
        private static IntPtr Inflated(IntPtr klass, IntPtr method, string typeName, string methodName)
        {
            IntPtr native = InflatedMethod(klass, method, typeName, methodName, IntPtr.Zero);
            return native == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)native;
        }

        /// <summary>The native <c>MethodInfo</c> of a generic method's instantiation.</summary>
        internal static IntPtr InflatedMethod(IntPtr klass, IntPtr method, string typeName, string methodName,
                                              IntPtr typeArgument)
        {
            try
            {
                IntPtr argument = typeArgument;
                if (argument == IntPtr.Zero)
                {
                    argument = klass;
                    for (IntPtr parent = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_parent(argument);
                         parent != IntPtr.Zero; )
                    {
                        argument = parent;
                        parent = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_parent(argument);
                    }
                }

                IntPtr argumentType = Il2CppInterop.Runtime.IL2CPP.il2cpp_type_get_object(
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_type(argument));
                if (argumentType == IntPtr.Zero)
                {
                    Diagnostics.Warn($"could not get a Type for the argument of {typeName}.{methodName}");
                    return IntPtr.Zero;
                }

                IntPtr typeArrayClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_class_get(
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(argumentType), 1);
                if (typeArrayClass == IntPtr.Zero) return IntPtr.Zero;

                IntPtr arguments = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_new(typeArrayClass, 1);
                if (arguments == IntPtr.Zero) return IntPtr.Zero;
                *(IntPtr*)(arguments + Offsets.Runtime.ArrayDataOffset) = argumentType;

                IntPtr reflection = Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_object(method, klass);
                if (reflection == IntPtr.Zero)
                {
                    Diagnostics.Warn($"{typeName}.{methodName} could not be turned into a reflection method");
                    return IntPtr.Zero;
                }

                IntPtr reflectionClass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(reflection);
                IntPtr make = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(
                    reflectionClass, "MakeGenericMethod", 1);
                if (make == IntPtr.Zero)
                {
                    Diagnostics.Warn("the reflection method has no MakeGenericMethod");
                    return IntPtr.Zero;
                }

                IntPtr* args = stackalloc IntPtr[1];
                args[0] = arguments;

                IntPtr raised = IntPtr.Zero;
                IntPtr inflated = Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(
                    make, reflection, (void**)args, ref raised);
                if (raised != IntPtr.Zero)
                {
                    Diagnostics.Warn($"MakeGenericMethod raised for {typeName}.{methodName}: {Raised.Text(raised)}");
                    return IntPtr.Zero;
                }
                if (inflated == IntPtr.Zero) return IntPtr.Zero;

                IntPtr native = Il2CppInterop.Runtime.IL2CPP.il2cpp_method_get_from_reflection(inflated);
                if (native == IntPtr.Zero)
                {
                    Diagnostics.Warn($"the inflated {typeName}.{methodName} could not be turned back " +
                                     "into a native method");
                    return IntPtr.Zero;
                }

#if DEBUG
                string argumentName = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_name_(argument) ?? "?";
                IntPtr code = *(IntPtr*)native;
                Diagnostics.Info($"  {typeName}.{methodName}<{argumentName}>: code=0x{code.ToInt64():X} " +
                                 $"words={JacketFactory.Words(native, 4)}");
#endif
                return native;
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"inflating {typeName}.{methodName} failed: {Diagnostics.Describe(e)}");
                return IntPtr.Zero;
            }
        }

        /// <summary>A method's <c>MethodInfo</c>, reached through the runtime.</summary>
        internal static IntPtr MethodInfoByRuntime(string typeName, string methodName) =>
            MethodInfoOf(typeName, methodName);

        /// <summary>A method's <c>MethodInfo</c> for a type reached by image and namespace.</summary>
        internal static IntPtr MethodInfoByRuntimeInImage(string image, string namespaze, string typeName,
                                                          string methodName)
        {
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.GetIl2CppClass(image, namespaze, typeName);
            if (klass == IntPtr.Zero)
            {
                Diagnostics.Warn($"{namespaze}.{typeName} could not be found in image '{image}'");
                return IntPtr.Zero;
            }

            Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_class_init(klass);
            IntPtr method = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_method_from_name(klass, methodName, -1);
            if (method == IntPtr.Zero)
                Diagnostics.Warn($"the runtime walk of {namespaze}.{typeName} found no method named {methodName}");
            return method;
        }
    }
}
