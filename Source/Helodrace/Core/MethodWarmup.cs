using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Helodrace
{
    /// <summary>
    /// Compiles this mod's methods in the background once the game has started. Otherwise each is compiled when first
    /// called, and a first shot or first hit calls hundreds of new ones in a single tick. Nothing is run: preparing a
    /// method executes neither it nor its type's static constructor.
    /// </summary>
    internal static class MethodWarmup
    {
        private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.DeclaredOnly;

        internal static void Start()
        {
            new Thread(PrepareAll) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Helodrace method warmup" }.Start();
        }

        private static readonly HashSet<Type> collections = new HashSet<Type>();

        private static void PrepareAll()
        {
            foreach (Type type in LoadableTypes())
            {
                if (type.ContainsGenericParameters) continue;
                try
                {
                    foreach (FieldInfo field in type.GetFields(Declared)) NoteCollection(field.FieldType);
                    foreach (MethodInfo method in type.GetMethods(Declared)) Prepare(method);
                    foreach (ConstructorInfo constructor in type.GetConstructors(Declared)) Prepare(constructor);
                }
                catch (Exception)
                {
                    // A signature names a type of an optional mod that is not installed.
                }
            }
            foreach (Type collection in collections) PrepareCollection(collection);
        }

        /// <summary>A collection of this mod's structs, such as List&lt;ArmorLayer&gt;, has compiled code of its own.</summary>
        private static void NoteCollection(Type type)
        {
            if (type.IsGenericType && !type.ContainsGenericParameters && type.Assembly != typeof(MethodWarmup).Assembly
                && type.GetGenericArguments().Any(argument => argument.IsValueType && argument.Assembly == typeof(MethodWarmup).Assembly))
            {
                collections.Add(type);
            }
        }

        private static void PrepareCollection(Type type)
        {
            RuntimeTypeHandle[] arguments = Array.ConvertAll(type.GetGenericArguments(), argument => argument.TypeHandle);
            foreach (MethodBase method in type.GetMethods(Declared).Concat<MethodBase>(type.GetConstructors(Declared)))
            {
                if (method.IsAbstract || method.ContainsGenericParameters) continue;
                try
                {
                    RuntimeHelpers.PrepareMethod(method.MethodHandle, arguments);
                }
                catch (Exception)
                {
                    // Not every method exists for every element type.
                }
            }
        }

        private static Type[] LoadableTypes()
        {
            try { return typeof(MethodWarmup).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return Array.FindAll(ex.Types, type => type != null); }
        }

        private static void Prepare(MethodBase method)
        {
            if (method.IsAbstract || method.ContainsGenericParameters) return;
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
                MethodBody body = method.GetMethodBody();
                if (body == null) return;
                foreach (LocalVariableInfo local in body.LocalVariables) NoteCollection(local.LocalType);
            }
            catch (Exception)
            {
                // Uses an optional mod that is not installed; such a method is never called.
            }
        }
    }
}
