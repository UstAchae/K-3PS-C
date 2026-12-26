using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// The two eyes at the eyepieces: how far each half of the frame's eye stands to its own lens, the map of the lenses as
// that eye sees them (which tube a pixel looks into, and how well), and where across the frame the one eye's view gives
// way to the other's.
// (From NightVisionEyes.cs for the SPT 5.0.0 line.)
internal static partial class NightVisionEyepieces
{
    internal static float EyeNearPlane = 0.00001f;
    private static float EyeNear => Mathf.Clamp(EyeNearPlane, 0.00001f, 0.05f);
    private const float LensMapRange = 1f;
    private const float Overscan = 0.06f;           // each eye's view past the middle of the frame, as a share of it
    private const float TubeFieldFade = 5f;         // the field fades out over this past its edge (half the device's FieldDegrees)
    private const float TubeRectFade = 0.012f;      // in tangent
    private const float DistortionNear = 0.03f, DistortionFar = 0.15f;   // none at the eyecup; full well back from it
    private const float ApartWidest = 30f, ApartWidestFade = 10f;        // degrees, the two glasses' radii together
    private const float RayFar = 2f;                // m: the lines of sight's frame (only their direction counts)
    private const float EyeClear = 0.002f;          // m: an eye kept this far before its eyepiece's rim
    private const float HalfFeather = 0.05f;        // of the frame's height
    private const float MaxEyeDistance = 0.3f;      // the camera at the goggles' mount, not a free camera elsewhere
    private static float RayNear => Mathf.Max(EyeNear, RayFar / 2e5f);

    private static int[] Ids(params string[] names) => Array.ConvertAll(names, n => Shader.PropertyToID(n));

    private static readonly int[] TubeAxisIds = Ids("_TubeAxis0", "_TubeAxis1", "_TubeAxis2", "_TubeAxis3");
    private static readonly int[] LensPointIds = Ids("_Lens0", "_Lens1", "_Lens2", "_Lens3"), AxisIds = Ids("_Axis0", "_Axis1", "_Axis2", "_Axis3");
    private static readonly int[] LensFloorIds = Ids("_LensFloor0", "_LensFloor1", "_LensFloor2", "_LensFloor3");
    private static readonly int[] PupilIds = Ids("_Pupil0", "_Pupil1", "_Pupil2", "_Pupil3");
    private static readonly int[] EyeIds = Ids("_LeftEye", "_RightEye"), LensIds = Ids("_LeftLens", "_RightLens"), GlassIds = Ids("_LeftGlass", "_RightGlass");
    private static readonly int[] EyeInvVpIds = Ids("_EyeInvVP0", "_EyeInvVP1"), EyePosIds = Ids("_EyePos0", "_EyePos1"), EyeAimIds = Ids("_EyeAim0", "_EyeAim1");
    private static readonly int TubeFieldId = Shader.PropertyToID("_TubeField"), TubeRectId = Shader.PropertyToID("_TubeRect"), TubeUpId = Shader.PropertyToID("_TubeUp");
    private static readonly int NightVisionVpId = Shader.PropertyToID("_NightVisionVP"), OpeningId = Shader.PropertyToID("_Opening"), EyeId = Shader.PropertyToID("_Eye"), OpticsId = Shader.PropertyToID("_Optics");
    private static readonly int OverscanId = Shader.PropertyToID("_Overscan"), SplitId = Shader.PropertyToID("_Split"), EyeSpanId = Shader.PropertyToID("_EyeSpan"), LensClearId = Shader.PropertyToID("_LensClear");
    private static readonly int BareOverId = Shader.PropertyToID("_BareOver"), FeatherId = Shader.PropertyToID("_Feather"), FusedShareId = Shader.PropertyToID("_FusedShare");

    private static readonly RenderTexture?[] _lensMaps = new RenderTexture?[2], _glassMaps = new RenderTexture?[2];
    private static readonly Il2CppStructArray<RenderTargetIdentifier>?[] _lensTargets = new Il2CppStructArray<RenderTargetIdentifier>?[2];
    private static Material? _lensMapMaterial;
    private static Mesh? _card;
    private static CommandBuffer? _lensMapBuffer;
    private static Matrix4x4 _eyeInverse = Matrix4x4.identity;
    private static int _outWidth = 1, _outHeight = 1;   // the size the frame is shown at
    private static int _eyesFrame = -100;

