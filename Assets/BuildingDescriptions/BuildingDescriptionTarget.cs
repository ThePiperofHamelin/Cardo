using UnityEngine;

namespace Mirrorhold.BuildingDescriptions
{
    [DisallowMultipleComponent]
    public sealed class BuildingDescriptionTarget : MonoBehaviour
    {
        [SerializeField, Tooltip("Key in the hover tooltip's building description catalog. Leave empty for no description.")]
        private string descriptionKey;

        public string DescriptionKey
        {
            get => descriptionKey;
            set => descriptionKey = value;
        }
    }
}
