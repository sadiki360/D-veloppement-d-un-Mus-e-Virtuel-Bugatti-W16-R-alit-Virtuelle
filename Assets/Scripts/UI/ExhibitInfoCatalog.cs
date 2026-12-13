using System;
using UnityEngine;

namespace Bugatti.Museum
{
    public sealed class ExhibitInfoCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id, french, english, category;
            [TextArea] public string description;
            public string function;
            public Texture2D image;
            public AudioClip audio;
            public GameObject optimizedPrefab;
            public bool interactive;
        }

        public Entry[] exhibits = Array.Empty<Entry>();
    }
}