    // Nothing of the eyepieces' picture is laid over the frame (the bare eye aims and leads, TwoEyesBlend.cs): this frame's
    // once the eyes are placed, the last one's before that.
    private const float LeastSeen = 0.004f;
    private static bool PictureUnseen => _eyesFrame >= Time.frameCount - 1 && !_thermalNow && _blend.PictureShare <= LeastSeen;
    // Nor of the goggles as their own eye sees them.
    private static bool GoggleViewUnseen => _blend.Mix >= 1f - LeastSeen && _blend.GoggleShare <= LeastSeen;
    private static float _fieldApart;
    private static Vector2 _lensAcross;
    private static float _lensAway;

    // The goggles are before the eyes, or on their way, and the camera is there to see them.
    private static bool LensesOn(Camera camera)
    {
        // (Both eyepieces swung off the eyes: these are bare, and the game draws the goggles, as with them flipped up.)
        if (_body == null || _lensNodes.Length == 0 || PodsBothAway || !BinocularOn && !Active || !ImageReady)
            return false;
        Vector3 mount = _rotator != null ? _rotator.transform.position : _body.position;
        return (mount - camera.transform.position).sqrMagnitude <= MaxEyeDistance * MaxEyeDistance;
    }

    // Where a tube looks: along its lens's axis, or its side tube as far outward as the real one.
    private static Vector3 FieldAxis(int tube)
    {
        Vector3 axis = -Forward(tube);
        if (_device.SideDegrees <= 0f || (tube & 1) == 0)
            return axis;
        Vector3 centre = -Forward(tube - 1);
        return Quaternion.AngleAxis(_device.SideDegrees, Vector3.Cross(centre, axis)) * centre;
    }

    private static Vector3 Forward(int tube) => ((Vector3)_lensPlaces[tube].GetColumn(2)).normalized;
    private static Vector3 Place(int tube) => _lensPlaces[tube].GetColumn(3);
    private static Vector3 Glass(int tube) => _lensPlaces[tube].MultiplyPoint3x4(_lensFloors[tube]);
    // Where they stand with their pods down: the eyes are placed by these, whether or not one has swung away (EyepiecePods.cs).
    private static Vector3 RestForward(int tube) => ((Vector3)_lensRestPlaces[tube].GetColumn(2)).normalized;
    private static Vector3 RestPlace(int tube) => _lensRestPlaces[tube].GetColumn(3);
    private static Vector3 RestGlass(int tube) => _lensRestPlaces[tube].MultiplyPoint3x4(_lensFloors[tube]);
    private static float Scale => _slotFromCamera.GetColumn(0).magnitude;

