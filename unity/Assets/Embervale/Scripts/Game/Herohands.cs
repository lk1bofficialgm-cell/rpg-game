// Port of src/herohands.ts
// The rust-knight hero's hands. The model was generated with flat, open hands and has no finger bones, and the
// borrowed knight animations swing the wrist as if it held a sword, which left the open hands sticking out sideways.
// closeFists() reshapes the hand geometry once, in the rest pose, into closed gauntlet fists that are turned to suit
// those animations, and adds two grip sockets for held gear.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    // type Side = 'Left' | 'Right';

    /**
     * How the fist is built. Lengths are in game units for the 2.45 tall hero (they scale with the model).
     * Hand space: s runs from the wrist along the fingers, t toward the thumb, n out of the palm.
     */
    public class HandTune
    {
        public double size = 0.97; // the gauntlets come out a little large
        public double palmLen = 0.82; // squeeze the palm along its length
        public double thick = 0.78; // and through its thickness
        public double knuckle = 0.15; // where the fingers start (before any scaling)
        public double fingerLen = 0.72; // shorten the fingers
        public double fingerThick = 0.8;
        public double fingerGather = 0.86; // pull the splayed fingers together
        public double[][] joints = { new[] { 0, 88.0 }, new[] { 0.04, 92 }, new[] { 0.076, 55 } }; // distance past the knuckle, bend in degrees
        public double jointBlend = 0.011; // half-width of each bend
        public double pivot = 0.026; // bends hinge on a line this far to the palm side
        public double thumbFrom = 0.058, thumbTo = 0.08; // t range over which the thumb takes over from the palm
        public double thumbFold = 78; // swing the thumb across the front of the fist
        public double thumbCurl = 35;
        public double thumbLen = 0.85;
        // The knight's clips define, in the rest pose, the direction a held blade points (world +Z) and roughly where the
        // forearm comes from. `turn` is the angle of the fingers around the blade axis (0 = straight down, toward +X positive)
        // and `lean` is how far the fist is pushed toward the thumb side so the wrist looks cocked, as in a sword grip.
        public Dictionary<string, double> turn = new Dictionary<string, double> { { "Right", 25 }, { "Left", -50 } };
        public Dictionary<string, double> lean = new Dictionary<string, double> { { "Right", 0.045 }, { "Left", 0.02 } };
        public double[] grip = { 0.118, 0.0, 0.034 }; // (s, t, n) of the centre of the closed fist, after scaling
    }

    public static partial class Herohands
    {
        public static readonly HandTune HAND_TUNE = new HandTune();

        static double smooth(double a, double b, double x) { var t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }
        const double DEG = Math.PI / 180;

        /** Plain, editable copy of a (possibly packed, interleaved) vertex attribute. */
        static THREE.BufferAttribute unpack(THREE.BufferGeometry g, string key)
        {
            var at = g.getAttribute(key);
            var f = new double[at.count * 3];
            for (int i = 0; i < at.count; i++) { f[i * 3] = at.getX(i); f[i * 3 + 1] = at.getY(i); f[i * 3 + 2] = at.getZ(i); }
            var out_ = new THREE.BufferAttribute(f, 3);
            g.setAttribute(key, out_);
            return out_;
        }

        class V { public THREE.SkinnedMesh sm; public int i; public double w; public THREE.Vector3 q; }

        /** Reshape both hands of a freshly loaded hero (rest pose). Adds empty Object3Ds named 'gripR' and 'gripL' under the hand bones. */
        public static void closeFists(THREE.Object3D inner)
        {
            var C = HAND_TUNE;
            inner.updateMatrixWorld(true);
            var meshes = new List<THREE.SkinnedMesh>();
            inner.traverse((ob) => { if (ob.isSkinnedMesh) meshes.Add((THREE.SkinnedMesh)ob); });

            foreach (var side in new[] { "Right", "Left" })
            {
                var bone = inner.getObjectByName($"{side}Hand");
                if (bone == null || bone.getObjectByName(side == "Right" ? "gripR" : "gripL") != null) continue;
                var O = new THREE.Vector3().setFromMatrixPosition(bone.matrixWorld);
                var elbow = inner.getObjectByName($"{side}ForeArm");
                var k = elbow != null ? O.distanceTo(new THREE.Vector3().setFromMatrixPosition(elbow.matrixWorld)) / 0.329 : 1; // model scale (1 for the 2.45 tall hero)

                // ---- gather the hand's vertices (rest-pose world positions and how much they belong to the hand bone)
                var verts = new List<V>();
                var toRaw = new Dictionary<THREE.SkinnedMesh, THREE.Matrix4>();
                var bones = new Dictionary<THREE.SkinnedMesh, int>();
                foreach (var sm in meshes)
                {
                    var bi = bone is THREE.Bone ? sm.skeleton.bones.IndexOf((THREE.Bone)bone) : -1;
                    THREE.BufferGeometry g = sm.geometry; THREE.BufferAttribute si = g.getAttribute("skinIndex"), sw = g.getAttribute("skinWeight");
                    if (bi < 0 || si == null || sw == null) continue;
                    // in the rest pose every bone moves a vertex the same way: world = A × stored position
                    sm.skeleton.update();
                    // PORT: three.js keeps skeleton.boneMatrices (bone.matrixWorld × boneInverse, as 32-bit floats); the same matrix is made here.
                    var boneMatrix = new THREE.Matrix4().multiplyMatrices(sm.skeleton.bones[bi].matrixWorld, sm.skeleton.boneInverses[bi]);
                    for (int e = 0; e < 16; e++) boneMatrix.elements[e] = Math.fround(boneMatrix.elements[e]);
                    var A = boneMatrix.multiply(sm.bindMatrix).premultiply(sm.bindMatrixInverse).premultiply(sm.matrixWorld);
                    toRaw[sm] = A.clone().invert();
                    var pos = g.getAttribute("position");
                    var p = new THREE.Vector3();
                    for (int i = 0; i < pos.count; i++)
                    {
                        double w = 0;
                        for (int c = 0; c < 4; c++) if (si.getComponent(i, c) == bi) w += sw.getComponent(i, c);
                        if (w < 0.004) continue;
                        p.fromBufferAttribute(pos, i).applyMatrix4(A);
                        verts.Add(new V { sm = sm, i = i, w = Math.min(1, w), q = p.clone().sub(O) });
                    }
                    bones[sm] = bi;
                }
                var solid = verts.Where((v) => v.w > 0.9).ToList();
                if (solid.Count < 20) continue;

                // ---- the open hand's own axes: F along the fingers, T toward the thumb, N out of the palm
                var far = solid.OrderByDescending((v) => v.q.lengthSq()).Take((int)Math.ceil(solid.Count * 0.15)).ToList();
                var F = far.Aggregate(new THREE.Vector3(), (s, v) => s.add(v.q)).normalize();
                THREE.Vector3 a = new THREE.Vector3(0, 0, 1).addScaledVector(F, -F.z).normalize(), b = new THREE.Vector3().crossVectors(F, a);
                double ma = 0, mb = 0;
                foreach (var v in solid) { ma += v.q.dot(a); mb += v.q.dot(b); }
                ma /= solid.Count; mb /= solid.Count;
                double caa = 0, cab = 0, cbb = 0;
                foreach (var v in solid) { double x = v.q.dot(a) - ma, y = v.q.dot(b) - mb; caa += x * x; cab += x * y; cbb += y * y; }
                var th = 0.5 * Math.atan2(2 * cab, caa - cbb); // the wide direction of the flat hand
                var T = a.clone().multiplyScalar(Math.cos(th)).addScaledVector(b, Math.sin(th)).normalize();
                double lo = 0, hi = 0;
                foreach (var v in solid) { var t = v.q.dot(T); lo = Math.min(lo, t); hi = Math.max(hi, t); }
                if (-lo > hi) T.negate(); // the thumb sticks out further than the little finger's edge
                var N = side == "Right" ? new THREE.Vector3().crossVectors(T, F) : new THREE.Vector3().crossVectors(F, T);

                // ---- where the closed fist should sit so the borrowed animations look right
                var turn = C.turn[side] * DEG;
                var Tg = new THREE.Vector3(0, 0, 1);
                var Fg = new THREE.Vector3(Math.sin(turn), -Math.cos(turn), 0);
                var Ng = side == "Right" ? new THREE.Vector3().crossVectors(Tg, Fg) : new THREE.Vector3().crossVectors(Fg, Tg);
                THREE.Matrix4 from = new THREE.Matrix4().makeBasis(F, T, N), to = new THREE.Matrix4().makeBasis(Fg, Tg, Ng);
                var R = new THREE.Quaternion().setFromRotationMatrix(to.multiply(from.transpose()));
                var ident = new THREE.Quaternion();

                // ---- bend every vertex
                double sK = C.knuckle * k, hw = C.jointBlend * k, piv = C.pivot * k;
                THREE.Vector3 out_ = new THREE.Vector3(); THREE.Quaternion rq = new THREE.Quaternion();
                var moved = new Dictionary<THREE.SkinnedMesh, Dictionary<int, THREE.Vector3>>();
                foreach (var v in verts)
                {
                    double s = v.q.dot(F), t = v.q.dot(T), n = v.q.dot(N);
                    if (v.w < 1 && s > 0.05 * k)
                    {
                        // a few finger and palm vertices were left partly on the forearm, which tears them off when the wrist turns
                        THREE.BufferAttribute si = v.sm.geometry.getAttribute("skinIndex"), sw = v.sm.geometry.getAttribute("skinWeight");
                        si.setXYZW(v.i, bones[v.sm], 0, 0, 0); sw.setXYZW(v.i, 1, 0, 0, 0);
                        si.needsUpdate = true; sw.needsUpdate = true;
                        v.w = 1;
                    }
                    var thumb = smooth(C.thumbFrom * k, C.thumbTo * k, t) * smooth(0.05 * k, 0.085 * k, s);
                    var u0 = (s - sK) * (1 - thumb); // distance past the knuckles (fingers only)
                    // palm proportions
                    if (thumb > 0)
                    {
                        // the thumb: shorten, swing it over the front of the fist about a line along the hand, then hook the tip
                        double t0 = C.thumbFrom * k, dt = (t - t0) * (1 - thumb + thumb * C.thumbLen);
                        var fold = C.thumbFold * DEG * thumb;
                        double tt = t0 + dt * Math.cos(fold) - n * Math.sin(fold), nn = dt * Math.sin(fold) + n * Math.cos(fold);
                        t = tt; n = nn;
                        var curl = C.thumbCurl * DEG * thumb * smooth(0.01 * k, 0.05 * k, dt);
                        double s0 = 0.12 * k, ds = s - s0, dn = n - 0.03 * k;
                        s = s0 + ds * Math.cos(curl) + dn * Math.sin(curl); n = 0.03 * k - ds * Math.sin(curl) + dn * Math.cos(curl);
                    }
                    if (u0 > -hw)
                    {
                        var u = u0 * C.fingerLen;
                        var fin = smooth(-hw, hw, u0);
                        n *= 1 - fin * (1 - C.fingerThick);
                        t *= 1 - smooth(0, 0.05 * k, u0) * (1 - C.fingerGather);
                        s = sK + (u0 > 0 ? u : u0);
                        for (int j = C.joints.Length - 1; j >= 0; j--)
                        { // fingertip first
                            double uj = C.joints[j][0] * k, ang = C.joints[j][1] * DEG * smooth(uj - hw, uj + hw, u);
                            if (ang <= 0) continue;
                            double ds = s - (sK + uj), dn = n - piv, c = Math.cos(ang), sn = Math.sin(ang);
                            s = sK + uj + ds * c - dn * sn; n = piv + ds * sn + dn * c;
                        }
                    }
                    s = (s - sK) + sK * C.palmLen; // the palm shortens toward the wrist; the fingers ride along
                    if (s < sK * C.palmLen) s = (s + sK * (1 - C.palmLen)) * C.palmLen;
                    n *= C.thick;
                    var sc = C.size;
                    // cock the wrist: slide the body of the fist toward the thumb side
                    var lean = C.lean[side] * k * smooth(0, 0.08 * k, v.q.dot(F));
                    out_.set(0, 0, 0).addScaledVector(F, s * sc).addScaledVector(T, t * sc + lean).addScaledVector(N, n * sc);
                    // cuff vertices shared with the forearm only go part of the way round
                    rq.copy(ident).slerp(R, v.w);
                    out_.applyQuaternion(rq);
                    if (v.w < 1) out_.lerp(v.q.clone().applyQuaternion(rq), 1 - v.w);
                    Dictionary<int, THREE.Vector3> m;
                    if (!moved.TryGetValue(v.sm, out m)) moved[v.sm] = (m = new Dictionary<int, THREE.Vector3>());
                    m[v.i] = out_.clone().add(O);
                }

                // ---- write the new positions and smooth normals back
                foreach (var mv in moved)
                {
                    var sm = mv.Key; var m = mv.Value;
                    var g = sm.geometry;
                    if (!(g.userData.ContainsKey("fistEdit") && (bool)g.userData["fistEdit"]))
                    { // meshes share nothing yet: this copy belongs to this hero
                        unpack(g, "position");
                        if (g.getAttribute("normal") != null) unpack(g, "normal");
                        g.userData["fistEdit"] = true;
                    }
                    THREE.BufferAttribute pos = g.getAttribute("position"), nor = g.getAttribute("normal");
                    var inv = toRaw[sm];
                    var p = new THREE.Vector3();
                    // PORT: the attribute is a Float32Array on the web; Math.fround keeps the stored numbers (and the keys made from them below) the same.
                    foreach (var iw in m) { p.copy(iw.Value).applyMatrix4(inv); pos.setXYZ(iw.Key, Math.fround(p.x), Math.fround(p.y), Math.fround(p.z)); }
                    pos.needsUpdate = true;
                    if (nor != null && g.index != null)
                    {
                        Func<int, string> key = (i) => $"{(long)Math.round(pos.getX(i) * 2e4)},{(long)Math.round(pos.getY(i) * 2e4)},{(long)Math.round(pos.getZ(i) * 2e4)}";
                        var acc = new Dictionary<string, THREE.Vector3>();
                        var ix = g.index; THREE.Vector3 pa = new THREE.Vector3(), pb = new THREE.Vector3(), pc = new THREE.Vector3(), fn = new THREE.Vector3();
                        for (int f = 0; f < ix.count; f += 3)
                        {
                            int ia = ix.geti(f), ib = ix.geti(f + 1), ic = ix.geti(f + 2);
                            if (!m.ContainsKey(ia) && !m.ContainsKey(ib) && !m.ContainsKey(ic)) continue;
                            pa.fromBufferAttribute(pos, ia); pb.fromBufferAttribute(pos, ib); pc.fromBufferAttribute(pos, ic);
                            fn.subVectors(pb, pa).cross(pc.sub(pa)); // length = twice the area, so big faces count for more
                            foreach (var i in new[] { ia, ib, ic })
                            {
                                if (!m.ContainsKey(i)) continue;
                                var kk = key(i);
                                THREE.Vector3 s;
                                if (acc.TryGetValue(kk, out s)) s.add(fn); else acc[kk] = fn.clone();
                            }
                        }
                        foreach (var i in m.Keys)
                        {
                            THREE.Vector3 s;
                            if (!acc.TryGetValue(key(i), out s) || s.lengthSq() == 0) continue;
                            fn.copy(s).normalize();
                            nor.setXYZ(i, Math.fround(fn.x), Math.fround(fn.y), Math.fround(fn.z));
                        }
                        nor.needsUpdate = true;
                    }
                    g.computeBoundingSphere();
                    g.computeBoundingBox();
                }

                // ---- the grip socket: +Y is the way a held blade points (out of the thumb side), +Z points out of the back of the hand
                var socket = new THREE.Object3D();
                socket.name = side == "Right" ? "gripR" : "gripL";
                var gc = new THREE.Vector3().addScaledVector(Fg, C.grip[0] * k * C.size).addScaledVector(Tg, (C.grip[1] + C.lean[side]) * k).addScaledVector(Ng, C.grip[2] * k * C.size).add(O);
                var basis = new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(Tg, Ng.clone().negate()), Tg, Ng.clone().negate());
                var world = new THREE.Matrix4().compose(gc, new THREE.Quaternion().setFromRotationMatrix(basis), new THREE.Vector3(1, 1, 1));
                new THREE.Matrix4().copy(bone.matrixWorld).invert().multiply(world).decompose(socket.position, socket.quaternion, socket.scale);
                bone.add(socket);
                socket.updateMatrixWorld(true);
            }
        }
    }
}
