using UnityEngine;

namespace EFTNewCamera;

// Where the game's sight lens (CW FX/OpticSight) is to lay its picture so that the picture stands at infinity.
internal static class OpticInfinityMath
{
    // The shader lays the sight's picture and its mark on a plane ahead of the lens, at object-space _ShiftDirection *
    // _Shifts.x (some 15 cm). Its middle has to lie on the line from the eye along the sight's axis: then it is seen in
    // the axis's own direction from wherever the eye is, as a picture at infinity is, and the lens is only a window
    // before it. The direction that puts it there.
    internal static Vector4 Direction(Matrix4x4 lens, Vector4 direction, float shift, Vector3 eye, Vector3 axis, float share)
    {
        // The shader's own matrix: the lens's, its second column made as long as its first.
        Vector3 x = lens.GetColumn(0), y = lens.GetColumn(1), z = lens.GetColumn(2);
        float xx = x.sqrMagnitude, yy = y.sqrMagnitude, zz = z.sqrMagnitude;
        if (Mathf.Abs(shift) < 0.0001f || xx < 1e-12f || yy < 1e-12f || zz < 1e-12f)
            return direction;
        y *= Mathf.Sqrt(xx / yy);
        Vector3 at = (Vector3)direction * shift;
        Vector3 middle = (Vector3)lens.GetColumn(3) + x * at.x + y * at.y + z * at.z;
        Vector3 off = Vector3.ProjectOnPlane(eye - middle, axis) * share;
        Vector3 moved = new Vector3(Vector3.Dot(off, x) / xx, Vector3.Dot(off, y) / xx, Vector3.Dot(off, z) / zz) / shift;
        return new Vector4(direction.x + moved.x, direction.y + moved.y, direction.z + moved.z, direction.w);
    }

    // The mark's fade off the lens's axis (the shader's _NormalHideness), as it was before the direction was moved: the
    // shader takes the same direction for both.
    internal static float Fade(Matrix4x4 lens, Vector4 own, Vector4 moved, Vector3 eye, float power)
    {
        float before = Share(lens, own, eye), after = Share(lens, moved, eye);
        if (before >= 1f)
            return 0f;
        return before <= 0.01f || after <= 0.01f || after >= 0.99999f ? power : power * Mathf.Log(before) / Mathf.Log(after);
    }

    private static float Share(Matrix4x4 lens, Vector4 direction, Vector3 eye)
    {
        Vector3 x = lens.GetColumn(0), y = lens.GetColumn(1), z = lens.GetColumn(2);
        y *= x.magnitude / Mathf.Max(y.magnitude, 1e-9f);
        Vector3 along = x * direction.x + y * direction.y + z * direction.z;
        return Mathf.Clamp01(2f * Vector3.Dot(along, (eye - (Vector3)lens.GetColumn(3)).normalized) - 1f);
    }
}