    // Before the main camera renders, its projection as it is drawn with: all that the eyepieces need of this frame, and
    // the goggles drawn.
    private static void PrepareEyes(Camera camera)
    {
        Material composite = _binocular!;
        Vector3 position = camera.transform.position;
        // (What the frame is of, and the view the eyepieces are laid out by: another one while the camera is narrowed to a
        // thermal screen, EyepieceThermal.cs.)
        composite.SetMatrix(NightVisionVpId, camera.nonJitteredProjectionMatrix * camera.worldToCameraMatrix);
        Quaternion seen = SeenTurn(camera);
        Vector3 right = seen * Vector3.right;
        Matrix4x4 steady = SeenProjection(camera), turned = SeenView(camera);
        float scale = Scale;

        for (int i = 0; i < 4; i++)
            composite.SetVector(TubeAxisIds[i], FieldAxis(i));
        float halfField = _device.FieldDegrees * 0.5f;
        composite.SetVector(TubeFieldId, new Vector4(Mathf.Cos((halfField + TubeFieldFade) * Mathf.Deg2Rad), Mathf.Cos(halfField * Mathf.Deg2Rad), 0f, 0f));
        Vector2 rect = _device.FieldRect;
        composite.SetVector(TubeRectId, rect.x > 0f ? new Vector4(Mathf.Tan(rect.x * 0.5f * Mathf.Deg2Rad), Mathf.Tan(rect.y * 0.5f * Mathf.Deg2Rad), TubeRectFade, 0f) : Vector4.zero);
        composite.SetVector(TubeUpId, seen * Vector3.up);

        // Which eyecup is the left one, against the view.
        float a = Vector3.Dot(RestPlace(CentreLensA), right), b = Vector3.Dot(RestPlace(CentreLensB), right);
        NoteEyes(a + CameraPosition.Horizontal, b + CameraPosition.Horizontal);
        bool one = _device.Monocular;
        if (one)
            TwoEyes.SeeLens(a + CameraPosition.Horizontal);
        // (Two eyepieces, one of them swung off its eye, or on its way.)
        bool podMono = PodMonocular(out int lone, out int raised);
        if (podMono)
            TwoEyes.SeeLens((lone == CentreLensA ? a : b) + CameraPosition.Horizontal);
        // A goggle before one eye, the bare eye aiming: how the two eyes' views are laid together (TwoEyesBlend.cs).
        _blend = TwoEyes.Device(true, one);
        int leftTube = a <= b ? CentreLensA : CentreLensB, rightTube = a <= b ? CentreLensB : CentreLensA;
        _lensAcross = new Vector2(Mathf.Min(a, b), Mathf.Max(a, b));
        _lensAway = Vector3.Dot(RestPlace(CentreLensA), seen * Vector3.forward);

        // Each eye moved toward its own lens, as far as the goggles are down.
        float comesIn = Mathf.Lerp(EyeShift, 1f, _blend.Apart) * _split;
        Vector3 leftShift = right * (Mathf.Min(a, b) * comesIn), rightShift = right * (Mathf.Max(a, b) * comesIn);
        bool oneLeft = a + CameraPosition.Horizontal <= 0f;   // (one eyepiece: over which eye)
        bool loneLeft = lone == leftTube;
        _goggleEyeRight = one && !oneLeft || podMono && !loneLeft;
        // An eyepiece away: its side's eye goes back to the camera, as far as it has swung. (Not while the bare eye aims: each
        // half is then its own eye's whole view, laid one over the other.)
        _leftPod = leftTube < _lensPod.Length ? _lensPod[leftTube] : -1;
        _sideGone[0] = PodGone(leftTube) * (1f - _blend.Apart);
        _sideGone[1] = PodGone(rightTube) * (1f - _blend.Apart);
        Vector3 leftDown = leftShift, rightDown = rightShift;   // (as with both down)
        if (one)
        {
            // The goggle's eye at its eyepiece; the bare eye as far the other side of the head's middle, out to there with
            // the aim, and it too never past the eyepiece's mouth on the way.
            Vector3 goggle = KeptClear(CentreLensA, right * (a * comesIn), scale);
            Vector3 bare = KeptClear(CentreLensA, Vector3.Lerp(goggle, right * ((-a - 2f * CameraPosition.Horizontal) * comesIn), _blend.BareOut), scale);
            leftShift = oneLeft ? goggle : bare;
            rightShift = oneLeft ? bare : goggle;
        }
        else
        {
            leftDown = KeptClear(leftTube, leftShift, scale);
            rightDown = KeptClear(rightTube, rightShift, scale);
            leftShift = Vector3.Lerp(leftDown, Vector3.zero, _sideGone[0]);
            rightShift = Vector3.Lerp(rightDown, Vector3.zero, _sideGone[1]);
        }

        // The two glasses standing apart on the screen: each then shows its tube's whole field about its own middle. As one
        // round field where they meet, the lines of sight are the screen's.
        // (With one of them away the other is one eye's, as a monocular: its lines are the screen's.)
        Vector3 leftGlass = RestGlass(leftTube), rightGlass = RestGlass(rightTube);
        Vector3 leftLine = (leftGlass - leftDown).normalized, rightLine = (rightGlass - rightDown).normalized;
        float podAway = Mathf.SmoothStep(0f, 1f, Mathf.Max(PodGone(leftTube), PodGone(rightTube)) * AgreeBy);
        float Radius(int tube, Vector3 glass, Vector3 shift) => Mathf.Atan2(_lensFloors[tube].w * scale, Mathf.Max((glass - shift).magnitude, 1e-4f));
        float together = Radius(leftTube, leftGlass, leftDown) + Radius(rightTube, rightGlass, rightDown);
        _fieldApart = one || together <= 1e-4f ? 0f
            : (1f - podAway) * Mathf.SmoothStep(0f, 1f, (Vector3.Angle(leftLine, rightLine) * Mathf.Deg2Rad / together - 0.8f) / 0.2f)
                * (1f - Mathf.SmoothStep(0f, 1f, (together * Mathf.Rad2Deg - ApartWidest) / ApartWidestFade));
        // (Not while they are still turned well away, on their way down.)
        float Aimed(Vector3 axis, Vector3 line) => _fieldApart * Mathf.Clamp01(_split) * (1f - Mathf.SmoothStep(0f, 1f, (Vector3.Angle(axis, line) - 25f) / 15f));
        Vector3 leftAxis = -RestForward(leftTube), rightAxis = -RestForward(rightTube);
        composite.SetVector(EyeAimIds[0], (leftAxis - leftLine) * Aimed(leftAxis, leftLine));
        composite.SetVector(EyeAimIds[1], (rightAxis - rightLine) * Aimed(rightAxis, rightLine));

        float split = one ? (oneLeft ? 2f + Overscan : -1f - Overscan)
            : Mathf.Clamp(0.5f * (Across(steady, seen, leftGlass - leftDown) + Across(steady, seen, rightGlass - rightDown)), 0.2f, 0.8f);
        // One eyepiece away: the one left has the whole frame, over the first third of the swing.
        if (podMono)
            split = Mathf.Lerp(split, loneLeft ? 1f + Overscan : -Overscan, Mathf.SmoothStep(0f, 1f, PodGone(raised) * AgreeBy));
        FitMount(seen, scale);
        MeasureReach(seen, scale);
        composite.SetFloat(SplitId, split);
        composite.SetFloat(OverscanId, Overscan);
        composite.SetVector(EyeSpanId, new Vector4(1f, 1f, 0f, 0f));
        composite.SetFloat(LensClearId, 1f);
        composite.SetVector(BareOverId, new Vector4(_blend.BareBeforePicture, _goggleEyeRight ? 0f : 1f, _blend.PictureShare, 1f));
        composite.SetFloat(FeatherId, HalfFeather);
        composite.SetFloat(FusedShareId, 0f);
        SetThermalMarks(composite, leftTube, rightTube);

        Matrix4x4 projection = Planes(steady, EyeNear, LensMapRange);
        _eyeInverse = (Planes(steady, RayNear, RayFar) * turned).inverse;
        for (int side = 0; side < 2; side++)
        {
            Vector3 shift = side == 0 ? leftShift : rightShift;
            RenderTexture lensMap = Target(_lensMaps, side, 24, RenderTextureFormat.ARGB32, "Justachae NVG lens map");
            RenderTexture glassMap = Target(_glassMaps, side, 0, RenderTextureFormat.RG16, "Justachae NVG glass map");
            // Only the part of the frame that eye's view is used in (all of it, the two laid over each other).
            bool whole = _blend.Mix > 0f || TwoEyes.GunHidden;
            float from = side == 0 || whole ? 0f : Mathf.Clamp(Mathf.Floor((split - Overscan * 0.5f) * _outWidth) - 8f, 0f, _outWidth);
            float to = side == 0 && !whole ? Mathf.Clamp(Mathf.Ceil((split + Overscan * 0.5f) * _outWidth) + 8f, 0f, _outWidth) : _outWidth;
            DrawLensMap(side, lensMap, glassMap, shift, right, seen * Vector3.up, turned, projection, from, to, scale);
            int tube = side == 0 ? leftTube : rightTube;
            float eyeBack = Mathf.InverseLerp(DistortionNear, DistortionFar, (RestPlace(tube) - shift).magnitude / scale);
            Vector3 eye = position + shift;
            composite.SetTexture(EyeIds[side], Texture2D.blackTexture);
            composite.SetTexture(LensIds[side], lensMap);
            composite.SetTexture(GlassIds[side], glassMap);
            composite.SetMatrix(EyeInvVpIds[side], _eyeInverse);
            composite.SetVector(EyePosIds[side], new Vector4(eye.x, eye.y, eye.z, eyeBack));
        }
        _eyesFrame = Time.frameCount;
        if (_thermalNow)
        {
            _motionFrame = -100;   // (the device is not in the frame: all about the screen is its inside, by a light of its own)
            DrawHousing(composite, seen, leftShift, rightShift, turned, projection);
        }
        else if (_blend.Mix > 0f || TwoEyes.GunHidden)
            DrawLaid(camera, leftShift, rightShift, split);
        else
            DrawAhead(camera, leftShift, rightShift, split);
    }

