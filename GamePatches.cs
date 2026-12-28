using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.Animations;
using EFT.CameraControl;
using EFT.Hideout;
using EFT.InputSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using RenderStackStructure.Core;
using RenderStackStructure.CrosshairFeatureStructure;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using UnityEngine;

namespace EFTNewCamera;

// Every game method this line patches, in one place. In native code a patch can go in and never run (the method built into
// its callers), without an error: each hook here says that it ran, and what has not run is said once in the log (Report). One not
// found, or whose machine code other methods share, is left out and said, and the rest still go in.
internal static class GamePatches
{
    // One flag per patched method, set by the hook itself (cheap: some run for every body, every frame).
    internal enum Id { PreCull, VisualPass, Movement, Look, IsVisible, RotateHead, SetStrategy, BodyRenders, SlotModel, SlotGoing, ItemDiff, ItemMade, IconHash, IconPivot, IconBounds, ItemWindow, ToPool, InteractionRay, Escape, HideoutView, HideoutArea, HideoutBack, HeldWeapon,
        SetAiming, Sights, FireMode, FireModeCheck, Shot, ShotVectors, Effectors, Strategy, RecoilStep, RecoilStepOld, AimDrain, HoldBreath, Command, MouseRate, Slowdown, Laser, Fov, Optics, OpticRefresh, AimChanged, Mark, ThermalMark, LensMark, OpticSync, AimSteady,
        ImageEffects, NightFilter, NightMask, NightBlur, HeatRender, HeatTone, AirLights, Upscale, UpscaleMade, DisplaySize, Grass, AimDot, HideoutNight, HideoutThermal, HideoutNightHandler, HideoutThermalHandler, HideoutNightButton, ScopeMask, ScopeLens, DovetailTemplates, DovetailBone, DovetailInsert, DovetailRemove, DovetailCheck, DovetailShow, Finder, FinderPack, EarlyPlace, AmmoDetails, CheckChamber, AmmoPanel, Visor, IrLight, IrLightOn, IrLightOff, RangePanel, FlareOn, HandsReady, Bindings, Count }

    internal static readonly bool[] Ran = new bool[(int)Id.Count];
    private static readonly (string Name, bool Expected)?[] Patched = new (string, bool)?[(int)Id.Count];

