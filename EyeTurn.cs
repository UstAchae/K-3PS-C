using UnityEngine;

namespace EFTNewCamera;

// A public way for another mod to turn the eyes (the view) without moving them: the camera stays where this mod puts
// it from the head, and looks toward the given world rotation by the given weight (0: the head's own view, 1: that
// rotation). For a bow: the head turned right-front onto the string while the eyes look along the sight.
//
// SetView(worldView, weight), every frame it is wanted (not set for two frames: off).
public static class EyeTurn
{
    private static int _frame = -10;
    private static Quaternion _view = Quaternion.identity;
    private static float _weight;

    public static void SetView(Quaternion worldView, float weight)
    {
        _view = worldView; _weight = Mathf.Clamp01(weight); _frame = Time.frameCount;
    }

    internal static Quaternion Apply(Quaternion view)
    {
        if (Time.frameCount - _frame > 1 || _weight <= 0f) return view;
        return Quaternion.Slerp(view, _view, _weight);
    }
}
