using UnityEngine;

namespace AlienDefenseClean.V0112
{
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class AlienDefensePlayerWorldBoundsV0112 : MonoBehaviour
    {
        public float minimumY = -5f;
        public float maximumFallDistance = 7.5f;
        public float safeSampleInterval = .20f;
        public float groundProbeDistance = 1.35f;
        public float recoveryLift = .12f;

        private CharacterController cc;
        private Vector3 lastSafe;
        private bool hasSafe;
        private float nextSample;
        private float nextRecovery;
        private float missingGroundSince=-1f;

        public Vector3 LastSafePosition => lastSafe;
        public bool HasSafePosition => hasSafe;

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
            SetCheckpoint(transform.position);
        }

        private void Update()
        {
            if (Time.time >= nextSample)
            {
                nextSample = Time.time + safeSampleInterval;

                if (TryGround(out RaycastHit hit))
                {
                    missingGroundSince=-1f;

                    SetCheckpoint(
                        new Vector3(
                            transform.position.x,
                            Mathf.Max(
                                transform.position.y,
                                hit.point.y+.05f
                            ),
                            transform.position.z
                        )
                    );
                }
                else
                {
                    if(missingGroundSince<0f)
                        missingGroundSince=Time.time;
                }
            }

            if (!hasSafe || Time.time < nextRecovery)
                return;

            bool fell=
                transform.position.y<minimumY ||
                transform.position.y<lastSafe.y-maximumFallDistance;

            bool noRealFloor=
                missingGroundSince>0f &&
                Time.time-missingGroundSince>.50f;

            if(fell || noRealFloor)
                Recover();
        }

        public void SetCheckpoint(Vector3 worldPosition)
        {
            lastSafe = worldPosition;
            hasSafe = true;
        }

        private bool TryGround(out RaycastHit selected)
        {
            selected = default;
            RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up * .28f, Vector3.down, groundProbeDistance, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || !hit.collider.enabled || hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform)) continue;

                string groundName=hit.collider.name.ToLowerInvariant();

                // Un collider de seguridad no es geometría jugable real.
                if(groundName.Contains("safety") ||
                   groundName.Contains("void"))
                    continue;

                if (hit.normal.y < .55f) continue;
                if (hit.distance < best) { best = hit.distance; selected = hit; }
            }
            return selected.collider != null;
        }

        private void Recover()
        {
            nextRecovery = Time.time + .75f;
            bool enabled = cc.enabled; cc.enabled = false;
            transform.position = lastSafe + Vector3.up * recoveryLift;
            cc.enabled = enabled;
            Debug.LogWarning("[CORE V0200] Player recuperado al último suelo seguro: " + lastSafe.ToString("F2"));
        }
    }
}
