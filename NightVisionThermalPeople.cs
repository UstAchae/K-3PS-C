using System.Collections.Generic;
using EFT;
using Comfort.Common;
using UnityEngine;
using UnityEngine.Rendering;

namespace EFTNewCamera;

// Other people through the T-7, and through the tubes, left themselves behind (the user's video, 2026-12-21: a teammate turning some way off, each
// frame's gun and legs still there a second after). The game's upscaler keeps the last frames' picture by the motion it is
// given; replayed on the same library, a man whose motion is missing trails just so in a picture as dark as the thermal's,
// and one whose motion is right all but does not. So about people who move the upscaler is told to forget (a motion off
// the screen), and only there: where something nearer had been a frame ago and has gone (the trail cut to a hundredth in the
// replay), and on the person where the motion says they stand still and their bones say they do not.
// NvgThermalScreen.shader, passes 5 and 6; the people from the game's own list, by their bones, no search.
internal static partial class NightVisionEyepieces
{
    private const int PeopleMost = 8;
    private const float PeopleRange = 200f, PeopleMoved = 0.25f;   // m; pixels a frame
    private const int PeopleHold = 12;                              // frames counted as moving after they last moved
    private const int PersonBones = 6;

    private sealed class PersonSeen
    {
        internal readonly Vector3[] Was = new Vector3[PersonBones];
        internal int Frame = -10, Moved = -1000;
    }
    private static readonly Dictionary<Player, PersonSeen> _peopleSeen = new Dictionary<Player, PersonSeen>();
    private static readonly Vector4[] _peopleFeet = new Vector4[PeopleMost], _peopleHeads = new Vector4[PeopleMost];
    private static readonly float[] _peopleNear = new float[PeopleMost];
    private static readonly Vector3[] _personNow = new Vector3[PersonBones];
    private static readonly int PeopleCountId = Shader.PropertyToID("_PeopleCount"), PeopleFeetId = Shader.PropertyToID("_PeopleFeet"),
        PeopleHeadsId = Shader.PropertyToID("_PeopleHeads"), PeopleTanId = Shader.PropertyToID("_PeopleTan"), PeopleThenId = Shader.PropertyToID("_PeopleThen"),
        PeopleWasId = Shader.PropertyToID("_PeopleWas"), PeopleReachId = Shader.PropertyToID("_PeopleReach");
    private static RenderTexture? _peopleWas;     // last frame's distance of each pixel (r), and the motion given there (gb)
    private static Matrix4x4 _peopleVpWas;
    private static int _peopleFrame = -10, _peopleRaid;

    // As the main camera begins to render: who moves in its picture, and where.
    private static void NotePeople(Camera camera)
    {
        if (_edgeCamera == null || !ReferenceEquals(camera, _edgeCamera) || _thermalScreenMaterial == null)
            return;
        ReadPeopleMotion();
        Material screen = _thermalScreenMaterial;
        Matrix4x4 now = _renderedViewProjection;
        bool follows = _peopleFrame == Time.frameCount - 1;
        _peopleFrame = Time.frameCount;
        int count = 0;
        GameWorld? world = Singleton<GameWorld>.Instance;
        if (world == null || world.AllAlivePlayersList == null)
            _peopleSeen.Clear();
        else
        {
            if (_peopleRaid != world.GetInstanceID())
            {
                _peopleRaid = world.GetInstanceID();
                _peopleSeen.Clear();
            }
            var half = new Vector2(camera.pixelWidth * 0.5f, camera.pixelHeight * 0.5f);
            List<Player> people = world.AllAlivePlayersList;
            for (int i = 0; i < people.Count; i++)
            {
                Player person = people[i];
                if (person == null || person.IsYourPlayer)
                    continue;
                Vector3 feet = person.Position, off = feet - _renderedFrom;
                float away = off.magnitude;
                if (away > PeopleRange || Vector3.Dot(off, _renderedForward) < -1.5f || !Bones(person, _personNow))
                    continue;
                if (!_peopleSeen.TryGetValue(person, out PersonSeen seen))
                    _peopleSeen[person] = seen = new PersonSeen();
                // how far their bones went on the screen since the last frame, by this frame's camera
                float most = 0f;
                Vector2 middle = Vector2.zero, middleWas = Vector2.zero;
                bool known = seen.Frame == Time.frameCount - 1;
                for (int b = 0; b < PersonBones; b++)
                {
                    if (known && OnScreen(now, _personNow[b], half, out Vector2 at) && OnScreen(now, seen.Was[b], half, out Vector2 was))
                        most = Mathf.Max(most, (at - was).magnitude);
                    if (b == 1 && known && follows)
                    {
                        OnScreen(now, _personNow[b], half, out middle);
                        OnScreen(_peopleVpWas, seen.Was[b], half, out middleWas);
                    }
                    seen.Was[b] = _personNow[b];
                }
                seen.Frame = Time.frameCount;
                if (most > PeopleMoved)
                    seen.Moved = Time.frameCount;
                if (Time.frameCount - seen.Moved > PeopleHold)
                    continue;
                if (known && follows)
                    AskPeopleMotion(away, middle, middle - middleWas, half);
                // the nearest of them, when there are more than the shader takes
                int slot = count;
                if (count < PeopleMost)
                    count++;
                else
                {
                    slot = 0;
                    for (int k = 1; k < PeopleMost; k++)
                        if (_peopleNear[k] > _peopleNear[slot])
                            slot = k;
                    if (_peopleNear[slot] <= away)
                        continue;
                }
                _peopleNear[slot] = away;
                Vector3 low = _renderedView.MultiplyPoint3x4(feet), high = _renderedView.MultiplyPoint3x4(_personNow[0] + new Vector3(0f, 0.15f, 0f));
                _peopleFeet[slot] = new Vector4(low.x, low.y, -low.z, _edgeRims ? most : 0f);   // (0: only where they left is forgotten)
                _peopleHeads[slot] = new Vector4(high.x, high.y, -high.z, 0f);
            }
        }
        screen.SetFloat(PeopleCountId, follows ? count : 0f);
        // (Four pixels for the thermal, whose dark rims reach that far; the tubes' picture has none.)
        screen.SetFloat(PeopleReachId, _edgeRims ? 4f : 1f);
        screen.SetVectorArray(PeopleFeetId, _peopleFeet);
        screen.SetVectorArray(PeopleHeadsId, _peopleHeads);
        screen.SetVector(PeopleTanId, new Vector4(1f / _renderedProjection.m00, 1f / _renderedProjection.m11, 0f, 0f));
        // from this camera's own frame (x right, y up, z ahead) to where last frame's camera had it
        screen.SetMatrix(PeopleThenId, _peopleVpWas * _renderedView.inverse * Matrix4x4.Scale(new Vector3(1f, 1f, -1f)));
        _peopleVpWas = now;
    }

