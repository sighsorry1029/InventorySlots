using System;
using HarmonyLib;
using UnityEngine;

internal static class SpearFlightGeometryChecks
{
    internal static void Check(Type plugin)
    {
        var transformBounds = (Func<Bounds, Matrix4x4, Bounds>)AccessTools.DeclaredMethod(plugin, "SpearFlightBounds")
            .CreateDelegate(typeof(Func<Bounds, Matrix4x4, Bounds>));
        var align = (Align)AccessTools.DeclaredMethod(plugin, "TryAlignSpearTip").CreateDelegate(typeof(Align));

        // Local mesh bounds and child transforms from SpearBronze/flintspear_projectile in Valheim 1.0.21.
        // Bronze's model is authored along local Y, flint's along local Z.
        var bronze = new Bounds(new Vector3(0, 1.201f, 0), new Vector3(.156f, 2.428f, .052f));
        var flightPose = new Matrix4x4(new Vector4(1, 0, 0, 0), new Vector4(0, 0, 1, 0),
            new Vector4(0, -1, 0, 0), new Vector4(0, 0, -2.184f, 1));
        var original = transformBounds(bronze, flightPose);
        var flint = new Bounds(new Vector3(0, 0, -.118f), new Vector3(.128f, .08f, 2.95f));
        var scale = new Matrix4x4(new Vector4(.8f, 0, 0, 0), new Vector4(0, .8f, 0, 0),
            new Vector4(0, 0, .8f, 0), new Vector4(0, 0, 0, 1));
        var look = transformBounds(flint, scale);
        if (Math.Abs(original.max.z - .231f) > .001f || Math.Abs(look.size.z - 2.36f) > .001f ||
            !align(original, look, out var offset) || Math.Abs(look.max.z + offset.z - original.max.z) > .0001f ||
            align(original, bronze, out _) || align(bronze, look, out _) ||
            align(original, new Bounds(Vector3.zero, Vector3.one), out _))
            throw new Exception("Spear flight tip, mesh orientation or fallback bounds changed.");
        System.Console.WriteLine("PASS: spear flight tip and length across different authored mesh axes, with ambiguous-mesh fallback.");
    }

    private delegate bool Align(Bounds original, Bounds look, out Vector3 offset);
}