    internal static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid);
        // The camera, before anything of the frame is worked out from it.
        Patch(harmony, Id.PreCull, typeof(RenderStack), "OnCameraPreCull", new[] { typeof(Camera) }, true, prefix: Hook(typeof(NewCameraSwitch), nameof(NewCameraSwitch.RenderStackPreCull)));
        Patch(harmony, Id.EarlyPlace, typeof(RenderStack), "LateUpdate", Type.EmptyTypes, true, prefix: Hook(typeof(EarlyPlace), nameof(EarlyPlace.Prefix)));
        // The fisheye.
        Patch(harmony, Id.DisplaySize, AccessTools.PropertyGetter(typeof(DisplayPresenter), nameof(DisplayPresenter.ScreenSize)), "DisplayPresenter.ScreenSize", false, postfix: Hook(typeof(Fisheye), nameof(Fisheye.ScreenSizePostfix)));
        Patch(harmony, Id.Grass, typeof(GPUInstancer.GPUInstancerManager), "Update", Type.EmptyTypes, false, prefix: Hook(typeof(GrassView), nameof(GrassView.Prefix)), postfix: Hook(typeof(GrassView), nameof(GrassView.Postfix)));
        // The body and the head.
        Patch(harmony, Id.VisualPass, typeof(Player), "VisualPass", Type.EmptyTypes, true, postfix: Hook(typeof(AimArms), nameof(AimArms.VisualPassPostfix), Priority.Last));
        // (Player.MovementUpdate, which only calls this one, is built into its caller.)
        Patch(harmony, Id.Movement, typeof(MovementContext), "ManualUpdate", new[] { typeof(float) }, true, postfix: Hook(typeof(AimArms), nameof(AimArms.MovementUpdatePostfix)));
        Patch(harmony, Id.Look, typeof(Player), "Look", null, true,
            prefix: Hook(typeof(AimArms), nameof(AimArms.LookPrefix)), postfix: Hook(typeof(AimArms), nameof(AimArms.LookPostfix)));
        // (EFT 1.3.5's VisualPass no longer asks this for the player's own body, read from its machine code; others, as the
        // shot effects, still do.)
        Patch(harmony, Id.IsVisible, AccessTools.PropertyGetter(typeof(Player), nameof(Player.IsVisible)), "Player.IsVisible", false, postfix: Hook(typeof(AimArms), nameof(AimArms.VisiblePostfix)));
        Patch(harmony, Id.RotateHead, typeof(PlayerBones), "RotateHead", null, true,
            prefix: Hook(typeof(AimArms), nameof(AimArms.RotateHeadPrefix)), postfix: Hook(typeof(AimArms), nameof(AimArms.RotateHeadPostfix), Priority.Last));
        Patch(harmony, Id.SetStrategy, typeof(ProceduralWeaponAnimation), "SetStrategy", new[] { typeof(EPointOfView) }, false, prefix: Hook(typeof(AimArms), nameof(AimArms.SetStrategyPrefix)));
        Patch(harmony, Id.BodyRenders, typeof(PlayerBody), "UpdatePlayerRenders", null, true, postfix: Hook(typeof(BodyVisibility), nameof(BodyVisibility.UpdatePlayerRendersPostfix), Priority.Last));
        Patch(harmony, Id.SlotModel, typeof(PlayerBody.SlotView), "CreateAndParent", new[] { typeof(PlayerBody), typeof(GameObject) }, false, postfix: Hook(typeof(BodyVisibility), nameof(BodyVisibility.ParentEquipmentModelPostfix), Priority.Last));
        Patch(harmony, Id.SlotGoing, typeof(PlayerBody.SlotView), "DestroyCurrentModel", Type.EmptyTypes, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.SlotModelGoingPrefix)));
        Patch(harmony, Id.ItemDiff, typeof(ItemFactory), "GetDiff", null, false, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.ItemDiffPostfix)));
        Patch(harmony, Id.ItemMade, typeof(ItemFactory), "CreateItem", null, false, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.ItemMadePostfix)));
        Patch(harmony, Id.IconHash, typeof(IconsHash), "GetItemHash", null, false, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.IconHashPostfix)));
        Patch(harmony, Id.IconPivot, typeof(ItemIconCreator), "PoseModelByPivot", null, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.IconModelPrefix)));
        Patch(harmony, Id.IconBounds, typeof(ItemIconCreator), "PoseModelByBounds", null, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.IconModelPrefix)));
        // (Measured as it is put before the window's camera. Not PositionGameObject itself: it takes a value that may be none,
        // which a patch does not hand on as it was.)
        Patch(harmony, Id.ItemWindow, typeof(EFT.UI.WeaponModding.WeaponPreview), "GetBounds", new[] { typeof(GameObject) }, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.WindowModelPrefix)));
        Patch(harmony, Id.ToPool, typeof(EFT.AssetsManager.AssetPoolObject), "ReturnToPool", new[] { typeof(GameObject), typeof(bool) }, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.ToPoolPrefix)));
        // What is looked at.
        Patch(harmony, Id.InteractionRay, AccessTools.PropertyGetter(typeof(Player), nameof(Player.InteractionRay)), "Player.InteractionRay", true, prefix: Hook(typeof(InteractionRay), nameof(InteractionRay.Prefix)));
        // The hideout.
        Patch(harmony, Id.Escape, typeof(HideoutPlayerOwner), "TranslateExitScreenInput", null, false,
            prefix: Hook(typeof(HideoutEscape), nameof(HideoutEscape.Prefix)), finalizer: Hook(typeof(HideoutEscape), nameof(HideoutEscape.Finalizer)));
        Patch(harmony, Id.HideoutView, typeof(HideoutPlayerOwner), "SetPointOfView", null, false, prefix: Hook(typeof(HideoutAreaView), nameof(HideoutAreaView.ViewPrefix)));
        Patch(harmony, Id.HideoutArea, typeof(HideoutScreenRear), "EnterHideoutMode", null, false, prefix: Hook(typeof(HideoutAreaView), nameof(HideoutAreaView.EnterPrefix)));
        Patch(harmony, Id.HideoutBack, typeof(HideoutScreenOverlay), "EnterHideoutMode", null, false, postfix: Hook(typeof(HideoutAreaView), nameof(HideoutAreaView.LeavePostfix)));
        // The slot views' choice of what to show, the item worn or none while it is held: a compiler-made method, found by
        // what it takes and gives.
        List<MethodInfo> held = typeof(PlayerBody.SlotView).GetNestedTypes(AccessTools.all)
            .SelectMany(t => t.GetMethods(AccessTools.all | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType == typeof(Item) && m.GetParameters() is { Length: 2 } p && p[0].ParameterType == typeof(Item) && p[1].ParameterType == typeof(Item)).ToList();
        Patch(harmony, Id.HeldWeapon, held.Count == 1 ? held[0] : null, "SlotView's held-weapon choice", false, postfix: Hook(typeof(HideoutGear), nameof(HideoutGear.HeldPostfix)));
        // The aim.
        Patch(harmony, Id.SetAiming, typeof(PlayerAnimator), "SetAiming", new[] { typeof(bool) }, true, prefix: Hook(typeof(AimArms), nameof(AimArms.SetAimingPrefix)));
        Patch(harmony, Id.Sights, typeof(ProceduralWeaponAnimation), "FindAimTransforms", Type.EmptyTypes, true, postfix: Hook(typeof(Scopes), nameof(Scopes.DepthAsFirstPerson)));
        Patch(harmony, Id.Fov, typeof(CameraManagerRs), "SetFov", new[] { typeof(float), typeof(float), typeof(bool) }, false, prefix: Hook(typeof(AimFieldOfView), nameof(AimFieldOfView.SetFovPrefix)));
        Patch(harmony, Id.FireMode, typeof(FirearmsAnimator), "SetFireMode", null, false, postfix: Hook(typeof(AimArms), nameof(AimArms.FireModePostfix)));
        Patch(harmony, Id.FireModeCheck, typeof(FirearmsAnimator), "TriggerFiremodeCheck", Type.EmptyTypes, false, postfix: Hook(typeof(AimArms), nameof(AimArms.FireModeCheckPostfix)));
        Patch(harmony, Id.Shot, typeof(Player.FirearmController), "InitiateShot", null, false, postfix: Hook(typeof(AimArms), nameof(AimArms.BoltShotPostfix)));
        Patch(harmony, Id.ShotVectors, typeof(Player.FirearmController), "AdjustShotVectors", null, false, prefix: Hook(typeof(AimArms), nameof(AimArms.AdjustShotPrefix)));
        Patch(harmony, Id.AimDrain, typeof(Physical), "Aim", new[] { typeof(float) }, false, prefix: Hook(typeof(AimStamina), nameof(AimStamina.AimPrefix)));
        Patch(harmony, Id.HoldBreath, typeof(Physical), "HoldBreath", new[] { typeof(bool) }, false, postfix: Hook(typeof(AimStamina), nameof(AimStamina.HoldBreathPostfix)));
        Patch(harmony, Id.Command, typeof(FirearmHandsInputTranslator), "TranslateCommand", new[] { typeof(ECommand) }, true, prefix: Hook(typeof(GamePatches), nameof(CommandPrefix)));
        // The aim: the hands ready for it as in first person, and the key for it as set in the game.
        Patch(harmony, Id.HandsReady, typeof(Player.FirearmController), "IsHandsReadyToAim", Type.EmptyTypes, false, prefix: Hook(typeof(HandsReady), nameof(HandsReady.Prefix)), postfix: Hook(typeof(HandsReady), nameof(HandsReady.Postfix)));
        Patch(harmony, Id.Bindings, typeof(EFT.InputSystem.InputPreset), "UpdateBindings", null, false, postfix: Hook(typeof(AimKey), nameof(AimKey.BindingsPostfix)));
        Patch(harmony, Id.MouseRate, typeof(Player), "GetRotationMultiplier", Type.EmptyTypes, true, postfix: Hook(typeof(ChestStance), nameof(ChestStance.RotationPostfix)));
        Patch(harmony, Id.Slowdown, typeof(MovementContext), "SetAimingSlowdown", null, false, prefix: Hook(typeof(ChestStance), nameof(ChestStance.SlowdownPrefix)));
        // The magnified sights' pictures.
        Patch(harmony, Id.Optics, typeof(ProceduralWeaponAnimation), "UpdateOptics", new[] { typeof(bool) }, true, prefix: Hook(typeof(OpticPicture), nameof(OpticPicture.UpdateOpticsPrefix)), finalizer: Hook(typeof(OpticPicture), nameof(OpticPicture.UpdateOpticsFinalizer)));
        Patch(harmony, Id.OpticRefresh, typeof(CameraManagerRs), "RefreshCurrentOpticSight", Type.EmptyTypes, true, prefix: Hook(typeof(OpticPicture), nameof(OpticPicture.RefreshPrefix)), finalizer: Hook(typeof(OpticPicture), nameof(OpticPicture.RefreshFinalizer)));
        Patch(harmony, Id.AimChanged, typeof(ProceduralWeaponAnimation), "OnAimOrPoseChanged", new[] { typeof(bool) }, true, postfix: Hook(typeof(OpticPicture), nameof(OpticPicture.AimChangedPostfix)));
        Patch(harmony, Id.OpticSync, typeof(OpticCameraUpdaterRs), "SyncTransform", Type.EmptyTypes, false, postfix: Hook(typeof(OpticElevation), nameof(OpticElevation.SyncPostfix)));
        Patch(harmony, Id.AimSteady, typeof(CameraManagerRs), "UpdateAim", Type.EmptyTypes, true, postfix: Hook(typeof(SteadyMark), nameof(SteadyMark.UpdateAimPostfix)));
        // The rangefinder looked through.
        Patch(harmony, Id.Finder, typeof(PortableRangeFinderController.PortableRangeFinderIdling), "SetAiming", new[] { typeof(bool) }, false, prefix: Hook(typeof(RangefinderSight), nameof(RangefinderSight.AimPrefix)), postfix: Hook(typeof(RangefinderSight), nameof(RangefinderSight.AimPostfix)));
        Patch(harmony, Id.FinderPack, typeof(PortableRangeFinderController.PortableRangeFinderDropBackpackOperation), "SetAiming", new[] { typeof(bool) }, false, prefix: Hook(typeof(RangefinderSight), nameof(RangefinderSight.AimPrefix)), postfix: Hook(typeof(RangefinderSight), nameof(RangefinderSight.AimPostfix)));
        // The mark in them, as it is drawn.
        Patch(harmony, Id.Mark, typeof(CrosshairFeatureRenderer), "Render", Type.EmptyTypes, false, prefix: Hook(typeof(OpticElevation), nameof(OpticElevation.MarkPrefix)), finalizer: Hook(typeof(OpticElevation), nameof(OpticElevation.MarkFinalizer)));
        Patch(harmony, Id.ThermalMark, typeof(CrosshairEffect), "SetAdjustableProjectionMatrices", null, false, prefix: Hook(typeof(OpticElevation), nameof(OpticElevation.ThermalMarkPrefix)), finalizer: Hook(typeof(OpticElevation), nameof(OpticElevation.MarkFinalizer)));
        Patch(harmony, Id.LensMark, typeof(CrosshairEffect), "Render", null, false, prefix: Hook(typeof(LegacyReticle), nameof(LegacyReticle.DrawPrefix)), postfix: Hook(typeof(LegacyReticle), nameof(LegacyReticle.DrawPostfix)));
        // The night vision in the eyepieces.
        Patch(harmony, Id.ImageEffects, typeof(RenderStackStructure.Core.ImageEffects), "Render", Type.EmptyTypes, true, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.ImageEffectsPostfix)));
        Patch(harmony, Id.NightFilter, typeof(RenderStackStructure.ImageEffects.NightVisionStructure.NightVision), "Render", null, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.FilterPrefix)));
        Patch(harmony, Id.NightMask, typeof(RenderStackStructure.ImageEffects.TextureMaskStructure.TextureMask), "Render", null, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.MaskPrefix)));
        Patch(harmony, Id.NightBlur, typeof(DepthOfFieldController), "Apply", new[] { typeof(bool) }, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.BlurPrefix)));
        Patch(harmony, Id.AimDot, typeof(EFT.UI.ActionPanel), "SetInteractionButtonsPosition", new[] { typeof(bool) }, false, postfix: Hook(typeof(AimDot), nameof(AimDot.MovedPostfix)));
        // The thermal in the eyepieces.
        Patch(harmony, Id.HeatRender, typeof(RenderStackStructure.ThermalVisionStructure.ThermalVisionRenderer), "Render", Type.EmptyTypes, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.HeatRenderPrefix)));
        Patch(harmony, Id.AirLights, typeof(RenderStackStructure.VolumetricsStructure.VolumetricLightRenderer), "Render", Type.EmptyTypes, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.AirLightsPrefix)));
        Patch(harmony, Id.Upscale, typeof(RenderStackStructure.DLSS.DlssUpscaler), "Render", null, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.UpscalePrefix)), postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.UpscalePostfix)));
        Patch(harmony, Id.UpscaleMade, typeof(RenderStackStructure.DLSS.DlssRenderer), "Evaluate", null, false, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.EvaluatePostfix)));
        Patch(harmony, Id.HeatTone, typeof(RenderStackStructure.ImageEffects.TonemappingStructure.Tonemapping), "Render", null, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.TonePrefix)));
        Patch(harmony, Id.HideoutNight, HideoutNight.Choice(typeof(NightVisionComponent)), "HideoutPlayer's night-vision choice", false, prefix: Hook(typeof(HideoutNight), nameof(HideoutNight.NightVisionPrefix)));
        Patch(harmony, Id.HideoutThermal, HideoutNight.Choice(typeof(ThermalVisionComponent)), "HideoutPlayer's thermal choice", false, prefix: Hook(typeof(HideoutNight), nameof(HideoutNight.ThermalPrefix)));
        Patch(harmony, Id.HideoutNightHandler, typeof(HideoutPlayer), "NightVisionHandler", Type.EmptyTypes, false, prefix: Hook(typeof(HideoutNight), nameof(HideoutNight.HandlerPrefix)));
        Patch(harmony, Id.HideoutThermalHandler, typeof(HideoutPlayer), "ThermalVisionHandler", Type.EmptyTypes, false, prefix: Hook(typeof(HideoutNight), nameof(HideoutNight.ThermalHandlerPrefix)));
        Patch(harmony, Id.HideoutNightButton, typeof(HideoutScreenOverlay), "EnableNightVisionButton", Type.EmptyTypes, false, prefix: Hook(typeof(HideoutNight), nameof(HideoutNight.ButtonPrefix)));
        // The sight of the bare eye beside a goggle.
        Patch(harmony, Id.ScopeMask, typeof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer), "RecordScopeMask", Type.EmptyTypes, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.ScopeMaskPrefix)), postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.ScopeMaskPostfix)));
        Patch(harmony, Id.ScopeLens, typeof(RenderStackStructure.ScopeMaskRenderingStructure.ScopeOverlayRenderer), "RecordLens", Type.EmptyTypes, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.LensPrefix)));
        // The dual dovetail's second shoe.
        Patch(harmony, Id.DovetailTemplates, typeof(JsonType.ItemTemplates), "Init", Type.EmptyTypes, true, prefix: Hook(typeof(DovetailShoes), nameof(DovetailShoes.TemplatesPrefix)));
        Patch(harmony, Id.DovetailBone, typeof(ContainerCollectionView), "AddBone", null, true, postfix: Hook(typeof(DovetailShoes), nameof(DovetailShoes.BonePostfix)));
        Patch(harmony, Id.DovetailInsert, typeof(ContainerCollectionView.SlotView), "InsertItem", null, true, postfix: Hook(typeof(DovetailShoes), nameof(DovetailShoes.InsertItemPostfix)));
        Patch(harmony, Id.DovetailRemove, typeof(ContainerCollectionView.SlotView), "RemoveItem", null, false, prefix: Hook(typeof(DovetailShoes), nameof(DovetailShoes.RemoveItemPrefix)));
        Patch(harmony, Id.DovetailCheck, typeof(Slot), "CheckConditions", null, false, postfix: Hook(typeof(DovetailShoes), nameof(DovetailShoes.CheckConditionsPostfix)));
        Patch(harmony, Id.DovetailShow, typeof(EFT.UI.DragAndDrop.ModSlotView), "Show", new[] { typeof(Slot), typeof(ItemContext), typeof(ItemController), typeof(EFT.UI.ItemUiContext) }, false, postfix: Hook(typeof(DovetailShoes), nameof(DovetailShoes.ShowPostfix)));
        // The sway and the recoil.
        Patch(harmony, Id.Effectors, typeof(ProceduralWeaponAnimation), "ProcessEffectors", null, true, prefix: Hook(typeof(AimArms), nameof(AimArms.EveryFramePrefix)));
        Patch(harmony, Id.Strategy, typeof(ThirdPersonStrategy), "ProcessEffectors", null, true, prefix: Hook(typeof(AimArms), nameof(AimArms.BreatheAsFirstPerson)));
        Patch(harmony, Id.RecoilStep, typeof(EFT.Animations.NewRecoil.NewRecoilShotEffect), "FixedUpdate", null, false, prefix: Hook(typeof(AimArms), nameof(AimArms.NewRecoilStepPrefix)));
        Patch(harmony, Id.RecoilStepOld, typeof(OldRecoilShotEffect), "FixedUpdate", null, false, prefix: Hook(typeof(AimArms), nameof(AimArms.OldRecoilStepPrefix)));
        // The lasers on the player.
        Patch(harmony, Id.Laser, typeof(LaserBeam), "LateUpdate", Type.EmptyTypes, false, prefix: Hook(typeof(LaserReplay), nameof(LaserReplay.LateUpdatePrefix)));
        // A magazine's or the chamber's check, and what else the game keeps for the first-person view.
        Patch(harmony, Id.AmmoDetails, typeof(GamePlayerOwner), "PlayerOnOnShowAmmoDetails", null, false, prefix: Hook(typeof(MagazineCount), nameof(MagazineCount.DetailsPrefix)), finalizer: Hook(typeof(MagazineCount), nameof(MagazineCount.DetailsFinalizer)));
        Patch(harmony, Id.CheckChamber, typeof(Player.FirearmController.Idling), "CheckChamber", Type.EmptyTypes, false, postfix: Hook(typeof(MagazineCount), nameof(MagazineCount.ChamberPostfix)));
        Patch(harmony, Id.AmmoPanel, typeof(EFT.UI.AmmoCountPanel), "Show", new[] { typeof(string), typeof(string) }, false, prefix: Hook(typeof(MagazineCount), nameof(MagazineCount.PanelPrefix)));
        // The sights' range on the HUD.
        Patch(harmony, Id.RangePanel, typeof(GamePlayerOwner), "OnShowAmmoCountZeroingPanel", null, false, prefix: Hook(typeof(HudPanels), nameof(HudPanels.RangePrefix)));
        Patch(harmony, Id.Visor, typeof(RenderStackStructure.ImageEffects.VisorEffectStructure.VisorEffect), "Render", null, false, prefix: Hook(typeof(VisorFilter), nameof(VisorFilter.RenderPrefix)));
        // Infrared lights: which there are, and each camera's own say over them.
        Patch(harmony, Id.IrLight, typeof(EFT.Visual.IkLight), "OnPreCullLight", new[] { typeof(Camera) }, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.IrLightPrefix)));
        Patch(harmony, Id.IrLightOn, typeof(EFT.Visual.IkLight), "OnEnable", Type.EmptyTypes, false, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.IrLightOnPostfix)));
        Patch(harmony, Id.IrLightOff, typeof(EFT.Visual.IkLight), "OnDisable", Type.EmptyTypes, false, prefix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.IrLightOffPrefix)));
        // The signal flares that burn, for the T-7.
        Patch(harmony, Id.FlareOn, typeof(Il2CppSystems.Effects.FlareShotEffectAnimator), "OnEnable", Type.EmptyTypes, false, postfix: Hook(typeof(NightVisionEyepieces), nameof(NightVisionEyepieces.FlareOnPostfix)));
        FirstPersonView.Install(harmony);
        Plugin.Log?.LogInfo($"{Patched.Count(p => p != null)} of {Patched.Length} game methods patched.");
    }

    // The gun's commands, before the game takes them: the aim key's (ChestStance), then the range keys (CalibratedSight, OpticElevation).
    private static bool CommandPrefix(ref ECommand command, ref InputNode.ETranslateResult __result) =>
        ChestStance.TranslatePrefix(ref command, ref __result) && CalibratedSight.TranslatePrefix(command, ref __result)
        && OpticElevation.TranslatePrefix(command, ref __result);

    private static HarmonyMethod Hook(Type owner, string name, int priority = -1) => new(AccessTools.Method(owner, name)) { priority = priority };

    private static void Patch(Harmony harmony, Id id, Type type, string method, Type[]? parameters, bool expected, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? finalizer = null) =>
        Patch(harmony, id, AccessTools.DeclaredMethod(type, method, parameters), type.Name + "." + method, expected, prefix, postfix, finalizer);

    private static void Patch(Harmony harmony, Id id, MethodInfo? target, string name, bool expected, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? finalizer = null)
    {
        if (target == null)
        {
            Plugin.Log?.LogWarning($"Not patched ({name}): the game method was not found.");
            return;
        }
        if (target.CustomAttributes.Any(a => a.AttributeType.Name == "SharedBodyAttribute"))
        {
            Plugin.Log?.LogWarning($"Not patched ({name}): other game methods share its machine code.");
            return;
        }
        try
        {
            harmony.Patch(target, prefix: prefix, postfix: postfix, finalizer: finalizer);
            Patched[(int)id] = (name, expected);
        }
        catch (Exception e)
        {
            Plugin.Log?.LogError($"Patching {name} failed: {e}");
        }
    }

    // Said once the player has walked about for a while: which of the patched methods have run.
    internal static void Report()
    {
        string Names(bool ran, bool? expected) => string.Join(", ", Patched
            .Where((p, i) => p != null && Ran[i] == ran && (expected == null || p.Value.Expected == expected)).Select(p => p!.Value.Name));
        Plugin.Log?.LogInfo($"Patches run so far: {Names(true, null)}.");
        if (Names(false, true) is { Length: > 0 } never)
            Plugin.Log?.LogWarning($"Patched but never run (expected to by now): {never}.");
        if (Names(false, false) is { Length: > 0 } other)
            Plugin.Log?.LogInfo($"Not run yet (only at their own occasions): {other}.");
    }
}
