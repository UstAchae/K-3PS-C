using System;
using System.Collections.Generic;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using JsonType;
using UnityEngine;

namespace EFTNewCamera;

// The PVS-14's Norotos dual dovetail adapter has a shoe on two of its sides, and whichever goes into the mount decides
// the eye. The game gives the adapter one slot; here it has one for each shoe, of which only one can be taken: the game's
// own (the model's shoe, the right eye) and a second (the other shoe, the left eye). The server knows the second by its name
// only (server/ServerMod.cs); what goes into it is set here. It needs a bone, added to the adapter beside the first. A device in
// it turns the adapter, on whatever model it is (the worn one, a preview, an icon, a portrait: all made by the game's slot
// views), over to the other shoe: about the rail by AdapterTurn, moved by AdapterShift, from where the game has it.
// With the mod's master switch off the second slot is not shown and takes nothing, and a device in it is moved to the first.
// (DovetailSlots.cs for the SPT 5.0.0 line: hooked where native code can be. Into the templates as the game readies them,
// on a thread of its own, before anything is made of them; the bone as the first slot's is given out, just ahead of the
// second's turn.)
internal static class DovetailShoes
{
    private const string AdapterId = "5a16b93dfcdbcbcae6687261";
    private const string FirstSlot = "mod_nvg";
    private const string SecondSlot = "mod_nvg_left";
    private const float AdapterTurn = -108.9f;
    private static readonly Vector3 AdapterShift = new Vector3(0.0266f, -0.0401f, 0f);
    private static bool _devicesMoved;

    // The adapter's parts and bones, under its root, as the prefab has them; set as they are or over to the other shoe.
    private sealed class Pose
    {
        private readonly Transform _root;
        private readonly Transform[] _parts;
        private readonly Vector3[] _positions;
        private readonly Quaternion[] _rotations;
        internal bool Alive => _root != null;

        internal Pose(Transform root)
        {
            _root = root;
            _parts = new Transform[root.childCount];
            _positions = new Vector3[_parts.Length];
            _rotations = new Quaternion[_parts.Length];
            for (int i = 0; i < _parts.Length; i++)
            {
                _parts[i] = root.GetChild(i);
                _positions[i] = _parts[i].localPosition;
                _rotations[i] = _parts[i].localRotation;
            }
        }

        internal void Set(bool turned)
        {
            Quaternion turn = Quaternion.AngleAxis(AdapterTurn, Vector3.forward);
            for (int i = 0; i < _parts.Length; i++)
            {
                if (_parts[i] == null)
                    continue;
                _parts[i].localPosition = turned ? AdapterShift + turn * _positions[i] : _positions[i];
                _parts[i].localRotation = turned ? turn * _rotations[i] : _rotations[i];
            }
        }
    }

    // By the root's own object; the pose keeps hold of it, so no other object comes to the same place meanwhile.
    private static readonly Dictionary<IntPtr, Pose> Poses = new();

    // Whatever goes wrong here stays here.
    private static void Safely(string what, Action act)
    {
        try
        {
            act();
        }
        catch (Exception e)
        {
            Il2.Once($"Dual dovetail: {what} failed (said once): {e}");
        }
    }

    private static bool IsAdapter(Item? item) => item != null && item.StringTemplateId == AdapterId;

    private static Slot? SlotOf(CompoundItem adapter, string id)
    {
        foreach (Slot slot in adapter.Slots)
        {
            if (slot.ID == id)
                return slot;
        }
        return null;
    }