    // A projection with other near and far planes.
    private static Matrix4x4 Planes(Matrix4x4 projection, float near, float far)
    {
        projection.m22 = -(far + near) / (far - near);
        projection.m23 = -2f * far * near / (far - near);
        return projection;
    }

    // An eye kept out of its eyepiece: held before the rim.
    private static Vector3 KeptClear(int tube, Vector3 shift, float scale)
    {
        Vector3 axis = RestForward(tube);
        float along = Vector3.Dot(shift - RestPlace(tube), axis);
        float rim = _device.CupYields ? 0f : Mathf.Max(_device.RimHeight, 0f);
        float least = (rim + EyeClear) * scale;
        if (along >= least)
            return shift;
        Il2.Once("Eyepieces: an eye held back before its eyepiece.");
        return shift + axis * ((least - along) * Mathf.Clamp01(_split));
    }

    // Whether the goggles can be brought to the eye by the player: then it has to be where the eyepiece is seen into.
    // (The T-7 too since dev.50, at the user's word: its screen lies behind an eyepiece as a tube's does.)
    private static bool PupilSet => _wornMount != null;

    // What the mount cannot make up for of the eye's height over the eyepieces is not held against them (a TATM at its top has
    // the PVS-31A too low for a third of the helmets): up to PupilBeyond. Worked out each frame.
    private const float PupilBeyond = 0.02f;
    private static float _pupilLift;

