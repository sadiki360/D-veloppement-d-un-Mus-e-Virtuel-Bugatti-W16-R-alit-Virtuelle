using System;
using System.Collections;
using UnityEngine;

namespace Bugatti.Museum
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class MuseumAudio : MonoBehaviour
    {
        public enum Status { Stopped, Playing, Paused }
        public Status State { get; private set; }
        public string Owner { get; private set; }
        public event Action Changed;
        AudioSource source;
        Coroutine monitor;

        void Awake() => source = GetComponent<AudioSource>();
        void OnDisable() { if (source) Stop(); }

        public void Play(string id, AudioClip clip)
        {
            if (!clip) return;
            StopMonitor();
            source.Stop();
            source.clip = clip;
            Owner = id;
            source.Play();
            Set(Status.Playing);
            monitor = StartCoroutine(ObserveEnd());
        }

        public void Pause()
        {
            if (State != Status.Playing) return;
            StopMonitor();
            source.Pause();
            Set(Status.Paused);
        }

        public void Resume()
        {
            if (State != Status.Paused) return;
            source.UnPause();
            Set(Status.Playing);
            monitor = StartCoroutine(ObserveEnd());
        }

        public void Stop()
        {
            StopMonitor();
            source.Stop();
            source.clip = null;
            Owner = null;
            Set(Status.Stopped);
        }

        IEnumerator ObserveEnd()
        {
            var interval = new WaitForSecondsRealtime(.15f);
            do { yield return interval; } while (source.isPlaying);
            monitor = null;
            Owner = null;
            source.clip = null;
            Set(Status.Stopped);
        }

        void StopMonitor()
        {
            if (monitor != null) StopCoroutine(monitor);
            monitor = null;
        }

        void Set(Status state)
        {
            State = state;
            Changed?.Invoke();
        }
    }
}

