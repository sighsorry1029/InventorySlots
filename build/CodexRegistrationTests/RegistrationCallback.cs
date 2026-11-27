using System;
using System.Runtime.CompilerServices;

#if SECOND_MOD
namespace ModB
#else
namespace ModA
#endif
{
    public sealed class Plugin
    {
        public static Action<object> Register;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Prefix(object __instance) => Register(__instance);
    }
}
