using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Unity.IL2CPP.Configuration;
using EFT.InventoryLogic;
using EFT.Visual;
using UnityEngine;

namespace EFTNewCamera;

// A goggle's eyepieces swung up sideways on their pods (the PVS-31A, a goggle of the game's own there), as a state of the
// goggle: which are up is kept by its item's id in a file beside the mounts', and laid on every model of it: the worn one,
// eased over PodTravel as its key is pressed (F12); the player's other models, the item's picture and its window, at once.
// The game knows no such state. A model going back to its pool has its pods turned down first: its next wearer is another.
// What the state does to the picture: an eyepiece off its eye goes dark, and the goggle is then before one eye, as a monocular
// is (EyepieceTwoEyes.cs); with both off, the eyes are bare and the game draws the goggles.
// (From NightVisionPods.cs and NightVisionEyepieces.cs for the SPT 5.0.0 line. There a goggle's own mod could turn its pods
// until it handed them over; here they are turned by this mod alone.)
internal static partial class NightVisionEyepieces
{
    internal static KeyboardShortcut PodLeftKey = new(KeyCode.LeftArrow, KeyCode.LeftAlt);
    internal static KeyboardShortcut PodRightKey = new(KeyCode.RightArrow, KeyCode.LeftAlt);
    private const float PodTravel = 0.4f;           // seconds for a pod to swing all the way
    // Over the first stretch of the swing the tube fades out and the two eyes' views ease into the other eyepiece's alone;
    // over the next as much again the eyes go back to the camera, from where the game draws the goggles with both up.
    private const float PodFadeDegrees = 31.5f;
    private const float PodDownWithin = 1.5f;       // degrees a pod may stand off its down pose and still be before the eye

    private static bool PodsTurned(Device kind) => NewCameraSwitch.Enabled && kind.Pods.Length == 2 && kind.PodSwing > 0f;

    // ---------------------------------------------------------------- the state, by item

    private static readonly string PodsPath = Path.Combine(BepInEx.Paths.ConfigPath, "justachae.thirdpersoncamera.pods.txt");
    private static readonly object PodsWriteLock = new();
    private static Dictionary<string, int>? _podStates;      // bit 0 the left pod up, bit 1 the right
    private static int _podsVersion;                         // one more each time they are saved: the models shown are laid again

