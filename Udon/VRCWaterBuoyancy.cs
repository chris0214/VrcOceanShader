using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace VRCWater.Udon
{
    /// <summary>
    /// Multi-pontoon Archimedes buoyancy component for VRChat pickups, crates, balls, and boats.
    /// Runs physics strictly on the object Owner and cooperates smoothly with VRCObjectSync & VRCPickup.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCWaterBuoyancy : UdonSharpBehaviour
    {
        [Header("Water Source")]
        public VRCWaterZone waterZone;

        [Header("Pontoon Configuration")]
        [Tooltip("Sample points around the hull/corners. If empty, uses this object's center.")]
        public Transform[] pontoons;

        [Tooltip("Effective spherical radius of each pontoon (meters)")]
        public float pontoonRadius = 0.25f;

        [Tooltip("Object bulk density in kg/m^3 (< 1000 floats, > 1000 sinks)")]
        public float objectDensity = 420.0f;

        [Header("Water Resistance & Stability")]
        [Tooltip("Additional linear drag when fully submerged")]
        public float waterLinearDrag = 2.4f;

        [Tooltip("Additional angular drag when fully submerged")]
        public float waterAngularDrag = 2.2f;

        [Tooltip("Per-pontoon velocity damping force to prevent infinite spring oscillation")]
        public float pointVelocityDamper = 2.0f;

        [Tooltip("Maximum speed allowed underwater (prevents explosive bounces from high drops)")]
        public float maxUnderwaterSpeed = 7.5f;

        [Tooltip("How strongly water flow pushes this object")]
        public float flowForceMultiplier = 1.0f;

        private Rigidbody _rb;
        private bool _hasObjectSync;
        private float _airDrag;
        private float _airAngularDrag;

        private void Start()
        {
            _rb = GetComponent<Rigidbody>();
            _hasObjectSync = GetComponent<VRCObjectSync>() != null;
            if (_rb != null)
            {
                _airDrag = _rb.drag;
                _airAngularDrag = _rb.angularDrag;
            }
        }

        private void OnDisable()
        {
            if (_rb != null)
            {
                _rb.drag = _airDrag;
                _rb.angularDrag = _airAngularDrag;
            }
        }

        private void FixedUpdate()
        {
            if (_rb == null || waterZone == null || _rb.isKinematic)
            {
                return;
            }

            // Multiplayer & ClientSim teardown safety:
            // - Synced props (VRCObjectSync) run physics ONLY on the Network Owner (non-owners are kinematic & synced).
            // - Unsynced local scenic boats/buoys run deterministic Gerstner buoyancy on EVERY client so they never sink!
            if (_hasObjectSync && (!Utilities.IsValid(Networking.LocalPlayer) || !Networking.IsOwner(gameObject)))
            {
                return;
            }

            float topMargin = waterZone.GetWaveTopMargin();
            // Coarse bounding early-out: dry-land props skip all per-pontoon wave evaluations!
            if ((pontoons == null || pontoons.Length == 0) && !waterZone.ContainsVolume(transform.position, topMargin + 6.0f))
            {
                _rb.drag = _airDrag;
                _rb.angularDrag = _airAngularDrag;
                return;
            }

            int count = (pontoons != null && pontoons.Length > 0) ? pontoons.Length : 1;
            float invCount = 1.0f / (float)count;
            float gravityMag = Mathf.Abs(Physics.gravity.y);
            float safeDensity = Mathf.Max(objectDensity, 50.0f);
            float fluidDensity = Mathf.Max(waterZone.waterDensity, 100.0f);
            float safeRadius = Mathf.Max(pontoonRadius, 0.05f);
            float diameter = safeRadius * 2.0f;
            // Explicit Euler stability cap on pointVelocityDamper prevents high-mass/low-FPS physics blowups!
            float safeDamper = Mathf.Min(Mathf.Max(pointVelocityDamper, 0.0f), 0.45f / Mathf.Max(Time.fixedDeltaTime, 0.005f));

            bool useHullKeel = (count >= 4);
            Vector3 hullRight = transform.right;
            hullRight.y = 0.0f;
            if (hullRight.sqrMagnitude > 1e-4f) hullRight.Normalize();
            else hullRight = Vector3.right;
            Vector3 hullFwd = new Vector3(-hullRight.z, 0.0f, hullRight.x);

            int submergedCount = 0;
            float totalSubmergeFraction = 0.0f;

            for (int idx = 0; idx < count; idx++)
            {
                Vector3 samplePos = (pontoons != null && pontoons.Length > 0 && pontoons[idx] != null)
                    ? pontoons[idx].position
                    : transform.position;

                if (!waterZone.ContainsVolume(samplePos, topMargin))
                {
                    continue;
                }

                // Single zero-GC sample for BOTH wave height (w) AND analytical 3D wave velocity (x, y, z)
                Vector4 waveMotion = waterZone.SampleWaveMotion(samplePos);
                float waterY = waveMotion.w;
                float bottomOfPontoon = samplePos.y - safeRadius;

                if (waterY > bottomOfPontoon)
                {
                    submergedCount++;

                    // Smooth immersion fraction in [0, 1]
                    float submersion = Mathf.Clamp01((waterY - bottomOfPontoon) / diameter);
                    totalSubmergeFraction += submersion;

                    // Archimedes buoyant force distributed across pontoons
                    float buoyantForceY = (_rb.mass / safeDensity) * fluidDensity * gravityMag * invCount * submersion;

                    // Scale ONLY horizontal flow/orbital surge by flowForceMultiplier; vertical surface velocity dh/dt stays 1:1 physical!
                    Vector3 pointVel = _rb.GetPointVelocity(samplePos);
                    Vector3 flowVel = new Vector3(
                        waveMotion.x * flowForceMultiplier,
                        waveMotion.y,
                        waveMotion.z * flowForceMultiplier);
                    Vector3 relVel = flowVel - pointVel;

                    float dampGain = safeDamper * _rb.mass * invCount * submersion;
                    Vector3 dampingForce;
                    if (useHullKeel)
                    {
                        float relLat = relVel.x * hullRight.x + relVel.z * hullRight.z;
                        float relLon = relVel.x * hullFwd.x + relVel.z * hullFwd.z;
                        float fx = (hullRight.x * (relLat * 1.25f) + hullFwd.x * (relLon * 0.85f)) * dampGain;
                        float fz = (hullRight.z * (relLat * 1.25f) + hullFwd.z * (relLon * 0.85f)) * dampGain;
                        dampingForce = new Vector3(fx, relVel.y * dampGain, fz);
                    }
                    else
                    {
                        dampingForce = relVel * dampGain;
                    }

                    Vector3 totalForce = new Vector3(
                        dampingForce.x,
                        buoyantForceY + dampingForce.y,
                        dampingForce.z);

                    _rb.AddForceAtPosition(totalForce, samplePos, ForceMode.Force);
                }
            }

            float avgSubmersion = totalSubmergeFraction * invCount;
            _rb.drag = _airDrag + waterLinearDrag * avgSubmersion;
            _rb.angularDrag = _airAngularDrag + waterAngularDrag * avgSubmersion;

            if (submergedCount > 0 && _rb.velocity.sqrMagnitude > maxUnderwaterSpeed * maxUnderwaterSpeed)
            {
                _rb.velocity = _rb.velocity.normalized * maxUnderwaterSpeed;
            }
        }
    }
}
