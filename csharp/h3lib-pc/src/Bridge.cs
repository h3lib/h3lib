using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using MonoMod.Utils;
using Unity.Collections.LowLevel.Unsafe;
using OpCode = Mono.Cecil.Cil.OpCode;
using OpCodes = Mono.Cecil.Cil.OpCodes;
using OperandType = Mono.Cecil.Cil.OperandType;
using Emitted = System.Reflection.Emit.OpCodes;

namespace H3LibPC
{
    // What H3Lib can't do from outside Mono: hook the game's methods and make delegates. H3Lib calls these by name (MonoBridge.cs) and
    // is called back with the arguments boxed in an array. Mono's garbage collector looks at the stack and doesn't move things, so the
    // arrays can be handed over as addresses while a method here holds them.
    public static unsafe class Bridge
    {
        static delegate* unmanaged[Cdecl]<int, IntPtr, IntPtr, int> before;
        static delegate* unmanaged[Cdecl]<int, IntPtr, IntPtr, int, void> after;
        static delegate* unmanaged[Cdecl]<long, IntPtr, IntPtr, void> raised;
        static readonly List<ILHook> hooks = new List<ILHook>();

        const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo onBefore = typeof(Bridge).GetMethod(nameof(OnBefore), Any), onAfter = typeof(Bridge).GetMethod(nameof(OnAfter), Any),
            onRaised = typeof(Bridge).GetMethod(nameof(OnRaised), Any), result = typeof(Bridge).GetMethod(nameof(Result), Any);

        static void Connect(IntPtr toBefore, IntPtr toAfter, IntPtr toRaised)
        {
            before = (delegate* unmanaged[Cdecl]<int, IntPtr, IntPtr, int>)toBefore;
            after = (delegate* unmanaged[Cdecl]<int, IntPtr, IntPtr, int, void>)toAfter;
            raised = (delegate* unmanaged[Cdecl]<long, IntPtr, IntPtr, void>)toRaised;
        }

        static IntPtr Address(object o) => UnsafeUtility.As<object, IntPtr>(ref o);

        public static bool OnBefore(int id, object[] arguments, object[] result) => before(id, Address(arguments), Address(result)) != 0;
        public static void OnAfter(int id, object[] arguments, object[] result, bool skipped) => after(id, Address(arguments), Address(result), skipped ? 1 : 0);
        public static void OnRaised(long id, object[] arguments, object[] result) => raised(id, Address(arguments), Address(result));
        public static T Result<T>(object[] result) => result[0] == null ? default : (T)result[0];

        // --- hooks -----------------------------------------------------------------------------------

        // method: a MonoMethod*. Written into the method itself, as Harmony does, so it also sees calls the game's code makes directly,
        // and goes together with other mods' Harmony patches.
        static void Hook(IntPtr method, int id)
        {
            var handle = UnsafeUtility.As<IntPtr, RuntimeMethodHandle>(ref method);
            MethodBase target = MethodBase.GetMethodFromHandle(handle);
            hooks.Add(new ILHook(target, il => Write(il, target, id)));
        }

