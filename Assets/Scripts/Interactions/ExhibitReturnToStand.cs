using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Bugatti.Museum
{
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class ExhibitReturnToStand : MonoBehaviour
    {
        [SerializeField, Min(0)] float delay = 1f;
        [SerializeField, Min(.05f)] float duration = .75f;
        public Transform homeParent;
        public Vector3 homePosition;
        public Quaternion homeRotation = Quaternion.identity;
        public Bounds recoveryBounds;

        XRGrabInteractable grab;
        Rigidbody body;
        Coroutine motion;

        void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            body = GetComponent<Rigidbody>();
        }

        void OnEnable()
        {
            grab.selectEntered.AddListener(OnGrab);
            grab.selectExited.AddListener(OnRelease);
        }

        void OnDisable()
        {
            grab.selectEntered.RemoveListener(OnGrab);
            grab.selectExited.RemoveListener(OnRelease);
            CancelReturn();
        }

        void OnGrab(SelectEnterEventArgs _) => CancelReturn();
        void OnRelease(SelectExitEventArgs _) => BeginReturn(delay);
        public void ResetExhibit() => BeginReturn(0f);

        void CancelReturn()
        {
            if (motion != null)
                StopCoroutine(motion);
            motion = null;
        }

        void BeginReturn(float wait)
        {
            CancelReturn();
            if (isActiveAndEnabled && !grab.isSelected && homeParent)
                motion = StartCoroutine(Return(wait));
        }

        IEnumerator Return(float wait)
        {
            // XRI restores the rigidbody on detach in LateUpdate.
            yield return null;
            if (grab.isSelected)
            {
                motion = null;
                yield break;
            }

            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            if (wait > 0 && recoveryBounds.Contains(body.position))
                yield return new WaitForSeconds(wait);

            var position = body.position;
            var rotation = body.rotation;
            var seconds = Mathf.Max(.05f, duration);
            for (float elapsed = 0; elapsed < seconds && !grab.isSelected; elapsed += Time.deltaTime)
            {
                var t = Mathf.SmoothStep(0, 1, elapsed / seconds);
                body.position = Vector3.Lerp(position, homeParent.TransformPoint(homePosition), t);
                body.rotation = Quaternion.Slerp(rotation, homeParent.rotation * homeRotation, t);
                yield return null;
            }
            if (!grab.isSelected)
            {
                body.position = homeParent.TransformPoint(homePosition);
                body.rotation = homeParent.rotation * homeRotation;
            }
            motion = null;
        }
    }
}

