using UnityEngine;
using UnityEngine.UI;

namespace Bugatti.Museum
{
    [RequireComponent(typeof(Button))]
    public sealed class MuseumExhibitLabel : MonoBehaviour
    {
        public ExhibitInfoPanel panel;
        public ExhibitInfoCatalog catalog;
        public MuseumExhibit exhibit;
        public Transform panelPose;
        public Image accent;

        void OnEnable() => GetComponent<Button>().onClick.AddListener(Open);
        void OnDisable() => GetComponent<Button>().onClick.RemoveListener(Open);

        public void Open()
        {
            if (!panel || !catalog || !exhibit || !panelPose) return;
            foreach (var entry in catalog.exhibits)
                if (entry.id == exhibit.id)
                {
                    panel.Open(entry, exhibit, panelPose);
                    return;
                }
        }

        public void SetHighlight(bool hovered, bool grabbed)
        {
            if (accent)
                accent.color = grabbed ? new Color(.26f, .88f, 1f) : hovered ?
                    new Color(.27f, .61f, 1f) : new Color(.10f, .29f, .58f);
        }
    }
}

