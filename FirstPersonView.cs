using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.CameraControl;
using HarmonyLib;
using Il2CppInterop.Runtime;

namespace EFTNewCamera;

// What the game does for its player only in the first-person view, which this mod keeps the player out of: the sounds one
// makes heard as one's own, a magazine's count, the fire mode's text, the compass's panel, the AGS-17's sight. While one of
// these runs, our player's view reads as first person, and as third again after it. The value is written where the game
// keeps it (PlayerBody.PointOfView's state), past the setter, so that nothing hears of a change. The places are those that
// read the view in 1.3.5's machine code; other players' own are read from their own bodies and stay as they are.
internal static unsafe class FirstPersonView
{
    private static Player? _player;
    private static PlayerBody? _body;
    private static Il2CppSystem.Object? _state;     // (held, so that the place written stays the game's)
    private static int* _view;
    private static bool _off;
    private static readonly HashSet<string> Ran = new();

    internal static void Install(Harmony harmony)
    {
        HarmonyMethod before = new(AccessTools.Method(typeof(FirstPersonView), nameof(Before))), after = new(AccessTools.Method(typeof(FirstPersonView), nameof(After)));
        int done = 0, all = 0;
        void Read(Type type, params string[] methods)
        {
            foreach (string name in methods)
            {
                all++;
                MethodInfo[] found = type.GetMethods(AccessTools.allDeclared).Where(m => m.Name == name).ToArray();
                // (PlayGearSound: the one with the bank reads it, the other calls that.)
                MethodInfo? target = found.Length == 1 ? found[0] : found.FirstOrDefault(m => m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == typeof(SoundBank));
                if (target == null || target.CustomAttributes.Any(a => a.AttributeType.Name == "SharedBodyAttribute"))
                {
                    Plugin.Log?.LogWarning($"First-person view: {type.Name}.{name} {(target == null ? "was not found" : "shares its machine code with others")}; it stays as the game has it in third person.");
                    continue;
                }
                try
                {
                    harmony.Patch(target, prefix: before, finalizer: after);
                    done++;
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogError($"First-person view: patching {type.Name}.{name} failed: {e}");
                }
            }
        }

        // One's own sounds.
        Read(typeof(Player), "PlaySpeechFromTime", "CreateNestedSource", "CreateSpeechSource", "CreateGearSource", "PlayInteractionSound", "StopInteractionSound",
            "DefaultPlay", "PlayStepSound", "PlayLandingSound", "PlaySoundBank", "PlayGearSound", "SpawnInHands", "GetSearchSource", "StateChangedHandler",
            "CalculateMovementVolumeDefaultMultiplier", "CalculateMovementRolloff", "PlayPrewarmSound", "PlayAtPoint", "PlaySelfStereo",
            "SetupSoundsFromFaceShieldComponent", "InitSeasonStepLayerController", "StartHeartbeat", "StartHeartbeatForTime");
        Read(typeof(Player._SupportAudioSourceCoroutine_d__755), "MoveNext");
        Read(typeof(BaseSoundPlayer.PlayerBridge), "get_PointOfView");
        Read(typeof(EmptyEffectController), "PlaySpecialSound");
        // What is shown.
        Read(typeof(Player.FirearmController.Idling), "CheckAmmo", "ShowFireMode");
        Read(typeof(Player), "SetPropVisibility");
        Read(typeof(GamePlayerOwner), "CompassStateChanged");
        Read(typeof(MovementContext.__c), "__cctor_b__824_3");
        // A sprint's steps; the first-person gun's own step frequency, which the sprint also sets, is left alone.
        all++;
        MethodInfo? sprint = AccessTools.DeclaredMethod(typeof(Player._Sprint_d__798), "MoveNext");
        if (sprint != null)
        {
            harmony.Patch(sprint, prefix: new HarmonyMethod(AccessTools.Method(typeof(FirstPersonView), nameof(BeforeSprint))), finalizer: new HarmonyMethod(AccessTools.Method(typeof(FirstPersonView), nameof(AfterSprint))));
            done++;
        }
        Plugin.Log?.LogInfo($"First-person view: {done} of {all} of the game's readings of it take our player as in first person.");
    }

    // Where our player's view is kept; null while it cannot be told.
    private static int* Place()
    {
        Player? player = NewCameraSwitch.Enabled && !_off ? NewCameraSwitch.MainPlayer : null;
        if (player is null)
            return null;
        if (Il2.Same(_player, player))
            return _view;
        PlayerBody? body = player.PlayerBody;
        if (body is null || body.PointOfView is not { } state)
            return null;
        _view = null;
        _player = player;
        _body = body;
        _state = state;
        IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(IL2CPP.il2cpp_object_get_class(state.Pointer), "CurrentState");
        int at = field != IntPtr.Zero ? (int)IL2CPP.il2cpp_field_get_offset(field) : 0;
        int* place = (int*)(state.Pointer + at);
        // Only if it is the view that stands there.
        if (at <= 0 || *place != (int)player.PointOfView)
        {
            _off = true;
            Plugin.Log?.LogWarning($"First-person view: the view was not found where it should be kept (offset {at}); one's own sounds and the checks stay as in third person.");
            return null;
        }
        _view = place;
        return place;
    }

    internal static void Before(MethodBase __originalMethod, out bool __state)
    {
        int* place = Place();
        __state = place != null && *place == (int)EPointOfView.ThirdPerson;
        if (!__state)
            return;
        *place = (int)EPointOfView.FirstPerson;
        if (Ran.Add(__originalMethod.Name))
            Plugin.Log?.LogInfo($"First-person view: {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} ran as in first person.");
    }

    internal static void After(bool __state)
    {
        if (__state && _view != null)
            *_view = (int)EPointOfView.ThirdPerson;
    }

    internal static void BeforeSprint(Player._Sprint_d__798 __instance, MethodBase __originalMethod, out (bool Ours, float Frequency) __state)
    {
        __state = default;
        if (!Il2.Same(__instance.__4__this, NewCameraSwitch.MainPlayer))
            return;
        Before(__originalMethod, out bool ours);
        __state = (ours, ours && _player!.ProceduralWeaponAnimation?.Walk is { } walk ? walk.StepFrequency : 0f);
    }

    internal static void AfterSprint((bool Ours, float Frequency) __state)
    {
        if (!__state.Ours)
            return;
        After(true);
        if (_player!.ProceduralWeaponAnimation?.Walk is { } walk)
            walk.StepFrequency = __state.Frequency;
    }

    // The mod let go of the player, or another one came.
    internal static void Forget()
    {
        _player = null;
        _body = null;
        _state = null;
        _view = null;
    }
}