    private static void MeasureReach(Quaternion seen, float scale)
    {
        _pupilLift = 0f;
        if (!PupilSet)
            return;
        Vector3 axis = RestForward(CentreLensA), up = seen * Vector3.up;
        float above = Vector3.Dot(-RestPlace(CentreLensA), (up - axis * Vector3.Dot(up, axis)).normalized) / scale;
        _pupilLift = Mathf.Clamp(_wornMount!.OutOfReach(above), -PupilBeyond, PupilBeyond);
    }

    // The middle of a lens's exit pupil, from the eye that looks (the origin): an eye relief out on its axis; for an eye
    // nearer than that, where the eye is.
    private static Vector3 PupilAt(Vector3 point, Vector3 axis, Vector3 right, Vector3 up, float scale)
    {
        if (!PupilSet)
            return point + axis * (EyeRelief * scale);
        float away = Vector3.Dot(-point, axis);
        Vector3 across = (right - axis * Vector3.Dot(right, axis)).normalized;
        float aside = Mathf.Clamp(Vector3.Dot(-point, across), -PupilAcross * scale, PupilAcross * scale);
        return point + axis * Mathf.Clamp(away, 0f, EyeRelief * scale) + across * aside
            + (up - axis * Vector3.Dot(up, axis)).normalized * (_pupilLift * scale);
    }

