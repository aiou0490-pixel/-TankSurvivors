using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankRailCrossing : MonoBehaviour
    {
        internal const int TrainLayer = 26;

        [SerializeField] private Transform train;
        [SerializeField] private GameObject crossingSignals;
        [SerializeField, Min(1f)] private float trackEnd = 173f;
        [SerializeField, Min(1f)] private float trainSpeed = 23f;
        [SerializeField, Min(1f)] private float firstApproach = 17f;
        [SerializeField, Min(1f)] private float approachWarning = 6f;
        [SerializeField, Min(1f)] private float timeBetweenPasses = 25f;
        [SerializeField, Min(.1f)] private float trainHalfLength = 26f;
        [SerializeField, Min(.1f)] private float trainHalfWidth = 1.55f;

        private Vector3 trackCenter;
        private float remaining, previousX;
        private int direction;
        private bool passing, activeSweep;
        internal bool Passing => passing;
        internal float TrackZ => trackCenter.z;
        internal float HalfWidth => trainHalfWidth;

        internal bool WarningActive => passing || remaining <= approachWarning;
        internal int TravelDirection => direction;
        internal float TrackMinX => trackCenter.x - trackEnd;
        internal float TrackMaxX => trackCenter.x + trackEnd;
        private readonly HudLabel notice = new();

        internal string NoticeFrom(Transform cameraTransform)
        {
            if (!WarningActive) return null;
            var origin = -direction * Vector3.right;
            float side = Vector3.Dot(origin, cameraTransform.right);
            int relative = Mathf.Abs(side) > .65f ? (side > 0f ? 1 : 0)
                : (Vector3.Dot(origin, cameraTransform.forward) >= 0f ? 2 : 3);
            int seconds = passing ? 0 : Mathf.Max(1, Mathf.CeilToInt(remaining));
            if (notice.Changed(HudLabel.Key(seconds, relative, TankGui.Ko ? 1 : 0, direction)))
            {
                string from = TankGui.Ko ? relative switch { 0 => "왼쪽", 1 => "오른쪽", 2 => "전방", _ => "후방" }
                    : relative switch { 0 => "left", 1 => "right", 2 => "ahead", _ => "behind" };
                notice.Text = TankGui.Ko
                    ? (passing ? $"{from}에서 열차 통과 중 · 선로 이탈" : $"{from}에서 열차 접근 · {seconds}초")
                    : (passing ? $"Train passing from {from} · keep clear" : $"Train from {from} · {seconds}s");
            }
            return notice.Text;
        }

        private void Awake()
        {
            trackCenter = train.position;
            ResetCrossing();
        }

        internal void ResetCrossing()
        {
            direction = 1;
            passing = activeSweep = false;
            remaining = firstApproach + approachWarning;
            train.gameObject.SetActive(false);
            crossingSignals.SetActive(false);
        }

        internal bool Tick(float dt)
        {
            activeSweep = false;
            if (!passing)
            {
                remaining -= dt;
                bool signal = remaining <= approachWarning
                    && (remaining <= 0f || Mathf.FloorToInt((approachWarning - remaining) * 4f) % 2 == 0);
                if (crossingSignals.activeSelf != signal) crossingSignals.SetActive(signal);
                if (remaining > 0f) return false;

                passing = true;
                Vector3 entry = trackCenter - Vector3.right * (direction * trackEnd);
                train.SetPositionAndRotation(entry, Quaternion.Euler(0f, direction > 0 ? 0f : 180f, 0f));
                train.gameObject.SetActive(true);
                dt = -remaining;
                remaining = 0f;
            }

            previousX = train.position.x;
            float end = trackCenter.x + direction * trackEnd;
            float next = Mathf.MoveTowards(previousX, end, trainSpeed * dt);
            train.position = new Vector3(next, trackCenter.y, trackCenter.z);
            activeSweep = true;
            Physics.SyncTransforms();

            bool flash = Mathf.FloorToInt(Mathf.Abs(next) / 4f) % 2 == 0;
            if (crossingSignals.activeSelf != flash) crossingSignals.SetActive(flash);
            if (!Mathf.Approximately(next, end)) return true;

            passing = false;
            train.gameObject.SetActive(false);
            crossingSignals.SetActive(false);
            remaining = timeBetweenPasses + approachWarning;
            direction = -direction;
            return true;
        }

        internal bool HitsTank(Vector3 center, float radius)
        {
            if (!activeSweep) return false;
            float minX = Mathf.Min(previousX, train.position.x) - trainHalfLength;
            float maxX = Mathf.Max(previousX, train.position.x) + trainHalfLength;
            float x = center.x - Mathf.Clamp(center.x, minX, maxX);
            float z = Mathf.Max(0f, Mathf.Abs(center.z - trackCenter.z) - trainHalfWidth);
            return x * x + z * z <= radius * radius;
        }
    }
}
