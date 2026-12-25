using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using TMPro;
using UnityEngine;

namespace EFTNewCamera;

// Checking a magazine or the chamber.
//
// The game shows a magazine's count, and marks it as checked, only in the first-person view (FirstPersonView has the check
// run so). The count is the game's own panel, with its words, lettering, fading and timing; only its place changes: while
// it shows a check, its text is kept centred on the top round in the magazine, following it through the animation, and it
// goes back to its corner after. A gun whose magazine does not come out (a shotgun's tube, a revolver's cylinder) has it on
// the chamber, in the receiver: the top round of a tube is far up by the muzzle. With neither to follow it stays in the
// corner. Checking the chamber shows nothing in the game, only the animation: here the same panel names what is in the
// chamber, at the ejection port.
internal static class MagazineCount
{
    // Along the round from its base (patron_001's place: the magazine's own z, the round pointing to about z = 0), how
    // far is left to go at the place the text is centred on.
    private const float TowardTip = 0.4f;
    // The panel fades in 0.5 s, stays 3 s and fades out 0.5 s (BattleUIComponentAnimation).
    private const float StartedSeconds = 0.6f, MaxSeconds = 4.6f;
    // The panel is kept off the screen until its place has been found (up to 3.0.0 it stood in its corner first, and was seen to
    // jump from there to the magazine: the canvas is made before the camera is placed). Not found in this long: its corner.
    private const float OffScreen = 20000f, UnplacedSeconds = 1f;

    private static AmmoCountPanel? _panel;
    private static RectTransform? _panelRect, _canvasRect;
    private static Canvas? _canvas;
    private static CanvasGroup? _fading;
    private static Vector2 _corner;
    private static Player.AbstractHandsController? _hands;
    private static Transform? _round;
    private static bool _inMagazine, _following, _fromCheck, _placed;
    private static float _started;
    private static int _saidEnd;

    // The game about to show a check's count on its panel.
    internal static void DetailsPrefix(GamePlayerOwner __instance)
    {
        GamePatches.Ran[(int)GamePatches.Id.AmmoDetails] = true;
        if (!NewCameraSwitch.Enabled || __instance.Player is not { } player || !Il2.Same(player, NewCameraSwitch.MainPlayer))
            return;
        _fromCheck = true;
        Player.FirearmController? hands = player.HandsController?.TryCast<Player.FirearmController>();
        bool inMagazine = false;
        Follow(hands, hands != null ? FindPlace(hands, out inMagazine) : null, inMagazine);
    }

    internal static void DetailsFinalizer() => _fromCheck = false;

    // Keeps the panel's text on the place, from now until the panel has faded.
    private static void Follow(Player.AbstractHandsController? hands, Transform? place, bool inMagazine)
    {
        AmmoCountPanel? panel = place != null && MonoBehaviourSingleton<CommonUI>.Instantiated ? MonoBehaviourSingleton<CommonUI>.Instance.EftBattleUIScreen?._ammoCountPanel : null;
        StopFollowing();
        if (place == null || panel == null)
            return;
        if (!Il2.Same(panel, _panel))
        {
            _panel = panel;
            _panelRect = panel.transform.TryCast<RectTransform>();
            _canvas = panel.GetComponentInParent<Canvas>()?.rootCanvas;
            _canvasRect = _canvas != null ? _canvas.transform.TryCast<RectTransform>() : null;
            // (Its own field is filled in only as it is first shown: read from there before that, up to 3.0.0-dev.33, there was
            // nothing to tell the fading by, and the count went back to its corner after StartedSeconds.)
            _fading = panel.GetComponent<BattleUIComponentAnimation>() is { } fade && fade != null ? fade._canvasGroup : null;
        }
        if (_panelRect == null || _canvas == null || _canvasRect == null)
            return;
        _corner = _panelRect.anchoredPosition;
        _hands = hands;
        _round = place;
        _inMagazine = inMagazine;
        _started = Time.unscaledTime;
        _following = true;
        _placed = false;
        _panelRect.anchoredPosition = _corner + new Vector2(0f, -OffScreen);
    }