    private static Dictionary<string, int> PodStates()
    {
        if (_podStates != null)
            return _podStates;
        _podStates = new Dictionary<string, int>();
        try
        {
            if (File.Exists(PodsPath))
            {
                foreach (string line in File.ReadAllLines(PodsPath))
                {
                    string[] f = line.Split(' ');
                    if (f.Length == 2 && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bits) && bits is > 0 and < 4)
                        _podStates[f[0]] = bits;
                }
            }
        }
        catch (IOException e)
        {
            Plugin.Log?.LogWarning("Pod states not read: " + e.Message);
        }
        return _podStates;
    }

    private static int PodState(string? id) => id != null && PodStates().TryGetValue(id, out int bits) ? bits : 0;

    private static void SavePodState(string id, int bits)
    {
        Dictionary<string, int> states = PodStates();
        if (bits == 0)
            states.Remove(id);
        else
            states[id] = bits;
        _podsVersion++;
        List<string> lines = new();
        foreach (KeyValuePair<string, int> e in states)
            lines.Add(e.Key + " " + e.Value.ToString(CultureInfo.InvariantCulture));
        // Written off the main thread, one write at a time (as the mounts' are).
        string path = PodsPath;
        System.Threading.Tasks.Task.Run(() =>
        {
            lock (PodsWriteLock)
            {
                try
                {
                    File.WriteAllLines(path, lines);
                }
                catch (IOException e)
                {
                    Plugin.Log?.LogWarning("Pod states not saved: " + e.Message);
                }
            }
        });
    }

    // ---------------------------------------------------------------- a model's hinges

    // A model with no hinges of its own: a node made at each pod's hinge and its parts hung on it, once for a model (it keeps
    // them through the game's pool).
    private static void EnsurePivots(Transform within, Device kind)
    {
        if (kind.Pivots.Length == 0)
            return;
        Transform[] all = within.GetComponentsInChildren<Transform>(true);
        string[] names = Array.ConvertAll(all, t => t.name);
        foreach ((string name, Vector3 at, string[] parts) in kind.Pivots)
        {
            if (Array.IndexOf(names, name) >= 0)
                continue;
            int first = Array.FindIndex(names, n => Array.IndexOf(parts, n) >= 0);
            if (first < 0)
                continue;
            Transform parent = all[first].parent;
            Transform pivot = new GameObject(name) { layer = parent.gameObject.layer }.transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = at;
            pivot.localRotation = Quaternion.identity;
            int hung = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (Array.IndexOf(parts, names[i]) < 0 || !Il2.Same(all[i].parent, parent))
                    continue;
                // (By its own small numbers, not by its place in the world, which is rounded.)
                Vector3 place = all[i].localPosition - at;
                Quaternion turn = all[i].localRotation;
                all[i].SetParent(pivot, false);
                all[i].localPosition = place;
                all[i].localRotation = turn;
                hung++;
            }
            Il2.Once($"Eyepieces: {kind.Node}'s \"{name}\" made at its hinge, {hung} parts hung on it.");
        }
    }

    // The node a device's frame is taken from: its own, or the one named in its place (its hinges made first).
    private static Transform FrameOf(Transform node, Device kind, Transform within)
    {
        if (kind.Frame == null)
            return node;
        EnsurePivots(within, kind);
        foreach (Transform other in within.GetComponentsInChildren<Transform>(true))
        {
            if (other.name == kind.Frame)
                return other;
        }
        return node;
    }

    // The device's own node under its component, by which its mesh is found where its frame is another's.
    private static Transform DeviceNode(Transform body, Device kind, NightVisionDevice? device)
    {
        if (kind.Frame == null || device == null)
            return body;
        foreach (Transform node in device.GetComponentsInChildren<Transform>(true))
        {
            if (node.name == kind.Node)
                return node;
        }
        return body;
    }

    // Which pod a node is on: 0 the left, 1 the right, -1 neither.
    private static int PodOver(Transform node, Transform? top, Device kind)
    {
        if (kind.Pods.Length == 0)
            return -1;
        for (Transform? at = node; at != null && !Il2.Same(at, top); at = at.parent)
        {
            string name = at.name;
            int pod = Array.IndexOf(kind.Pods, name);
            if (pod < 0)
                pod = Array.IndexOf(kind.CupPods, name);
            if (pod >= 0)
                return pod;
        }
        return -1;
    }

    // A model's pods: every node of each, the device's own and its eyecups' (a model may hold more than one by a name).
    private sealed class PodNodes
    {
        internal readonly Device Kind;
        internal readonly Transform Root;
        internal readonly List<Transform>[] Nodes = { new(), new() };

        internal PodNodes(Device kind, Transform root)
        {
            Kind = kind;
            Root = root;
            foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
            {
                string name = node.name;
                int pod = Array.IndexOf(kind.Pods, name);
                if (pod < 0)
                    pod = Array.IndexOf(kind.CupPods, name);
                if (pod is 0 or 1)
                    Nodes[pod].Add(node);
            }
        }

        internal void Turn(float left, float right)
        {
            for (int pod = 0; pod < 2; pod++)
            {
                Quaternion turn = Quaternion.AngleAxis(Mathf.SmoothStep(0f, 1f, pod == 0 ? left : right) * Kind.PodSwing, Kind.PodAxes[pod]);
                foreach (Transform node in Nodes[pod])
                {
                    if (node != null)
                        node.localRotation = turn;
                }
            }
        }

        internal void Turn(int state) => Turn((state & 1) != 0 ? 1f : 0f, (state & 2) != 0 ? 1f : 0f);
    }

    // A node under `body` hung on the pod nearest it across instead, where it stands with that pod down. The pod, 0 or 1;
    // -1: the model has none.
    private static int HangOnPod(Transform node, Transform body, PodNodes pods)
    {
        Matrix4x4 toBody = new Placed(pods.Root, body).InRoot().inverse;
        Matrix4x4 its = Matrix4x4.TRS(node.localPosition, node.localRotation, Vector3.one);
        int nearest = -1;
        Matrix4x4 nearestDown = Matrix4x4.identity;
        for (int pod = 0; pod < 2; pod++)
        {
            if (pods.Nodes[pod].Count == 0)
                continue;
            Transform hinge = pods.Nodes[pod][0];
            Matrix4x4 down = toBody * new Placed(pods.Root, hinge.parent).InRoot() * Matrix4x4.TRS(hinge.localPosition, Quaternion.identity, hinge.localScale);
            if (nearest >= 0 && Mathf.Abs(down.m03 - its.m03) >= Mathf.Abs(nearestDown.m03 - its.m03))
                continue;
            nearest = pod;
            nearestDown = down;
        }
        if (nearest < 0)
            return -1;
        Matrix4x4 onPod = nearestDown.inverse * its;
        node.SetParent(pods.Nodes[nearest][0], false);
        node.localPosition = onPod.GetColumn(3);
        node.localRotation = onPod.rotation;
        return nearest;
    }

    // ---------------------------------------------------------------- the worn goggle

    private static PodNodes? _wornPods;
    private static string? _wornPodsItem;
    private static readonly float[] _podUp = new float[2];   // 0 down, 1 up
    private static int[] _lensPod = Array.Empty<int>();      // each lens's pod
    private static Placed[] _lensRestPlaced = Array.Empty<Placed>();
    private static readonly Matrix4x4[] _lensRestPlaces = new Matrix4x4[4];   // each lens from the camera as it stands with its pod down
    private static readonly List<GameObject> _onPods = new();                 // ours, hung on the model's pods

    // The worn goggle's lenses hung on its pods; those under the goggle itself stay, for the eyes are placed by them.
    private static void HangLenses(Transform body, Device kind, NightVisionDevice? device, Goggles item)
    {
        _lensPod = Array.Empty<int>();
        _wornPods = null;
        _wornPodsItem = null;
        if (device == null || !PodsTurned(kind))
            return;
        PodNodes pods = new(kind, device.transform);
        if (pods.Nodes[0].Count == 0 || pods.Nodes[1].Count == 0)
        {
            Il2.Once($"Eyepieces: {kind.Node} has no pods in its model; its eyepieces stay where they are.");
            return;
        }
        _wornPods = pods;
        // (Walking into the hideout again, a copy of the goggles is worn for a moment, with an id of its own.)
        _wornPodsItem = item.Night?.Item is { } its ? Original(its.Id.ToString()) : null;
        _lensPod = new int[_lensNodes.Length];
        _lensRest = _lensNodes;
        _lensNodes = new Transform[_lensRest.Length];
        for (int i = 0; i < _lensRest.Length; i++)
        {
            GameObject lens = new("Justachae lens " + i + " on its pod") { layer = body.gameObject.layer };
            lens.transform.SetParent(body, false);
            lens.transform.localPosition = _lensRest[i].localPosition;
            lens.transform.localRotation = _lensRest[i].localRotation;
            _lensPod[i] = HangOnPod(lens.transform, body, pods);
            _lensNodes[i] = lens.transform;
            _onPods.Add(lens);
        }
        if (_ownPods?.Pods == null || !Il2.Same(_ownPods.Pods.Root, pods.Root))
            _ownPods = new Preview { Switch = device, Pods = pods };
        int state = PodState(_wornPodsItem);
        _podUp[0] = (state & 1) != 0 ? 1f : 0f;
        _podUp[1] = (state & 2) != 0 ? 1f : 0f;
        pods.Turn(_podUp[0], _podUp[1]);
        Plugin.Log?.LogInfo($"Eyepieces: {kind.Node} ({_wornPodsItem}) worn with its {PodsSaid(state)}; lenses on pods {string.Join(" ", _lensPod)}.");
    }

    private static string PodsSaid(int state) => state switch { 0 => "pods down", 1 => "left pod up", 2 => "right pod up", _ => "pods both up" };

    // Each frame, worn: its keys, the easing.
    private static void UpdatePods()
    {
        if (_wornPods == null)
            return;
        int state = PodState(_wornPodsItem), was = state;
        if (_wornPodsItem != null)
        {
            if (PodLeftKey.IsDown())
                state ^= 1;
            if (PodRightKey.IsDown())
                state ^= 2;
            if (state != was)
            {
                SavePodState(_wornPodsItem, state);
                Il2.Once($"Eyepieces: {_device.Node}: {PodsSaid(state)} by its key.");
            }
        }
        float step = Time.deltaTime / PodTravel;
        _podUp[0] = Mathf.MoveTowards(_podUp[0], (state & 1) != 0 ? 1f : 0f, step);
        _podUp[1] = Mathf.MoveTowards(_podUp[1], (state & 2) != 0 ? 1f : 0f, step);
        _wornPods.Turn(_podUp[0], _podUp[1]);
    }

    private static void ReleasePods()
    {
        _wornPods = null;
        _wornPodsItem = null;
        _podUp[0] = _podUp[1] = 0f;
        _lensPod = Array.Empty<int>();
        foreach (GameObject node in _onPods)
        {
            if (node != null)
                UnityEngine.Object.Destroy(node);
        }
        _onPods.Clear();
    }

    // The player's own body's goggles, whether or not this mod has them before the eyes now (the hideout seen from above): their
    // pods as kept, until the model goes.
    private static Preview? _ownPods;

    private static void KeepOwnPods(GameObject model)
    {
        if (DeviceOn(model, out Device kind, out NightVisionDevice? device, out Item? _) != null && ShownPods(kind, device) is { } pods)
            _ownPods = new Preview { Switch = device, Pods = pods };
    }

    private static void UpdateOwnPods()
    {
        if (_ownPods?.Pods == null)
            return;
        if (_ownPods.Pods.Root == null)
        {
            _ownPods = null;
            return;
        }
        if (_wornPods != null)
        {
            _ownPods.PodsVersion = _podsVersion;   // (turned there, eased)
            return;
        }
        if (NewCameraSwitch.Enabled)
            LayShownPods(_ownPods);
        else if (_ownPods.PodsVersion != -1)
        {
            // This mod switched off: down, as the game's own goggles have no such state; as kept again once it is back on.
            _ownPods.Pods.Turn(0);
            _ownPods.PodsVersion = -1;
        }
    }

    // A slot's model going from the player, to be anyone's next.
    private static void LetOwnPodsGo(Transform model)
    {
        if (_ownPods?.Pods == null || _ownPods.Pods.Root == null || !_ownPods.Pods.Root.IsChildOf(model))
            return;
        _ownPods.Pods.Turn(0);
        _ownPods = null;
    }

    private static float PodAngle(int tube) =>
        tube < _lensPod.Length && _lensPod[tube] >= 0 ? Mathf.SmoothStep(0f, 1f, _podUp[_lensPod[tube]]) * _device.PodSwing : 0f;

    private static float Gone(float angle) => Mathf.SmoothStep(0f, 1f, angle / PodFadeDegrees);
    // How far a tube's eyepiece is on its way off the eye: 0 down, 1 from PodFadeDegrees on.
    private static float PodGone(int tube) => Gone(PodAngle(tube));
    private static bool PodBare(int tube) => PodAngle(tube) >= 2f * PodFadeDegrees;

    // Both swung off the eyes: the goggles are before neither, the eyes bare, though they are flipped down.
    private static bool PodsBothAway => _lensPod.Length > CentreLensB && PodBare(CentreLensA) && PodBare(CentreLensB);

    // One of the two swung off its eye, or on its way: the one left (of two on their way, the less far), and the one going.
    private static bool PodMonocular(out int lone, out int raised)
    {
        lone = raised = CentreLensA;
        if (_lensPod.Length <= CentreLensB || PodsBothAway)
            return false;
        float a = PodAngle(CentreLensA), b = PodAngle(CentreLensB);
        if (a <= PodDownWithin && b <= PodDownWithin)
            return false;
        lone = a <= b ? CentreLensA : CentreLensB;
        raised = a <= b ? CentreLensB : CentreLensA;
        return true;
    }

    // How much the goggles are before one eye only (0 to 1), and how far that one is still before its eye: a monocular always,
    // and all the way. What is done for a goggle before one eye comes and goes by these, not at once.
    internal static float OneEyeShare => _device.Monocular ? 1f : PodMonocular(out _, out int raised) ? PodGone(raised) : 0f;
    internal static float LoneBefore => _device.Monocular ? 1f : PodMonocular(out int lone, out _) ? 1f - PodGone(lone) : 0f;

    // ---------------------------------------------------------------- where the goggle's parts are seen from

    private static readonly float[] _sideGone = new float[2];   // how far each side's eye has gone back to the camera, its eyepiece away
    private static int _leftPod = -1;
    private const float AgreeBy = 3f;                           // the halves agree once a pod is a third of the way gone

    // From where a part of the goggles is drawn in a half of the frame (0 the left eye's, 1 the right's). With both eyepieces
    // down, the half's own eye. With one away, the same in both, so that they agree where they meet: an eyepiece from its own
    // side's place, the rest from the side's whose eyepiece is away, which is the camera's.
    private static Vector3 PieceShift(Part part, int half, Vector3 leftShift, Vector3 rightShift)
    {
        Vector3 own = half == 0 ? leftShift : rightShift;
        if (_sideGone[0] <= 0f && _sideGone[1] <= 0f)
            return own;
        int side = part.Pod < 0 ? -1 : part.Pod == _leftPod ? 0 : 1;
        if (side == half)
            return own;
        float toOther = side < 0
            ? Mathf.SmoothStep(0f, 1f, _sideGone[1 - half] * AgreeBy) * (1f - _sideGone[half])
            : Mathf.SmoothStep(0f, 1f, Mathf.Max(_sideGone[0], _sideGone[1]) * AgreeBy);
        return Vector3.Lerp(own, half == 0 ? rightShift : leftShift, toOther);
    }

    // ---------------------------------------------------------------- the goggle shown elsewhere

    // A goggle on a model of the player shown apart, in an item's picture or its window: its pods as kept, laid once its item
    // is known (the model is given it a little after it is made) and again as a state changes.
    private static void LayShownPods(Preview shown)
    {
        if (shown.PodsVersion == _podsVersion || shown.Pods == null)
            return;
        shown.PodsItem ??= shown.Switch != null && shown.Switch._nightVision?.Item is { } item ? Original(item.Id.ToString()) : null;
        if (shown.PodsItem == null)
            return;
        shown.PodsVersion = _podsVersion;
        int state = PodState(shown.PodsItem);
        shown.Pods.Turn(state);
        if (state != 0)
            Il2.Once($"Eyepieces: on {(shown.Body != null ? "a model of the player shown apart" : "the player's own body, an item's picture or its window")}, {shown.Pods.Kind.Node} with its {PodsSaid(state)}.");
    }

    private static PodNodes? ShownPods(Device kind, NightVisionDevice? device) => device != null && PodsTurned(kind) ? new PodNodes(kind, device.transform) : null;
}
