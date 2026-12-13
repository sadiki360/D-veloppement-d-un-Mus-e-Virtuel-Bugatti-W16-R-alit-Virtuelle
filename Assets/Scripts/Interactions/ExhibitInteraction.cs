using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Bugatti.Museum
{
    public sealed class ExhibitInteraction : MonoBehaviour
    {
        public XRBaseInteractable interactable;
        public MuseumExhibitLabel label;
        public bool openOnSelection;

        void OnEnable()
        {
            interactable.hoverEntered.AddListener(HoverIn);
            interactable.hoverExited.AddListener(HoverOut);
            interactable.selectEntered.AddListener(SelectIn);
            interactable.selectExited.AddListener(SelectOut);
        }

        void OnDisable()
        {
            interactable.hoverEntered.RemoveListener(HoverIn);
            interactable.hoverExited.RemoveListener(HoverOut);
            interactable.selectEntered.RemoveListener(SelectIn);
            interactable.selectExited.RemoveListener(SelectOut);
            if (label) label.SetHighlight(false, false);
        }

        void HoverIn(HoverEnterEventArgs _) => Refresh();
        void HoverOut(HoverExitEventArgs _) => Refresh();
        void SelectOut(SelectExitEventArgs _) => Refresh();
        void SelectIn(SelectEnterEventArgs _)
        {
            Refresh();
            if (openOnSelection && label) label.Open();
        }

        void Refresh()
        {
            if (label)
                label.SetHighlight(interactable.isHovered, interactable.isSelected);
        }
    }
}

