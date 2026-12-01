using System;
using UnityEngine;

namespace Mirrorhold.E0
{
    public static class DistrictFraming
    {
        // An orthographic view must fit the projections of all three world axes.
        public static float Fit(Camera camera, Vector3 halfSize, float margin)
        {
            float HalfSpan(Vector3 axis) => Mathf.Abs(axis.x) * halfSize.x
                + Mathf.Abs(axis.y) * halfSize.y + Mathf.Abs(axis.z) * halfSize.z;

            float aspect = camera.pixelRect.width / Mathf.Max(1f, camera.pixelRect.height);
            return Mathf.Max((HalfSpan(camera.transform.right) + margin) / aspect,
                HalfSpan(camera.transform.up) + margin);
        }

        public static Bounds TrafficArea(E0Layout layout, Func<Vector2Int, Vector3> center)
        {
            var area = new Bounds(center(layout.throughRoute[0].Cell), Vector3.zero);
            foreach (Site site in layout.throughRoute) area.Encapsulate(center(site.Cell));
            foreach (Site site in layout.turningRoute) area.Encapsulate(center(site.Cell));
            return area;
        }
    }
}