    // The second slot on the adapter's template, before anything is made from it: a profile may have a device in it. The
    // server's own, which says nothing of what it takes, is put aside for one that takes what the first does.
    internal static void TemplatesPrefix(ItemTemplates __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailTemplates] = true;
        Safely("the second slot", () =>
        {
            if (!__instance.TryGetValue(new MongoID(AdapterId), out ItemTemplate found) || found?.TryCast<CompoundItemTemplate>() is not { } template)
            {
                Plugin.Log?.LogWarning("Dual dovetail: the adapter is not among the game's items; no second slot.");
                return;
            }
            var slots = new List<Slot>();
            foreach (Slot slot in template.Slots)
            {
                if (slot.ID != SecondSlot)
                    slots.Add(slot);
            }
            Slot? first = slots.Find(s => s.ID == FirstSlot);
            if (first == null)
            {
                Plugin.Log?.LogWarning("Dual dovetail: the adapter has no slot for a goggle; no second slot.");
                return;
            }
            slots.Add(new Slot(SecondSlot, first.Filters, false, first.MergeContainerWithChildren));
            template.Slots = slots.ToArray();
            Plugin.Log?.LogInfo("Dual dovetail: second slot added.");
        });
    }

    // The bone the game looks for by the slot's name, where the first slot's is (the adapter is what turns).
    internal static void BonePostfix(IContainer __0, Transform __1)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailBone] = true;
        if (__1 == null || __1.name != FirstSlot)
            return;
        Safely("the second bone", () =>
        {
            if (__0?.TryCast<Slot>() is not { } slot || !IsAdapter(slot.ParentItem))
                return;
            Transform root = __1.parent;
            if (root == null)
                return;
            if (root.Find(SecondSlot) != null)
            {
                // A model from the pool starts as the prefab has it, whatever it was last.
                SetAdapter(root, false);
                return;
            }
            Transform bone = new GameObject(SecondSlot).transform;
            bone.SetParent(root, false);
            bone.localPosition = __1.localPosition;
            bone.localRotation = __1.localRotation;
            bone.gameObject.layer = __1.gameObject.layer;
            List<IntPtr>? gone = null;
            foreach (KeyValuePair<IntPtr, Pose> pose in Poses)
            {
                if (!pose.Value.Alive)
                    (gone ??= new List<IntPtr>()).Add(pose.Key);
            }
            gone?.ForEach(key => Poses.Remove(key));
            Poses[root.Pointer] = new Pose(root);
            Il2.Once("Dual dovetail: second bone added.");
        });
    }

    // What is under the adapter's root is turned, not the root: the game places the root, on a mount or (the adapter alone,
    // as in its item view) by the viewer, and the other shoe should show in both.
    private static void SetAdapter(Transform root, bool secondShoe)
    {
        if (!Poses.TryGetValue(root.Pointer, out Pose? pose))
            return;
        pose.Set(secondShoe && NewCameraSwitch.Enabled);
        if (secondShoe)
            Il2.Once("Dual dovetail: a device in the second slot, the adapter turned over.");
    }

    // A device going into the adapter: which slot it is decides the shoe. (Only an adapter's root is known here.)
    internal static void InsertItemPostfix(ContainerCollectionView.SlotView __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailInsert] = true;
        if (Poses.Count == 0)
            return;
        Safely("turning the adapter", () =>
        {
            Transform? bone = __instance.Bone;
            Transform? root = bone != null ? bone.parent : null;
            if (root == null || !Poses.ContainsKey(root.Pointer))
                return;
            string name = bone!.name;
            if (name == SecondSlot || name == FirstSlot)
                SetAdapter(root, name == SecondSlot);
        });
    }

    internal static void RemoveItemPrefix(ContainerCollectionView.SlotView __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailRemove] = true;
        if (Poses.Count == 0)
            return;
        Safely("turning the adapter back", () =>
        {
            Transform? bone = __instance.Bone;
            Transform? root = bone != null ? bone.parent : null;
            if (root != null && Poses.ContainsKey(root.Pointer) && bone!.name == SecondSlot)
                SetAdapter(root, false);
        });
    }

    // One device at a time; moving it from one slot to the other is fine. The second takes nothing with the mod off.
    internal static void CheckConditionsPostfix(Slot __instance, Item __0, bool __1, ref Option<bool> __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailCheck] = true;
        if (__1 || __result == null || __result._Error_k__BackingField != null)
            return;
        string id = __instance.ID;
        if (id != FirstSlot && id != SecondSlot)
            return;
        try
        {
            if (__instance.ParentItem?.TryCast<CompoundItem>() is not { } adapter || !IsAdapter(adapter))
                return;
            if (id == SecondSlot && !NewCameraSwitch.Enabled)
            {
                __result = new Option<bool>(false, new Slot.ItemFiltersWontAllowError(__0, __instance));
                return;
            }
            Slot? other = SlotOf(adapter, id == FirstSlot ? SecondSlot : FirstSlot);
            if (other?.ContainedItem is { } there && !Il2.Same(there, __0))
                __result = new Option<bool>(false, new Slot.SlotNotEmptyError(__0, other));
        }
        catch (Exception e)
        {
            Il2.Once($"Dual dovetail: keeping it to one device failed (said once): {e}");
        }
    }

    // The two slots named for the eye they put the device before; the second not shown with the mod off.
    internal static void ShowPostfix(ModSlotView __instance, Slot __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailShow] = true;
        Safely("naming the slots", () =>
        {
            string? id = __0?.ID;
            if ((id != FirstSlot && id != SecondSlot) || !IsAdapter(__0!.ParentItem))
                return;
            if (!NewCameraSwitch.Enabled)
            {
                if (id == SecondSlot)
                    __instance.gameObject.SetActive(false);
                return;
            }
            string culture = LocalizationManager.Instance.Culture;
            bool chinese = culture.StartsWith("ch", StringComparison.OrdinalIgnoreCase) || culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            __instance._slotName.text = id == FirstSlot ? (chinese ? "右眼" : "RIGHT EYE") : (chinese ? "左眼" : "LEFT EYE");
        });
    }

    // With the mod off, the player's devices in second slots go to the first, as the game knows them. Once the player's
    // inventory is there, each time the switch goes off.
    private static float _nextLook;

    internal static void Update()
    {
        if (NewCameraSwitch.Enabled)
        {
            _devicesMoved = false;
            return;
        }
        if (_devicesMoved || Time.unscaledTime < _nextLook)
            return;
        _nextLook = Time.unscaledTime + 0.5f;
        InventoryController? controller = NewCameraSwitch.MainPlayer?.InventoryController;
        if (controller == null && TarkovApplication.Exist(out TarkovApplication application))
            controller = application?._menuOperation?.InventoryController;
        if (controller == null)
            return;
        _devicesMoved = true;
        Safely("moving the devices back", () =>
        {
            MoveDevices(controller, controller.Inventory.Equipment);
            if (controller.Inventory.Stash != null)
                MoveDevices(controller, controller.Inventory.Stash);
        });
    }

    private static void MoveDevices(InventoryController controller, CompoundItem top)
    {
        var moving = new List<Item>();
        var items = new Il2CppSystem.Collections.Generic.List<Item>();
        ItemExtensions.GetAllItemsNonAlloc(top, items, false, true);
        foreach (Item item in items)
        {
            if (item.Parent?.TryCast<SlotItemAddress>()?.Slot is { } slot && slot.ID == SecondSlot && IsAdapter(slot.ParentItem))
                moving.Add(item);
        }
        foreach (Item item in moving)
        {
            if (item.Parent?.TryCast<SlotItemAddress>()?.Slot.ParentItem?.TryCast<CompoundItem>() is not { } adapter)
                continue;
            Slot? first = SlotOf(adapter, FirstSlot);
            if (first == null || first.ContainedItem != null)
                continue;
            OperationResult<MoveResult> moved = ItemManipulator.Move(item, first.CreateItemAddress(), controller, false);
            if (moved._Error_k__BackingField == null)
            {
                controller.RunNetworkTransaction(moved.Value.Cast<IOperationResult>(), null);
                Plugin.Log?.LogInfo("Dual dovetail: a device moved back to the first slot (the mod is off).");
            }
            else
                Plugin.Log?.LogWarning("Dual dovetail: a device not moved back to the first slot: " + moved._Error_k__BackingField.ToString());
        }
    }
}
