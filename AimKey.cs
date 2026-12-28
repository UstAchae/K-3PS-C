using EFT;
using EFT.InputSystem;
using UnityEngine;

namespace EFTNewCamera;

// The game's aim key as the player has set it: which keys, and how it is pressed (held, a press, a double click). Read
// from the combinations the game works with, once after each change of the key settings.
internal static class AimKey
{
    private static bool _read;
    private static KeyCode[][] _bound = { new[] { KeyCode.Mouse1 } };   // each binding's keys, all down together
    private static EPressType _type = EPressType.Press;

    internal static EPressType Type
    {
        get
        {
            Read();
            return _type;
        }
    }

    // Down now, by either of its bindings.
    internal static bool Held()
    {
        Read();
        foreach (KeyCode[] keys in _bound)
            if (AllDown(keys))
                return true;
        return false;
    }

    // Come down this frame.
    internal static bool Pressed()
    {
        Read();
        foreach (KeyCode[] keys in _bound)
        {
            if (!AllDown(keys))
                continue;
            foreach (KeyCode key in keys)
                if (Input.GetKeyDown(key))
                    return true;
        }
        return false;
    }

    private static bool AllDown(KeyCode[] keys)
    {
        foreach (KeyCode key in keys)
            if (!Input.GetKey(key))
                return false;
        return true;
    }

    // The key settings applied (InputPreset.UpdateBindings): read again when next asked for.
    internal static void BindingsPostfix()
    {
        GamePatches.Ran[(int)GamePatches.Id.Bindings] = true;
        _read = false;
    }

    // The settings' press type is given to copies of the preset's own combinations, which keep the default: the working
    // ones are read.
    private static void Read()
    {
        if (_read)
            return;
        var working = InputManager._currentPreset?._workingKeyCombinations;
        if (working == null)
            return;
        _read = true;
        var bound = new System.Collections.Generic.List<KeyCode[]>();
        var keys = new System.Collections.Generic.List<KeyCode>();
        string said = "";
        for (int i = 0; i < working.Length; i++)
        {
            if (working[i]?.TryCast<InputKeyCombination>() is not { } aim || aim.GameKey != EGameKey.Aim)
                continue;
            _type = aim.Type;
            var parts = aim.InputKeys;
            keys.Clear();
            for (int k = 0; parts != null && k < parts.Length; k++)
            {
                // The mouse wheel is no key: such a binding cannot be held.
                if (parts[k]?.TryCast<InputKey>() is not { } key)
                {
                    keys.Clear();
                    break;
                }
                keys.Add(key.Key);
            }
            if (keys.Count == 0)
                continue;
            bound.Add(keys.ToArray());
            said += (said == "" ? "" : ", ") + string.Join("+", keys);
        }
        _bound = bound.ToArray();
        Plugin.Log?.LogInfo($"The game's aim key: {(said == "" ? "none that can be held" : said)}, {_type}.");
    }
}
