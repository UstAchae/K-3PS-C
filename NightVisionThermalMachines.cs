using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace EFTNewCamera;

// Machines warm in the T-7 (the user's, 2026-12-22: "T-7 也要能看到 BTR 和空投飞机"). The game's thermal gives the BTR
// and the airdrop's plane the heat of their paint, as cold as a wall. Given a temperature the game's own way, as it
// warms a fired barrel (HotObject.SetTemperatureToRenderer: _Temperature on each renderer's property block, scaled by
// its ConvertCelsioTemp), while the T-7 is down; given back to their materials' own as it goes up. The BTR's engine runs
// all raid and warms the hull through; the plane's engines against the cold sky. From the game world's own references,
// each one's renderers collected once; where a material has no _Temperature the log says so.
internal static partial class NightVisionEyepieces
{
    private const float BtrCelsius = 45f, PlaneCelsius = 50f;
    private static readonly int TemperatureId = Shader.PropertyToID("_Temperature");
    private static readonly int Temperature2Id = Shader.PropertyToID("_Temperature2");
    private static readonly Dictionary<GameObject, Renderer[]> _machineParts = new();
    private static readonly HashSet<Renderer> _machinesWarmed = new();
    private static readonly List<Renderer> _machinesScratch = new();
    private static MaterialPropertyBlock? _machineBlock;

    private static void WarmMachines(bool thermalOn)
    {
        if (!thermalOn || !Comfort.Common.Singleton<GameWorld>.Instantiated)
        {
            CoolMachines();
            return;
        }
        GameWorld world = Comfort.Common.Singleton<GameWorld>.Instance;
        EFT.Vehicle.BTRView? btr = world.BtrController?.BtrView;
        if (btr != null)
            WarmMachine(btr.gameObject, BtrCelsius, "BTR");
        List<EFT.SynchronizableObjects.SynchronizableObject>? active = world.SynchronizableObjectLogicProcessor?._activeSynchronizableObjects;
        if (active == null)
            return;
        foreach (EFT.SynchronizableObjects.SynchronizableObject thing in active)
        {
            if (thing is EFT.SynchronizableObjects.AirplaneSynchronizableObject && thing.gameObject.activeInHierarchy)
                WarmMachine(thing.gameObject, PlaneCelsius, "airdrop plane");
        }
    }

    private static void WarmMachine(GameObject machine, float celsius, string what)
    {
        if (_machineParts.Count > 16)
            _machineParts.Clear();
        if (_machineParts.TryGetValue(machine, out Renderer[] parts) && !System.Array.Exists(parts, r => r == null))
        {
            // (the ones not yet warmed: a view switched on later)
            foreach (Renderer renderer in parts)
            {
                if (!_machinesWarmed.Contains(renderer))
                    SetMachineHeat(renderer, celsius);
            }
            return;
        }
        parts = machine.GetComponentsInChildren<Renderer>(true);
        _machineParts[machine] = parts;
        int with = 0, without = 0;
        var missing = new System.Text.StringBuilder();
        foreach (Renderer renderer in parts)
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null)
                    continue;
                if (material.HasProperty(TemperatureId))
                    with++;
                else
                {
                    without++;
                    if (missing.Length < 300)
                        missing.Append(material.shader != null ? material.shader.name : "?").Append("; ");
                }
            }
            SetMachineHeat(renderer, celsius);
        }
        NewCameraPlugin.Log?.LogInfo($"T-7 machines: the {what} warm at {celsius:F0} C ({parts.Length} renderers; materials with a temperature {with}, without {without}{(without > 0 ? ": " + missing : "")})");
    }

    private static void SetMachineHeat(Renderer renderer, float celsius)
    {
        if (renderer == null || renderer is ParticleSystemRenderer)
            return;
        _machineBlock ??= new MaterialPropertyBlock();
        // (the game's barrel: (0.1, 1, 3.5), its least and its factor scaled by the temperature)
        float scale = 0.6f + (celsius - 30.54f) / 6.5999985f;
        var heat = new Vector4(0.1f * scale, 1f, 3.5f * scale, 0f);
        Material[] materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] == null || !materials[i].HasProperty(TemperatureId))
                continue;
            renderer.GetPropertyBlock(_machineBlock, i);
            _machineBlock.SetVector(TemperatureId, heat);
            _machineBlock.SetVector(Temperature2Id, heat);
            renderer.SetPropertyBlock(_machineBlock, i);
        }
        _machinesWarmed.Add(renderer);
    }

    // Each back to its material's own temperature.
    private static void CoolMachines()
    {
        if (_machinesWarmed.Count == 0)
            return;
        _machineBlock ??= new MaterialPropertyBlock();
        _machinesScratch.Clear();
        _machinesScratch.AddRange(_machinesWarmed);
        _machinesWarmed.Clear();
        foreach (Renderer renderer in _machinesScratch)
        {
            if (renderer == null)
                continue;
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || !materials[i].HasProperty(TemperatureId))
                    continue;
                renderer.GetPropertyBlock(_machineBlock, i);
                _machineBlock.SetVector(TemperatureId, materials[i].GetVector(TemperatureId));
                _machineBlock.SetVector(Temperature2Id, materials[i].HasProperty(Temperature2Id) ? materials[i].GetVector(Temperature2Id) : materials[i].GetVector(TemperatureId));
                renderer.SetPropertyBlock(_machineBlock, i);
            }
        }
        _machinesScratch.Clear();
    }
}
