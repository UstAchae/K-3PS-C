using System;
using System.Collections.Generic;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using UnityEngine;

namespace EFTNewCamera;

// The PVS-14's Norotos dual dovetail adapter has a shoe on two of its sides, and whichever goes into the helmet's mount
// decides the eye. As the user set it out (2026-12-24): the mount has the two places, and the adapter goes into one of them
// with the goggle on it. The game's own slot of the mount is the right eye's; the second, for the adapter alone, the left
// eye's. Only one of the two can be taken. The server knows the second by its name (server/ServerMod.cs); what goes into it
// is set here. It needs a bone, added to the mount beside the first. An adapter in it is turned, on whatever model it is
// (the worn one, a preview, an icon, a portrait: all made by the game's slot views), over to its other shoe: about the rail
// by AdapterTurn, moved by AdapterShift, from where the game has it.
// With the mod's master switch off the second slot is not shown and takes nothing, and an adapter in it is moved to the first.
// (DovetailSlots.cs for the SPT 5.0.0 line, where the second slot was the adapter's own. Into the templates as the game
// readies them, on a thread of its own, before anything is made of them; the bone as the first slot's is given out, just
// ahead of the second's turn.)
internal static class DovetailShoes
{
    private const string AdapterId = "5a16b93dfcdbcbcae6687261";
    // The mounts that take the adapter: the Norotos TATM and the Wilcox L4 G24 (coyote).
    private static readonly string[] MountIds = { "5a16b8a9fcdbcb00165aa6ca", "689b8883b49f27df1c0873f8" };
    private const string FirstSlot = "mod_nvg";
    private const string SecondSlot = "mod_nvg_left";
    private const float AdapterTurn = -108.9f;
    private static readonly Vector3 AdapterShift = new Vector3(0.0266f, -0.0401f, 0f);
    private static bool _adaptersMoved;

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

    private static bool IsMount(Item? item) => item != null && Array.IndexOf(MountIds, item.StringTemplateId) >= 0;

    private static Slot? SlotOf(CompoundItem mount, string id)
    {
        foreach (Slot slot in mount.Slots)
        {
            if (slot.ID == id)
                return slot;
        }
        return null;
    }