    private static bool Bones(Player person, Vector3[] at)
    {
        PlayerBones bones = person.PlayerBones;
        if (bones == null || bones.Head?.Original == null || bones.Pelvis?.Original == null)
            return false;
        at[0] = bones.Head.Original.position;
        at[1] = bones.Pelvis.Original.position;
        at[2] = bones.LeftPalm != null ? bones.LeftPalm.position : at[1];
        at[3] = bones.RightPalm != null ? bones.RightPalm.position : at[1];
        at[4] = bones.KickingFoot != null ? bones.KickingFoot.position : at[1];
        at[5] = person.Position;
        return true;
    }

    // Pixels from the middle, up and right; false behind the camera.
    private static bool OnScreen(Matrix4x4 viewProjection, Vector3 point, Vector2 half, out Vector2 at)
    {
        Vector4 clip = viewProjection * new Vector4(point.x, point.y, point.z, 1f);
        at = clip.w > 0.05f ? new Vector2(clip.x / clip.w * half.x, clip.y / clip.w * half.y) : Vector2.zero;
        return clip.w > 0.05f;
    }

    // Kept for the next frame; made with the command buffer, for the size the camera renders at.
    private static RenderTexture PeopleWas(int width, int height)
    {
        if (_peopleWas != null && _peopleWas.width == width && _peopleWas.height == height)
            return _peopleWas;
        ReleasePeople();
        _peopleWas = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
        {
            name = "Justachae thermal people", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
        };
        _peopleWas.Create();
        return _peopleWas;
    }

    private static void ReleasePeople()
    {
        _peopleFrame = -10;
        if (_peopleWas == null)
            return;
        _peopleWas.Release();
        Object.Destroy(_peopleWas);
        _peopleWas = null;
    }

    // Whether the game gives people's motion at all, written down a few times a session: the motion at someone's hips as
    // the upscaler would have had it, against what their bones did. One pixel read back, without holding up a frame.
    private static int _peopleNotes = 16, _askFrame = -1000;
    private static Vector2 _askAt, _askMotion;
    private static float _askAway;
    private static bool _asked;

    private static void AskPeopleMotion(float away, Vector2 at, Vector2 motion, Vector2 half)
    {
        if (_asked || _peopleNotes <= 0 || Time.frameCount - _askFrame < 90 || motion.magnitude < 1f
            || Mathf.Abs(at.x) > half.x - 8f || Mathf.Abs(at.y) > half.y - 8f)
            return;
        _asked = true;
        _askFrame = Time.frameCount;
        _askAt = at + half;
        _askMotion = motion;
        _askAway = away;
    }

    private static void ReadPeopleMotion()
    {
        if (!_asked)
            return;
        _asked = false;
        if (_peopleWas == null || _askFrame != Time.frameCount - 1 || !SystemInfo.supportsAsyncGPUReadback)
            return;
        Vector2 expected = _askMotion;
        float away = _askAway;
        int x = Mathf.Clamp((int)_askAt.x, 0, _peopleWas.width - 1), y = Mathf.Clamp((int)_askAt.y, 0, _peopleWas.height - 1);
        var size = new Vector2(_peopleWas.width, _peopleWas.height);
        AsyncGPUReadback.Request(_peopleWas, 0, x, 1, y, 1, 0, 1, TextureFormat.RGBAFloat, request =>
        {
            if (request.hasError || _peopleNotes <= 0)
                return;
            Vector4 read = request.GetData<Vector4>()[0];
            if (Mathf.Abs(read.x - away) > 1.5f)
                return;   // (behind something)
            _peopleNotes--;
            NewCameraPlugin.Log?.LogInfo($"NVG thermal people: someone {away:F1} m off moved ({expected.x:F1}, {expected.y:F1}) px in a frame by their bones, ({read.y * size.x:F1}, {read.z * size.y:F1}) px by the game's motion.");
        });
    }
}
