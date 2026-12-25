using UnityEngine;

namespace EFTNewCamera;

// A magnified sight's camera near its place before the game chooses what it sees, as EarlyPlace does for the main one. The game
// sets it on the gun as it posed it, and this mod moves the gun, and the camera with it, only as the frame is about to be drawn.
// What was out of the sight's few degrees by the first place was left out of the picture drawn from the second: a target in the
// right half of a sight went out whole and came back as the gun swayed, the holes shot in it still there (the user's, 2026-12-24).
// So it is put, as soon as the game has set it, where the last frame's drawn one was from where the game had set that; the place
// for good is still worked out from the game's own.
internal static class OpticEarly
{
    private static Vector3 _setPosition, _offset;       // where the game set it; from there to where it was drawn, in its own frame
    private static Quaternion _setRotation, _turn;
    private static int _setFrame = -1, _drawnFrame = -1;
    private static bool _put;

    // The game has just set it (OpticCameraUpdaterRs.SyncTransform).
    internal static void Set(Transform camera)
    {
        _setPosition = camera.position;
        _setRotation = camera.rotation;
        _setFrame = Time.frameCount;
        _put = NewCameraSwitch.Applied && _drawnFrame >= Time.frameCount - 1;
        if (_put)
            camera.SetPositionAndRotation(_setPosition + _setRotation * _offset, _setRotation * _turn);
    }

    // Before the gun's own move is laid on it: where the game had set it.
    internal static void Back(Transform camera)
    {
        if (_put && _setFrame == Time.frameCount)
            camera.SetPositionAndRotation(_setPosition, _setRotation);
    }

    // And after: as it is drawn this frame.
    internal static void Drawn(Camera camera)
    {
        if (_setFrame != Time.frameCount)
            return;
        Transform at = camera.transform;
        Vector3 position = at.position;
        Quaternion rotation = at.rotation, back = Quaternion.Inverse(_setRotation);
        _offset = back * (position - _setPosition);
        _turn = back * rotation;
        _drawnFrame = Time.frameCount;
    }
}