    // The second slot on the mounts' templates, before anything is made from them: a profile may have an adapter in it. The
    // server's own, which says nothing of what it takes, is put aside for one that takes the adapter only.
    internal static void TemplatesPrefix(ItemTemplates __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailTemplates] = true;
        foreach (string mount in MountIds)
            Safely("the second slot", () => AddSlot(__instance, mount));
    }

    private static void AddSlot(ItemTemplates templates, string mount)
    {
        if (!templates.TryGetValue(new MongoID(mount), out ItemTemplate found) || found?.TryCast<CompoundItemTemplate>() is not { } template)
        {
            Plugin.Log?.LogWarning($"Dual dovetail: the mount {mount} is not among the game's items; no second slot.");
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
            Plugin.Log?.LogWarning($"Dual dovetail: the mount {mount} has no slot for goggles; no second slot.");
            return;
        }
        var takes = new ItemFilter { Filter = new Il2CppReferenceArray<MongoID>(new[] { new MongoID(AdapterId) }) };
        slots.Add(new Slot(SecondSlot, new Il2CppReferenceArray<ItemFilter>(new[] { takes }), false, first.MergeContainerWithChildren));
        template.Slots = slots.ToArray();
        Plugin.Log?.LogInfo($"Dual dovetail: second slot added to {mount}, takes {takes.Filter[0]}.");
    }

    // The bone the game looks for by the slot's name, where the mount's first is (the adapter is what turns). And an adapter
    // as it is made: how its prefab has it.
    internal static void BonePostfix(IContainer __0, Transform __1)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailBone] = true;
        if (__1 == null || __1.name != FirstSlot)
            return;
        Safely("the second bone", () =>
        {
            if (__0?.TryCast<Slot>() is not { } slot || slot.ParentItem is not { } item)
                return;
            Transform holder = __1.parent;
            if (holder == null)
                return;
            if (IsAdapter(item))
            {
                // A model from the pool starts as the prefab has it, whatever it was last.
                SetAdapter(holder, holder.parent != null && holder.parent.name == SecondSlot);
                return;
            }
            if (!IsMount(item) || holder.Find(SecondSlot) != null)
                return;
            Transform bone = new GameObject(SecondSlot).transform;
            bone.SetParent(holder, false);
            bone.localPosition = __1.localPosition;
            bone.localRotation = __1.localRotation;
            bone.gameObject.layer = __1.gameObject.layer;
            Il2.Once("Dual dovetail: second bone added.");
        });
    }

    // What is under the adapter's root is turned, not the root: the game places that, on the mount.
    private static void SetAdapter(Transform root, bool secondShoe)
    {
        if (!Poses.TryGetValue(root.Pointer, out Pose? pose) || !pose.Alive)
        {
            List<IntPtr>? gone = null;
            foreach (KeyValuePair<IntPtr, Pose> known in Poses)
            {
                if (!known.Value.Alive)
                    (gone ??= new List<IntPtr>()).Add(known.Key);
            }
            gone?.ForEach(key => Poses.Remove(key));
            Poses[root.Pointer] = pose = new Pose(root);
        }
        pose.Set(secondShoe && NewCameraSwitch.Enabled);
        if (secondShoe)
            Il2.Once("Dual dovetail: an adapter in the mount's second slot, turned over.");
    }

    // An adapter going into a mount: which slot it is decides the shoe.
    internal static void InsertItemPostfix(ContainerCollectionView.SlotView __instance, Item __0, GameObject __1)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailInsert] = true;
        if (__1 == null || !IsAdapter(__0))
            return;
        Safely("turning the adapter", () =>
        {
            Transform? bone = __instance.Bone;
            SetAdapter(__1.transform, bone != null && bone.name == SecondSlot);
        });
    }

    internal static void RemoveItemPrefix(ContainerCollectionView.SlotView __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailRemove] = true;
        if (Poses.Count == 0)
            return;
        Safely("turning the adapter back", () =>
        {
            Transform? bone = __instance.Bone, view = __instance.ItemView;
            if (bone != null && view != null && bone.name == SecondSlot && Poses.ContainsKey(view.Pointer))
                SetAdapter(view, false);
        });
    }

    // One of the two at a time; moving the adapter from one to the other is fine. The second takes nothing but the adapter, and
    // nothing with the mod off.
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
            if (__instance.ParentItem?.TryCast<CompoundItem>() is not { } mount || !IsMount(mount))
                return;
            if (id == SecondSlot && (!NewCameraSwitch.Enabled || !IsAdapter(__0)))
            {
                __result = new Option<bool>(false, new Slot.ItemFiltersWontAllowError(__0, __instance));
                return;
            }
            Slot? other = SlotOf(mount, id == FirstSlot ? SecondSlot : FirstSlot);
            if (other?.ContainedItem is { } there && !Il2.Same(there, __0))
                __result = new Option<bool>(false, new Slot.SlotNotEmptyError(__0, other));
        }
        catch (Exception e)
        {
            Il2.Once($"Dual dovetail: keeping it to one adapter failed (said once): {e}");
        }
    }

    // The second slot named for the eye it puts the goggle before; not shown with the mod off. (The first keeps the game's
    // name: it takes goggles for both eyes too.)
    internal static void ShowPostfix(ModSlotView __instance, Slot __0)
    {
        GamePatches.Ran[(int)GamePatches.Id.DovetailShow] = true;
        Safely("naming the slot", () =>
        {
            if (__0?.ID != SecondSlot || !IsMount(__0.ParentItem))
                return;
            if (!NewCameraSwitch.Enabled)
            {
                __instance.gameObject.SetActive(false);
                return;
            }
            string culture = LocalizationManager.Instance.Culture;
            bool chinese = culture.StartsWith("ch", StringComparison.OrdinalIgnoreCase) || culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            __instance._slotName.text = chinese ? "左眼" : "LEFT EYE";
        });
    }

    // With the mod off, the player's adapters in second slots go to the first, as the game knows them. Once the player's
    // inventory is there, each time the switch goes off.
    private static float _nextLook;

    internal static void Update()
    {
        if (NewCameraSwitch.Enabled)
        {
            _adaptersMoved = false;
            return;
        }
        if (_adaptersMoved || Time.unscaledTime < _nextLook)
            return;
        _nextLook = Time.unscaledTime + 0.5f;
        InventoryController? controller = NewCameraSwitch.MainPlayer?.InventoryController;
        if (controller == null && TarkovApplication.Exist(out TarkovApplication application))
            controller = application?._menuOperation?.InventoryController;
        if (controller == null)
            return;
        _adaptersMoved = true;
        Safely("moving the adapters back", () =>
        {
            MoveAdapters(controller, controller.Inventory.Equipment);
            if (controller.Inventory.Stash != null)
                MoveAdapters(controller, controller.Inventory.Stash);
        });
    }

    private static void MoveAdapters(InventoryController controller, CompoundItem top)
    {
        var moving = new List<Item>();
        var items = new Il2CppSystem.Collections.Generic.List<Item>();
        ItemExtensions.GetAllItemsNonAlloc(top, items, false, true);
        foreach (Item item in items)
        {
            if (item.Parent?.TryCast<SlotItemAddress>()?.Slot is { } slot && slot.ID == SecondSlot && IsMount(slot.ParentItem))
                moving.Add(item);
        }
        foreach (Item item in moving)
        {
            if (item.Parent?.TryCast<SlotItemAddress>()?.Slot.ParentItem?.TryCast<CompoundItem>() is not { } mount)
                continue;
            Slot? first = SlotOf(mount, FirstSlot);
            if (first == null || first.ContainedItem != null)
                continue;
            OperationResult<MoveResult> moved = ItemManipulator.Move(item, first.CreateItemAddress(), controller, false);
            if (moved._Error_k__BackingField == null)
            {
                controller.RunNetworkTransaction(moved.Value.Cast<IOperationResult>(), null);
                Plugin.Log?.LogInfo("Dual dovetail: an adapter moved back to the first slot (the mod is off).");
            }
            else
                Plugin.Log?.LogWarning("Dual dovetail: an adapter not moved back to the first slot: " + moved._Error_k__BackingField.ToString());
        }
    }
}