        static void Write(ILContext il, MethodBase target, int id)
        {
            var types = target.GetParameters().Select(p => p.ParameterType).ToList();
            if (!target.IsStatic) types.Insert(0, target.DeclaringType.IsValueType ? target.DeclaringType.MakeByRefType() : target.DeclaringType);
            Type gives = (target as MethodInfo)?.ReturnType ?? typeof(void);
            bool isVoid = gives == typeof(void);

            VariableDefinition Local(Type t)
            {
                var v = new VariableDefinition(il.Import(t));
                il.Body.Variables.Add(v);
                return v;
            }
            VariableDefinition arguments = Local(typeof(object[])), results = Local(typeof(object[])), skipped = Local(typeof(bool)), value = isVoid ? null : Local(gives);
            il.Body.InitLocals = true;
            foreach (Instruction i in il.Instrs)   // the ways get longer
                if (i.OpCode.OperandType == OperandType.ShortInlineBrTarget)
                    i.OpCode = (OpCode)typeof(OpCodes).GetField(i.OpCode.Code.ToString().Replace("_S", "")).GetValue(null);

            List<Instruction> body = il.Instrs.ToList();
            var c = new ILCursor(il);

            void Load(int i)   // arguments[i] = the argument
            {
                Type t = types[i].IsByRef ? types[i].GetElementType() : types[i];
                c.Emit(OpCodes.Ldloc, arguments);
                c.Emit(OpCodes.Ldc_I4, i);
                c.Emit(OpCodes.Ldarg, i);
                if (types[i].IsByRef) c.Emit(OpCodes.Ldobj, t);
                if (t.IsValueType) c.Emit(OpCodes.Box, t);
                c.Emit(OpCodes.Stelem_Ref);
            }

            void Store(int i)   // and back
            {
                Type t = types[i].IsByRef ? types[i].GetElementType() : types[i];
                if (types[i].IsByRef) c.Emit(OpCodes.Ldarg, i);
                c.Emit(OpCodes.Ldloc, arguments);
                c.Emit(OpCodes.Ldc_I4, i);
                c.Emit(OpCodes.Ldelem_Ref);
                c.Emit(OpCodes.Unbox_Any, t);
                if (types[i].IsByRef) c.Emit(OpCodes.Stobj, t);
                else c.Emit(OpCodes.Starg, i);
            }

            // The end first, so that there is something to jump to.
            c.Goto(body[body.Count - 1], MoveType.After);
            int first = il.Instrs.Count;
            if (isVoid) c.Emit(OpCodes.Nop);
            else
            {
                c.Emit(OpCodes.Ldloc, results);
                c.Emit(OpCodes.Ldc_I4_0);
                c.Emit(OpCodes.Ldloc, value);
                if (gives.IsValueType) c.Emit(OpCodes.Box, gives);
                c.Emit(OpCodes.Stelem_Ref);
            }
            Instruction ran = il.Instrs[first];
            int second = il.Instrs.Count;
            c.Emit(OpCodes.Nop);
            Instruction end = il.Instrs[second];
            for (int i = 0; i < types.Count; i++) if (types[i].IsByRef) Load(i);
            c.Emit(OpCodes.Ldc_I4, id);
            c.Emit(OpCodes.Ldloc, arguments);
            c.Emit(OpCodes.Ldloc, results);
            c.Emit(OpCodes.Ldloc, skipped);
            c.Emit(OpCodes.Call, onAfter);
            for (int i = 0; i < types.Count; i++) if (types[i].IsByRef) Store(i);
            if (!isVoid)
            {
                c.Emit(OpCodes.Ldloc, results);
                c.Emit(OpCodes.Call, result.MakeGenericMethod(gives));
            }
            c.Emit(OpCodes.Ret);

            foreach (Mono.Cecil.Cil.ExceptionHandler h in il.Body.ExceptionHandlers)
                if (h.HandlerEnd == null) h.HandlerEnd = ran;
            foreach (Instruction i in body)
            {
                if (i.OpCode != OpCodes.Ret) continue;
                // Changed where it stands: others jump to it.
                if (isVoid)
                {
                    i.OpCode = OpCodes.Br;
                    i.Operand = ran;
                }
                else
                {
                    i.OpCode = OpCodes.Stloc;
                    i.Operand = value;
                    c.Goto(i, MoveType.After);
                    c.Emit(OpCodes.Br, ran);
                }
            }

            c.Goto(body[0], MoveType.Before);
            c.Emit(OpCodes.Ldc_I4, types.Count);
            c.Emit(OpCodes.Newarr, typeof(object));
            c.Emit(OpCodes.Stloc, arguments);
            c.Emit(OpCodes.Ldc_I4_1);
            c.Emit(OpCodes.Newarr, typeof(object));
            c.Emit(OpCodes.Stloc, results);
            for (int i = 0; i < types.Count; i++) Load(i);
            c.Emit(OpCodes.Ldc_I4, id);
            c.Emit(OpCodes.Ldloc, arguments);
            c.Emit(OpCodes.Ldloc, results);
            c.Emit(OpCodes.Call, onBefore);
            c.Emit(OpCodes.Stloc, skipped);
            for (int i = 0; i < types.Count; i++) if (i > 0 || target.IsStatic || types[0].IsByRef) Store(i);
            c.Emit(OpCodes.Ldloc, skipped);
            c.Emit(OpCodes.Brtrue, end);
        }

        // --- delegates -------------------------------------------------------------------------------

        // A delegate of that type that calls H3Lib with this number. Unity leaves out a listener whose target is a destroyed object.
        static object MakeDelegate(Type type, object target, long id)
        {
            MethodInfo invoke = type.GetMethod("Invoke");
            Type[] types = invoke.GetParameters().Select(p => p.ParameterType).ToArray();
            var made = new DynamicMethod("H3Lib " + type.Name, invoke.ReturnType, new[] { typeof(object) }.Concat(types).ToArray(), typeof(Bridge).Module, true);
            ILGenerator g = made.GetILGenerator();
            LocalBuilder arguments = g.DeclareLocal(typeof(object[])), results = g.DeclareLocal(typeof(object[]));
            g.Emit(Emitted.Ldc_I4, types.Length);
            g.Emit(Emitted.Newarr, typeof(object));
            g.Emit(Emitted.Stloc, arguments);
            g.Emit(Emitted.Ldc_I4_1);
            g.Emit(Emitted.Newarr, typeof(object));
            g.Emit(Emitted.Stloc, results);
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i].IsByRef ? types[i].GetElementType() : types[i];
                g.Emit(Emitted.Ldloc, arguments);
                g.Emit(Emitted.Ldc_I4, i);
                g.Emit(Emitted.Ldarg, (short)(i + 1));
                if (types[i].IsByRef) g.Emit(Emitted.Ldobj, t);
                if (t.IsValueType) g.Emit(Emitted.Box, t);
                g.Emit(Emitted.Stelem_Ref);
            }
            g.Emit(Emitted.Ldc_I8, id);
            g.Emit(Emitted.Ldloc, arguments);
            g.Emit(Emitted.Ldloc, results);
            g.Emit(Emitted.Call, onRaised);
            for (int i = 0; i < types.Length; i++)
            {
                if (!types[i].IsByRef) continue;
                Type t = types[i].GetElementType();
                g.Emit(Emitted.Ldarg, (short)(i + 1));
                g.Emit(Emitted.Ldloc, arguments);
                g.Emit(Emitted.Ldc_I4, i);
                g.Emit(Emitted.Ldelem_Ref);
                g.Emit(Emitted.Unbox_Any, t);
                g.Emit(Emitted.Stobj, t);
            }
            if (invoke.ReturnType != typeof(void))
            {
                g.Emit(Emitted.Ldloc, results);
                g.Emit(Emitted.Call, result.MakeGenericMethod(invoke.ReturnType));
            }
            g.Emit(Emitted.Ret);
            return made.CreateDelegate(type, target);
        }
    }
}
