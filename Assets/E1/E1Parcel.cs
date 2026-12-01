using Mirrorhold.E0;
using Mirrorhold.Planning;
using UnityEngine;

namespace Mirrorhold.E1
{
    [RequireComponent(typeof(RotatableBuilding))]
    public sealed class E1Parcel : MonoBehaviour
    {
        public string id;
        public Transform undergroundFootprint;
        private RotatableBuilding rotation;
        private MapLayerView layers;
        private float targetYaw;
        private float visualYaw;

        public void ReadStartingPose(PlotDefinition definition)
        {
            definition.turns = GridRotation.Normalize(Mathf.RoundToInt(transform.eulerAngles.y / 90f));
            var size = GridRotation.Size(new Vector2Int(definition.width, definition.depth), definition.turns);
            definition.x = Mathf.RoundToInt(transform.position.x / 10f - size.x * .5f);
            definition.z = Mathf.RoundToInt(transform.position.z / 10f - size.y * .5f);
        }

        public void Bind(Plot plot, MapLayerView layerView = null)
        {
            layers = layerView;
            rotation = GetComponent<RotatableBuilding>();
            rotation.Configure(new Vector2Int(plot.Definition.width, plot.Definition.depth), plot.Turns, true);
            visualYaw = targetYaw = 90f * plot.Turns;
            ApplyPose(plot, false);
        }

        public bool TryTurn(DistrictBoard board, int direction, out string message)
        {
            Plot plot = board.Find(id);
            string reason = "";
            bool accepted = rotation.TryRotate(plot.Origin, direction, (bounds, turns) => board.TryRotate(id, direction, out reason));
            message = reason;
            if (accepted)
            {
                targetYaw += direction * 90f;
                ApplyPose(plot, false);
            }
            return accepted;
        }

        public void ApplyPose(Plot plot, bool lifted)
        {
            Vector2 center = plot.Bounds.center;
            transform.position = new Vector3(center.x * 10f, lifted ? 1.4f : 0f, center.y * 10f) +
                (layers ? layers.SurfaceOffset : Vector3.zero);
            transform.rotation = Quaternion.Euler(0, visualYaw, 0);
            if (undergroundFootprint)
            {
                undergroundFootprint.position = new Vector3(center.x * 10f, 0, center.y * 10f);
                undergroundFootprint.rotation = Quaternion.Euler(0, plot.Turns * 90f, 0);
            }
        }

        private void Update()
        {
            if (visualYaw == targetYaw) return;
            visualYaw = Mathf.MoveTowards(visualYaw, targetYaw, 550f * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0, visualYaw, 0);
        }
    }
}
