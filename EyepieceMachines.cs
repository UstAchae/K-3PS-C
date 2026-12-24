using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.SynchronizableObjects;
using UnityEngine;

namespace EFTNewCamera;

// Machines warm in the T-7 (the user's, 2026-12-22 and 2026-12-24: the BTR, the airdrop's plane and the airdrop). The game
// gives them the heat of their paint, as cold as a wall. Given a temperature the game's own way, as it warms a fired barrel
// (HotObject.SetTemperatureToRenderer: _Temperature on each material's property block, scaled by its ConvertCelsioTemp; the
// same numbers in 5.0.0), while the T-7 is down; their materials' own again as it goes up. The BTR's engine runs all
// raid and warms the hull through; the plane's engines against the cold sky; the crate a little, to be found by, and its
// signal flare burning. From the game world's own lists, looked at twice a second, each one's renderers collected once.
internal static partial class NightVisionEyepieces
{
    private const float BtrCelsius = 45f, PlaneCelsius = 50f, CrateCelsius = 34f, FlareCelsius = 95f, MachinesEvery = 0.5f;
    private static readonly int TemperatureId = Shader.PropertyToID("_Temperature"), Temperature2Id = Shader.PropertyToID("_Temperature2");

    // One material of a machine.
    private sealed class WarmPart
    {
        internal Renderer Renderer = null!;
        internal int At;
        internal bool Second;
        internal Vector4 Warm;
    }

    private static readonly Dictionary<IntPtr, WarmPart[]> _machines = new();
    private static bool _machinesWarm;
    private static float _machinesAt;
    private static IntPtr _machinesWorld;
    private static MaterialPropertyBlock? _machineBlock;

    private static void WarmMachines(bool shown)
    {
        if (!shown)
        {
            if (_machinesWarm)
                foreach (WarmPart[] parts in _machines.Values)
                    Heat(parts, false);
            _machinesWarm = false;
            return;
        }
        if (_machinesWarm && Time.time < _machinesAt && Time.time > _machinesAt - 2f * MachinesEvery)
            return;
        _machinesAt = Time.time + MachinesEvery;
        GameWorld? world = Singleton<GameWorld>.Instance;
        if (world == null)
            return;
        if (_machinesWorld != world.Pointer)
        {
            _machinesWorld = world.Pointer;
            _machines.Clear();
        }
        if (!_machinesWarm)
            foreach (WarmPart[] parts in _machines.Values)
                Heat(parts, true);
        _machinesWarm = true;
        EFT.Vehicle.BTRView? btr = world.BtrController?.BtrView;
        if (btr != null)
            Warm(btr.Pointer, btr.gameObject, BtrCelsius, null, "the BTR");
        SynchronizableObjectLogicProcessor? things = world.SynchronizableObjectLogicProcessor;
        if (things == null)
            return;
        WarmDrops(things._activeSynchronizableObjects);
        WarmDrops(things._staticSynchronizableObjects);
    }

    private static void WarmDrops(Il2CppSystem.Collections.Generic.List<SynchronizableObject>? things)
    {
        int count = things?.Count ?? 0;
        for (int i = 0; i < count; i++)
        {
            SynchronizableObject thing = things![i];
            if (thing == null || _machines.ContainsKey(thing.Pointer))
                continue;
            if (thing.TryCast<AirplaneSynchronizableObject>() != null)
                Warm(thing.Pointer, thing.gameObject, PlaneCelsius, null, "the airdrop's plane");
            else if (thing.TryCast<AirdropSynchronizableObject>() is { } drop)
                Warm(thing.Pointer, thing.gameObject, CrateCelsius, drop.AirdropFlare, "the airdrop");
        }
    }

    private static void Warm(IntPtr key, GameObject machine, float celsius, GameObject? flare, string what)
    {
        if (_machines.ContainsKey(key))
            return;
        List<WarmPart> parts = new();
        int renderers = 0, without = 0;
        Transform? burning = flare != null ? flare.transform : null;
        foreach (Renderer renderer in machine.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || renderer.TryCast<ParticleSystemRenderer>() != null)
                continue;
            renderers++;
            // (the game's barrel: (0.1, 1, 3.5), its least and its factor scaled by the temperature)
            float scale = 0.6f + ((burning != null && renderer.transform.IsChildOf(burning) ? FlareCelsius : celsius) - 30.54f) / 6.5999985f;
            Material[] materials = Il2.CopyMaterials(renderer.sharedMaterials);
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null || !material.HasProperty(TemperatureId))
                {
                    without++;
                    continue;
                }
                bool second = material.HasProperty(Temperature2Id);
                parts.Add(new WarmPart
                {
                    Renderer = renderer, At = i, Second = second,
                    Warm = new Vector4(Mathf.Min(0.1f * scale, 1f), 1f, 3.5f * scale, 0f),
                });
            }
        }
        WarmPart[] all = parts.ToArray();
        _machines[key] = all;
        Heat(all, true);
        Plugin.Log?.LogInfo($"T-7 machines: {what} warm at {celsius:0} C ({renderers} renderers; {all.Length} materials with a temperature, {without} without).");
    }

    private static void Heat(WarmPart[] parts, bool warm)
    {
        _machineBlock ??= new MaterialPropertyBlock();
        foreach (WarmPart part in parts)
        {
            if (part.Renderer == null)
                continue;
            // (The renderer's own block under it: one for a single material hides that. Reading a single material's is not
            // in this game's build.)
            part.Renderer.GetPropertyBlock(_machineBlock);
            if (warm)
            {
                _machineBlock.SetVector(TemperatureId, part.Warm);
                if (part.Second)
                    _machineBlock.SetVector(Temperature2Id, part.Warm);
            }
            part.Renderer.SetPropertyBlock(_machineBlock, part.At);
        }
    }
}
