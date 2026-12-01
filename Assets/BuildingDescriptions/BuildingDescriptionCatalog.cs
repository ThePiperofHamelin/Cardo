using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mirrorhold.BuildingDescriptions
{
    public enum BuildingCondition { AsFound, Burnt, Renewed, Subsided, Contained }

    [CreateAssetMenu(menuName = "Mirrorhold/Building Description Catalog")]
    public sealed class BuildingDescriptionCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [SerializeField] private string key;
            [SerializeField] private string title;
            [SerializeField, TextArea(3, 10)] private string description;

            [SerializeField, TextArea] private string streetVoice, memory, memoryVoice;
            [SerializeField, TextArea] private string burnt, renewed, subsided, contained;
            public string Reading(BuildingCondition state)
            {
                string changed = state switch {
                    BuildingCondition.Burnt => burnt, BuildingCondition.Renewed => renewed,
                    BuildingCondition.Subsided => subsided, BuildingCondition.Contained => contained, _ => null
                };
                return string.IsNullOrEmpty(changed) ? description : changed;
            }

            public string StreetVoice => streetVoice;
            public string Memory => memory;
            public string MemoryVoice => memoryVoice;
            public string Key => key;
            public string Title => title;
            public string Description => description;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public IReadOnlyList<Entry> Entries => entries;

        public Entry Find(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            foreach (var entry in entries)
                if (entry != null && entry.Key == key && !string.IsNullOrWhiteSpace(entry.Description))
                    return entry;
            return null;
        }
    }
}