    // A chamber check that went ahead (the game's answer is true for a jam's handling too, which plays no check).
    internal static void ChamberPostfix(Player.FirearmController.Idling __instance, bool __result)
    {
        GamePatches.Ran[(int)GamePatches.Id.CheckChamber] = true;
        if (!__result || !NewCameraSwitch.Enabled || NewCameraSwitch.MainPlayer is not { } player)
            return;
        Player.FirearmController? hands = __instance.Controller;
        if (hands == null || !Il2.Same(player.HandsController, hands) || GamePlayerOwner.MyPlayer is null)
            return;
        Weapon? weapon = hands.Item?.TryCast<Weapon>();
        if (weapon == null || !weapon.HasChambers || weapon.MalfState?.State != Weapon.EMalfunctionState.None)
            return;

        Item? ammo = null;
        foreach (Slot slot in weapon.Chambers)
            if ((ammo = slot?.ContainedItem?.TryCast<Ammo>()) != null)
                break;
        GameObject? gun = hands.ControllerGameObject;
        Transform? port = gun != null ? Find(gun.transform, "shellport") ?? Find(gun.transform, "patron_in_weapon") : null;
        _fromCheck = true;
        try
        {
            Follow(hands, port, false);
            GamePlayerOwner.MyPlayer.ShowAmmoCountZeroingPanel(LocalizationExtensions.Localized(ammo != null ? ammo.Name : "Empty", (string)null!));
        }
        finally
        {
            _fromCheck = false;
        }
    }

    // Anything else the panel is asked to show (the zeroing, a fire mode) stays in its corner.
    internal static void PanelPrefix()
    {
        GamePatches.Ran[(int)GamePatches.Id.AmmoPanel] = true;
        if (!_fromCheck)
            StopFollowing();
    }

    private static Transform? Find(Transform root, string name)
    {
        Transform? found = TransformTools.FindTransformRecursive(root, name, false);
        return found != null ? found : null;
    }

    // Looked up once per check, under the gun in the hands.
    private static Transform? FindPlace(Player.FirearmController hands, out bool inMagazine)
    {
        inMagazine = false;
        GameObject? gun = hands.ControllerGameObject;
        if (gun == null)
            return null;
        if (hands.Item?.TryCast<Weapon>() is { } weapon && weapon.ReloadMode is Weapon.EReloadMode.ExternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport)
        {
            Transform? slot = Find(gun.transform, "mod_magazine"), top = slot != null ? Find(slot, "patron_001") : null;
            if (top != null)
            {
                inMagazine = true;
                return top;
            }
        }
        return Find(gun.transform, "patron_in_weapon");
    }

    // With the gun and the main camera in their places for this frame.
    internal static void Place(Camera camera)
    {
        if (!_following)
            return;
        float elapsed = Time.unscaledTime - _started;
        if (_panel == null || !NewCameraSwitch.Enabled || elapsed >= MaxSeconds || !_placed && elapsed >= UnplacedSeconds || elapsed >= StartedSeconds && _fading != null && _fading.alpha <= 0.001f)
        {
            if (_saidEnd++ < 6)
                Plugin.Log?.LogInfo($"Magazine check: back in its corner after {elapsed:0.0} s, the panel's alpha {(_fading != null ? _fading.alpha : -1f):0.00}.");
            StopFollowing();
            return;
        }
        // The magazine changed or the gun put away meanwhile: it stays where it was last, until faded.
        if (_round == null || !Il2.Same(NewCameraSwitch.MainPlayer?.HandsController, _hands))
        {
            if (!_placed)
                StopFollowing();
            return;
        }

        Vector3 place = _round.position;
        if (_inMagazine && _round.parent is { } magazine && magazine != null)
        {
            Vector3 local = magazine.InverseTransformPoint(place);
            place = magazine.TransformPoint(new Vector3(local.x, local.y, local.z * TowardTip));
        }
        Vector4 at = NightVisionEyepieces.WholeView(camera) * new Vector4(place.x, place.y, place.z, 1f);
        if (at.w <= 0f)
            return;
        // On the canvas's own plane, which fills the screen; the panel's text, as drawn, centred there.
        Rect screen = _canvasRect!.rect;
        Vector3 target = _canvasRect.TransformPoint(new Vector3(screen.x + screen.width * (0.5f + 0.5f * at.x / at.w), screen.y + screen.height * (0.5f + 0.5f * at.y / at.w), 0f));
        Vector3 shift = target - TextCentre(_panel);
        _panelRect!.position += shift;
        if (!_placed)
        {
            _placed = true;
            Il2.Once($"Magazine check: the count follows {_round.name}, first at {0.5f + 0.5f * at.x / at.w:0.00}, {0.5f + 0.5f * at.y / at.w:0.00} of the screen; canvas {_canvas!.renderMode}, {screen.width:0}x{screen.height:0}.");
        }
    }

    private static Vector3 TextCentre(AmmoCountPanel panel)
    {
        Vector3 centre = Centre(panel._ammoCount);
        if (panel._ammoDetails != null && panel._ammoDetails.gameObject.activeSelf)
            centre = (centre + Centre(panel._ammoDetails)) * 0.5f;
        return centre;
    }

    private static Vector3 Centre(TMP_Text text) => text.rectTransform.TransformPoint(text.textBounds.center);

    internal static void StopFollowing()
    {
        if (!_following)
            return;
        _following = false;
        if (_panelRect != null)
            _panelRect.anchoredPosition = _corner;
        _hands = null;
        _round = null;
    }
}
