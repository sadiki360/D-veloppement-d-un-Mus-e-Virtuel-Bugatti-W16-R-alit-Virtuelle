using UnityEngine;
using UnityEngine.UI;

namespace Bugatti.Museum
{
    public sealed class ExhibitInfoPanel : MonoBehaviour
    {
        public Text heading, english, description, function, audioStatus;
        public RawImage picture;
        public AspectRatioFitter aspect;
        public Button play, pause, resume, stop, reset, close;
        public MuseumAudio narration;
        ExhibitInfoCatalog.Entry entry;
        ExhibitReturnToStand returner;

        void OnEnable()
        {
            play.onClick.AddListener(Play);
            pause.onClick.AddListener(Pause);
            resume.onClick.AddListener(Resume);
            stop.onClick.AddListener(Stop);
            reset.onClick.AddListener(ResetPiece);
            close.onClick.AddListener(Close);
            if (narration) narration.Changed += RefreshAudio;
        }

        void OnDisable()
        {
            play.onClick.RemoveListener(Play);
            pause.onClick.RemoveListener(Pause);
            resume.onClick.RemoveListener(Resume);
            stop.onClick.RemoveListener(Stop);
            reset.onClick.RemoveListener(ResetPiece);
            close.onClick.RemoveListener(Close);
            if (narration) narration.Changed -= RefreshAudio;
        }

        public void Open(ExhibitInfoCatalog.Entry data, MuseumExhibit exhibit, Transform pose)
        {
            entry = data;
            returner = exhibit.partAnchor.GetComponent<ExhibitReturnToStand>();
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            // World-space uGUI faces local -Z; the approach anchor faces the visitor with +Z.
            transform.Rotate(0, 180, 0, Space.Self);
            heading.text = data.id + "  ·  " + data.french;
            english.text = data.english + "  ·  " + data.category;
            description.text = data.description;
            function.text = data.function;
            picture.texture = data.image;
            picture.enabled = data.image;
            if (data.image) aspect.aspectRatio = (float)data.image.width / data.image.height;
            reset.gameObject.SetActive(data.interactive && returner);
            gameObject.SetActive(true);
            RefreshAudio();
        }

        bool IsCurrent => narration && entry != null && narration.Owner == entry.id;
        void Play() { if (narration && entry != null) narration.Play(entry.id, entry.audio); }
        void Pause() { if (IsCurrent) narration.Pause(); }
        void Resume() { if (IsCurrent) narration.Resume(); }
        void Stop() { if (IsCurrent) narration.Stop(); }
        void ResetPiece() { if (returner) returner.ResetExhibit(); }
        void Close() => gameObject.SetActive(false);

        void RefreshAudio()
        {
            var available = narration && entry != null && entry.audio;
            var state = IsCurrent ? narration.State : MuseumAudio.Status.Stopped;
            play.interactable = available && state == MuseumAudio.Status.Stopped;
            pause.interactable = available && state == MuseumAudio.Status.Playing;
            resume.interactable = available && state == MuseumAudio.Status.Paused;
            stop.interactable = available && state != MuseumAudio.Status.Stopped;
            audioStatus.text = !available ? "Narration indisponible" :
                state == MuseumAudio.Status.Playing ? "Narration en cours" :
                state == MuseumAudio.Status.Paused ? "Narration en pause" : "Narration disponible";
        }
    }
}