    // A mount never set, worn for the first time: brought to the eye (MountRig.Fit). By the eyepiece as it stands from the
    // camera: how far the eye is above its axis, how far up the axis points toward the eye, and how far away it is.
    // On their way down already, by where they will stand once down (up to 3.0.0-dev.52 only then: they came down beside the
    // eye and slid to it, a second move; the user saw it).
    private static void FitMount(Quaternion seen, float scale)
    {
        if (_mountBroken || _wornMount == null || !_wornMount.Fitting || !PupilSet || !Active && !BinocularOn || CameraPosition.ViewAimed > 0f)
            return;
        Vector3 axis = RestForward(CentreLensA), eye = -RestPlace(CentreLensA), up = seen * Vector3.up;
        bool down = _split >= 0.999f;
        if (!down)
        {
            if (!TurnLeft(out Quaternion turn, out Vector3 hinge))
                return;
            hinge += (Vector3)_slotFromCamera.GetColumn(3) - _slot!.position;   // (from the camera, as the eyepieces are)
            axis = turn * axis;
            eye = -(hinge + turn * (-eye - hinge));
        }
        float away = Vector3.Dot(eye, axis);
        Vector3 square = (up - axis * Vector3.Dot(up, axis)).normalized;
        float rim = _device.CupYields ? 0f : Mathf.Max(_device.RimHeight, 0f);
        _wornMount.Fit(Vector3.Dot(eye, square) / scale, Mathf.Asin(Mathf.Clamp(Vector3.Dot(axis, up), -1f, 1f)) * Mathf.Rad2Deg,
            away / scale, Mathf.Max(EyeRelief, rim + EyeClear), down, quick: !Active);
    }

    // The turn the game has still to give the goggles until they are down, in the world, and about where; false while which end
    // is down is not known.
    private static bool TurnLeft(out Quaternion turn, out Vector3 hinge)
    {
        turn = Quaternion.identity;
        hinge = default;
        if (_rotator == null || !_flipSeenMoving || _rotator.RotatedTransform is not { } turned || turned == null || turned.parent is not { } frame || frame == null)
            return false;
        Quaternion off = _rotator.OffRotation, on = _rotator.OnRotation;
        Quaternion now = Quaternion.Slerp(off, on, _rotatorReversed ? 1f - _split : _split), world = frame.rotation;
        turn = world * ((_rotatorReversed ? off : on) * Quaternion.Inverse(now)) * Quaternion.Inverse(world);
        hinge = turned.position;
        return true;
    }

    private static float Across(Matrix4x4 projection, Quaternion seen, Vector3 to)
    {
        float z = Vector3.Dot(to, seen * Vector3.forward);
        return z <= 1e-4f ? 0.5f : 0.5f + 0.5f * projection.m00 * Vector3.Dot(to, seen * Vector3.right) / z;
    }

    // Where the worn eyepieces are from the head's middle: aiming, the eye goes behind the one it aims through.
    private static IntPtr _eyesOf;
    private static float _eyeLeft, _eyeRight;

    private static void NoteEyes(float acrossA, float acrossB)
    {
        if (_split < 0.999f)
            return;
        float left, right;
        if (_device.Monocular)
            left = right = Mathf.Abs(acrossA);
        else
        {
            left = -Mathf.Min(acrossA, acrossB);
            right = Mathf.Max(acrossA, acrossB);
        }
        if (left < 0.02f || left > 0.05f || right < 0.02f || right > 0.05f)
            return;   // not an eye's distance: the goggles not where they are worn
        _eyeLeft = left;
        _eyeRight = right;
        _eyesOf = _body!.Pointer;
    }

    // The eye from the head's middle on the side aimed with (-1 left, 1 right): behind the goggles' own lens when worn.
    internal static float EyeFromMiddle(float side, float otherwise) =>
        _body is not null && _eyesOf == _body.Pointer ? Mathf.Lerp(_eyeLeft, _eyeRight, 0.5f * (side + 1f)) : otherwise;

