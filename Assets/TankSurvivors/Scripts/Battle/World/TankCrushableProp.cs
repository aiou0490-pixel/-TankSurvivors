using UnityEngine;

namespace TankSurvivors
{
    [RequireComponent(typeof(Collider))]
    public sealed class TankCrushableProp : MonoBehaviour
    {
        internal const int PropLayer = 27;
        [SerializeField, Min(.1f)] private float breakSpeed = 6f;
        [SerializeField, Min(.1f)] private float pressureSeconds = .65f;
        [SerializeField, Min(.1f)] private float debrisLifetime = 3f;

        private Collider contactShape;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private float pressure, lastContact, brokenAge;
        private int pushedFrame;
        private bool broken;
        private Vector3 fallAxis;

        private void Awake()
        {
            contactShape = GetComponent<Collider>();
            startPosition = transform.position;
            startRotation = transform.rotation;
            Restore();
        }

        internal void Restore()
        {
            if (contactShape == null) return;
            transform.SetPositionAndRotation(startPosition, startRotation);
            broken = false;
            enabled = false;
            pressure = brokenAge = 0f;
            lastContact = float.NegativeInfinity;
            pushedFrame = -1;
            contactShape.enabled = true;
            gameObject.SetActive(true);
        }

        internal bool Push(Vector3 direction, float speed, float dt)
        {
            if (broken || speed < .45f || dt <= 0f) return false;
            if (speed < breakSpeed)
            {
                if (pushedFrame == Time.frameCount) return false;
                pushedFrame = Time.frameCount;
                if (Time.time - lastContact > .15f) pressure = 0f;
                lastContact = Time.time;
                pressure += dt;
                if (pressure < pressureSeconds)
                {
                    var from = transform.position;
                    var to = from + direction * Mathf.Min(speed * .38f, 2f) * dt;
                    const int coverMask = 1 << TankBattlefield.CoverLayer;
                    if (!Physics.Linecast(from + Vector3.up * .5f, to + Vector3.up * .5f, coverMask))
                    {
                        to.y = TankBattlefield.HeightAt(to);
                        transform.position = to;
                    }
                    return false;
                }
            }

            broken = true;
            enabled = true;
            contactShape.enabled = false;
            fallAxis = Vector3.Cross(Vector3.up, direction).normalized;
            return true;
        }

        private void LateUpdate()
        {
            if (!broken) return;
            brokenAge += Time.deltaTime;
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(brokenAge / .32f));
            transform.rotation = Quaternion.AngleAxis(88f * fall, fallAxis) * startRotation;
            if (brokenAge >= debrisLifetime) gameObject.SetActive(false);
        }
    }
}
