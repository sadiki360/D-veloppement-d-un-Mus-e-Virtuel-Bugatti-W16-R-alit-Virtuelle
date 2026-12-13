using UnityEngine;

namespace Bugatti.Museum
{
    [DisallowMultipleComponent]
    public sealed class MuseumExhibit : MonoBehaviour
    {
        public string id;
        public string displayName;
        public Texture2D informationImage;
        public AudioClip narration;
        public Transform partAnchor;
        public Transform infoPanelAnchor;
        public Transform interactionAnchor;
        public Transform audioAnchor;
        public Vector3 approach;
    }
}