    private static void DrawLensMap(int side, RenderTexture target, RenderTexture glass, Vector3 shift, Vector3 right, Vector3 seenUp, Matrix4x4 view, Matrix4x4 projection, float from, float to, float scale)
    {
        Material material = _lensMapMaterial!;
        CommandBuffer buffer = _lensMapBuffer ??= new CommandBuffer { name = "Justachae NVG lens map" };
        buffer.Clear();
        buffer.SetRenderTarget(_lensTargets[side] ??= new Il2CppStructArray<RenderTargetIdentifier>(new[] { new RenderTargetIdentifier(target), new RenderTargetIdentifier(glass) }), new RenderTargetIdentifier(target));
        buffer.ClearRenderTarget(true, true, Color.clear);
        if (to - from >= 1f)
        {
            // From the eye: it is the origin. (Each side's own numbers: the buffer is run at once.)
            for (int i = 0; i < 4; i++)
            {
                Vector3 point = Place(i) - shift, floor = Glass(i) - shift;
                material.SetVector(LensPointIds[i], new Vector4(point.x, point.y, point.z, _lensFloors[i].w * scale));
                material.SetVector(LensFloorIds[i], floor);
                material.SetVector(AxisIds[i], Forward(i));
                material.SetVector(PupilIds[i], PupilAt(point, Forward(i), right, seenUp, scale));
            }
            float cardHeight = (_device.RimHeight + _device.CardRaise + 0.001f) * scale, rimRadius = _device.RimRadius * scale;
            if (_device.CupYields)
            {
                // A soft eyecup gives against the face, and the eye may be within it: the card then just before the eye.
                float eyeAbove = Mathf.Min(Vector3.Dot(shift - Place(CentreLensA), Forward(CentreLensA)), Vector3.Dot(shift - Place(CentreLensB), Forward(CentreLensB)));
                if (eyeAbove < cardHeight + 0.0015f * scale)
                {
                    cardHeight = Mathf.Max(eyeAbove - 0.0015f * scale, 0.0003f * scale);
                    rimRadius = 1000f;
                }
            }
            material.SetVector(OpeningId, new Vector4(_device.OpeningRadius * scale, rimRadius, _device.RimHeight * scale, 0f));
            material.SetVector(EyeId, Vector4.zero);
            material.SetVector(OpticsId, new Vector4(EyeRelief * scale, (PupilSet ? SetExitPupil : ExitPupil) * scale, (PupilSet ? SetExitPupilEdge : ExitPupilEdge) * scale, RimLight));
            buffer.SetViewport(new Rect(from, 0f, to - from, target.height));
            buffer.SetViewProjectionMatrices(view, Narrowed(projection, from, to, target.width));
            Matrix4x4 fromEye = Matrix4x4.Translate(-shift);
            foreach (Part part in _parts)
            {
                if (!part.Shown)
                    continue;
                Mesh mesh = part.Skin != null ? part.Baked! : part.Mesh!;
                for (int s = 0; s < part.Subs; s++)
                    buffer.DrawMesh(mesh, fromEye * part.FromCamera, material, s, 0);
            }
            Vector3 up = ((Vector3)_slotFromCamera.MultiplyVector(_slot!.InverseTransformDirection(_body!.forward))).normalized;
            for (int centre = CentreLensA; centre <= CentreLensB; centre += CentreLensB - CentreLensA)
            {
                // (An eyepiece away, its tube out: no lens to look into, only the device.)
                if (PodGone(centre) >= 1f)
                    continue;
                Vector3 normal = (Forward(centre) + Forward(centre + 1)).normalized;
                Vector3 middle = (Place(centre) + Place(centre + 1)) * 0.5f - shift + normal * cardHeight;
                Vector2 size = _device.CardSize * scale;
                buffer.DrawMesh(_card, Matrix4x4.TRS(middle, Quaternion.LookRotation(normal, up), new Vector3(size.x, size.y, 1f)), material, 0, 1);
            }
        }
        if (!Active)
        {
            // The tubes off: the glass is there, dark, and nothing is seen through it.
            buffer.SetRenderTarget(new RenderTargetIdentifier(target));
            buffer.ClearRenderTarget(false, true, Color.clear);
        }
        Graphics.ExecuteCommandBuffer(buffer);
    }

    private static RenderTexture Target(RenderTexture?[] targets, int side, int depth, RenderTextureFormat format, string name)
    {
        RenderTexture? target = targets[side];
        if (target != null && target.width == _outWidth && target.height == _outHeight)
            return target;
        Drop(ref targets[side]);
        _lensTargets[side] = null;
        target = new RenderTexture(_outWidth, _outHeight, depth, format) { name = name + (side == 0 ? " left" : " right"), hideFlags = HideFlags.DontSave };
        target.Create();
        targets[side] = target;
        return target;
    }
}
