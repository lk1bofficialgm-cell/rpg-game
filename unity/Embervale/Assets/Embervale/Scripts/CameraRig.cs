using UnityEngine;

namespace Embervale
{
    /// <summary>Third-person orbit camera: mouse / right stick, lock-on framing, wall collision, shake, and a slow title orbit.</summary>
    public class CameraRig : MonoBehaviour
    {
        public Camera cam;
        public float yaw, pitch = 12f, dist = 4.6f;
        float trauma, curDist = 4.6f, fov = 55f;
        Vector3 pivot, pivotVel;
        public Vector3 orbitCenter; public bool titleOrbit;

        public static CameraRig Create()
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            var c = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
            Gfx.SetupCamera(c);
            var rig = go.AddComponent<CameraRig>();
            rig.cam = c;
            return rig;
        }

        public void Shake(float amount) { trauma = Mathf.Min(1f, trauma + amount); }

        public void SnapBehind(Transform target)
        {
            yaw = target.eulerAngles.y; pitch = 12f;
            pivot = target.position + Vector3.up * 1.6f;
            pivotVel = Vector3.zero;
            curDist = dist;
        }

        void LateUpdate()
        {
            var g = Game.I;
            if (g == null) return;
            float dt = Time.unscaledDeltaTime;

            if (titleOrbit)
            {
                yaw += dt * 4f;
                Vector3 c = orbitCenter + Vector3.up * 2.2f;
                Vector3 off = Quaternion.Euler(14f, yaw, 0f) * new Vector3(0f, 0f, -9.5f);
                transform.position = c + off;
                transform.rotation = Quaternion.LookRotation(c - transform.position);
                return;
            }

            var p = g.player;
            if (p == null) return;
            bool playing = g.State == Game.Mode.Playing && !g.Paused;

            if (playing)
            {
                Vector2 look = GameInput.Look;
                yaw += look.x;
                pitch = Mathf.Clamp(pitch - look.y, -35f, 70f);
                dist = Mathf.Clamp(dist - GameInput.Zoom * 0.6f, 2.5f, 9f);
            }

            Vector3 targetPivot = p.transform.position + Vector3.up * 1.6f;
            pivot = Vector3.SmoothDamp(pivot, targetPivot, ref pivotVel, 0.06f, Mathf.Infinity, dt);

            float wantDist = dist;
            if (p.lockTarget != null)
            {
                // frame both: look from behind the knight toward the foe
                Vector3 to = p.lockTarget.Center - pivot;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                float wantYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                yaw = Mathf.LerpAngle(yaw, wantYaw, 1f - Mathf.Exp(-8f * dt));
                float h = to.y;
                float wantPitch = Mathf.Clamp(14f - Mathf.Atan2(h, flat.magnitude) * Mathf.Rad2Deg * 0.6f, -10f, 40f);
                if (p.lockTarget.kind.boss) wantPitch = Mathf.Min(wantPitch, 6f);
                pitch = Mathf.Lerp(pitch, wantPitch, 1f - Mathf.Exp(-4f * dt));
                wantDist = dist + (p.lockTarget.kind.boss ? 1.6f : 0.4f);
            }

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 back = rot * Vector3.back;
            // keep the camera out of rocks, trees and terrain
            float d = wantDist;
            if (Physics.SphereCast(pivot, 0.28f, back, out RaycastHit hit, wantDist, ~(1 << 2), QueryTriggerInteraction.Ignore))
                d = Mathf.Max(0.6f, hit.distance - 0.1f);
            curDist = d < curDist ? d : Mathf.Lerp(curDist, d, 1f - Mathf.Exp(-5f * dt));
            Vector3 pos = pivot + back * curDist;
            // over-the-shoulder offset
            pos += rot * Vector3.right * 0.35f;

            // never below the ground
            if (Game.I.world != null)
            {
                float gy = Game.I.world.GroundY(pos) + 0.35f;
                if (pos.y < gy) pos.y = gy;
            }

            trauma = Mathf.Max(0f, trauma - dt * 1.6f);
            float s = trauma * trauma;
            float tt = Time.unscaledTime * 22f;
            Vector3 shake = new Vector3(Mathf.PerlinNoise(tt, 0f) - 0.5f, Mathf.PerlinNoise(0f, tt) - 0.5f, 0f) * s * 0.5f;
            float roll = (Mathf.PerlinNoise(tt, tt) - 0.5f) * s * 6f;

            transform.position = pos + rot * shake;
            Vector3 lookAt = pivot + rot * Vector3.right * 0.35f;
            if (p.lockTarget != null) lookAt = Vector3.Lerp(lookAt, p.lockTarget.Center, 0.35f);
            transform.rotation = Quaternion.LookRotation(lookAt - transform.position) * Quaternion.Euler(0f, 0f, roll);

            fov = Mathf.Lerp(fov, p.Sprinting ? 61f : 55f, 1f - Mathf.Exp(-4f * dt));
            cam.fieldOfView = fov;
        }
    }
}
