// Port of src/world.ts
// The 3D world: terrain, water, trees, rocks, grass, the village and the arena.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    /// <summary>
    /// What buildWorld returns (the TS interface `World`).
    /// PORT: named World_ because the module's static class already has the name World.
    /// </summary>
    public class World_
    {
        public Action<double> update;
        public Action<double> setNight;
        public Action<THREE.Vector3, THREE.Vector3> setSeeThrough;
        public HTMLCanvasElement minimap;
    }

    public static partial class World
    {
        /** The grim, rusty look is the game's look now. ?look=old brings back the earlier bright world. */
        public static readonly bool GRIM = location.param("look") != "old";
        /** Pick the colour for the look that is on: grim first, the earlier bright one second. */
        static T pick<T>(T grim, T old) { return GRIM ? grim : old; }

        public const double SIZE = 240;
        public const double WATER_Y = -0.5;
        public class VillageDef { public double x, z; }
        public class ArenaDef { public double x, z, r; }
        public class BridgeDef { public double x0, x1, z0, z1, y; }
        public static readonly VillageDef VILLAGE = new VillageDef { x = 0, z = 78 };
        public static readonly ArenaDef ARENA = new ArenaDef { x = 0, z = -86, r = 20 };
        public static readonly BridgeDef BRIDGE = new BridgeDef { x0 = -2.4, x1 = 2.4, z0 = 10.5, z1 = 29.5, y = 0.45 };

        public static double smooth(double a, double b, double x)
        {
            double t = Math.min(1, Math.max(0, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }
        public static double lerp(double a, double b, double t) { return a + (b - a) * t; }

        // ---------- Noise ----------
        static double hash(double x, double y)
        {
            unchecked
            {
                int h = Math.imul(JS.i32(x), 374761393) + Math.imul(JS.i32(y), 668265263);
                h = Math.imul(h ^ (int)((uint)h >> 13), 1274126177);
                h ^= (int)((uint)h >> 16);
                return (uint)h / 4294967295.0;
            }
        }
        static double vnoise(double x, double y)
        {
            double xi = Math.floor(x), yi = Math.floor(y);
            double xf = x - xi, yf = y - yi;
            double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf);
            double a = hash(xi, yi), b = hash(xi + 1, yi), c = hash(xi, yi + 1), d = hash(xi + 1, yi + 1);
            return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        }
        public static double fbm(double x, double y)
        {
            return vnoise(x, y) * 0.55 + vnoise(x * 2.1, y * 2.1) * 0.3 + vnoise(x * 4.3, y * 4.3) * 0.15;
        }
        public static Func<double> seeded(double seed_)
        {
            int seed = toInt32(seed_);
            return () =>
            {
                unchecked
                {
                    seed |= 0;
                    seed = seed + 0x6d2b79f5;
                    int t = Math.imul(seed ^ (int)((uint)seed >> 15), 1 | seed);
                    t = (t + Math.imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
                    return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
                }
            };
        }
        // PORT: JS `seed |= 0` for any number (wraps modulo 2^32, drops the fraction); JS.i32 only covers the long range.
        static int toInt32(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            double m = System.Math.Truncate(v) % 4294967296.0;
            if (m < 0) m += 4294967296.0;
            return unchecked((int)(uint)m);
        }

        // ---------- Layout ----------
        public static double pathX(double z)
        {
            return Math.sin(z * 0.045) * 4 * smooth(8, 24, Math.abs(z - 20));
        }
        public static double pathDist(double x, double z)
        {
            double d = double.PositiveInfinity;
            if (z > -74 && z < 68) d = Math.abs(x - pathX(z));
            double vr = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
            return Math.min(d, Math.abs(vr - 12));
        }
        public static double riverZ(double x)
        {
            return 20 + Math.sin(x * 0.05) * 3 * smooth(4, 14, Math.abs(x));
        }

        public static double height(double x, double z)
        {
            double h = (fbm(x * 0.035 + 10, z * 0.035 + 3) - 0.36) * 4.6;

            // Mountains in the north, with a pass and the arena carved out
            double north = smooth(-40, -66, z);
            double corridor = (1 - smooth(5, 11, Math.abs(x - pathX(z)))) * (1 - smooth(-66, -72, z));
            double arenaD = Math.hypot(x - ARENA.x, z - ARENA.z);
            double arenaOpen = 1 - smooth(ARENA.r - 2, ARENA.r + 4, arenaD);
            double open = Math.max(corridor, arenaOpen);
            h += north * (1 - open) * (10 + fbm(x * 0.06, z * 0.06) * 24);

            // Walls around the edge of the world
            double e = Math.max(Math.abs(x), Math.abs(z));
            h += smooth(96, 116, e) * (14 + fbm(x * 0.08, z * 0.08) * 12);

            // Flat village and arena floor
            h = lerp(0.2, h, smooth(18, 30, Math.hypot(x - VILLAGE.x, z - VILLAGE.z)));
            h = lerp(0.4, h, smooth(ARENA.r - 3, ARENA.r + 1, arenaD));

            // Smooth the path
            double pd = pathDist(x, z);
            h = lerp(Math.min(h, 0.2 + h * 0.25), h, smooth(1.5, 4.5, pd));

            // River
            double rd = Math.abs(z - riverZ(x));
            h = lerp(-2.4, h, smooth(3.5, 8.5, rd));
            return h;
        }

        public static bool onBridge(double x, double z)
        {
            return x > BRIDGE.x0 && x < BRIDGE.x1 && z > BRIDGE.z0 && z < BRIDGE.z1;
        }
        public static double groundY(double x, double z)
        {
            if (onBridge(x, z)) return BRIDGE.y;
            return height(x, z);
        }
        public static bool walkable(double x, double z)
        {
            if (Math.abs(x) > 108 || Math.abs(z) > 108) return false;
            if (onBridge(x, z)) return true;
            double h = height(x, z);
            return h > WATER_Y + 0.05 && h < 2.9;
        }

        // ---------- Colliders ----------
        class Circle { public double x, z, r; }
        class Box { public double x0, x1, z0, z1; }
        static readonly List<Circle> circles = new List<Circle>();
        static readonly List<Box> boxes = new List<Box>();
        static readonly Dictionary<long, List<Circle>> grid = new Dictionary<long, List<Circle>>();
        const double CELL = 4;
        // PORT: the web code keys the grid with the text `${cx},${cz}`. Here the same two whole numbers are packed
        // into one long, so collide() (called for everything that moves, every frame) makes no garbage.
        static long cellKey(double cx, double cz) { return unchecked(((long)cx << 32) ^ ((long)cz & 0xffffffffL)); }
        static void addCircle(double x, double z, double r)
        {
            var c = new Circle { x = x, z = z, r = r };
            circles.Add(c);
            long k = cellKey(Math.floor(x / CELL), Math.floor(z / CELL));
            if (!grid.ContainsKey(k)) grid[k] = new List<Circle>();
            grid[k].Add(c);
        }
        static void addBox(double cx, double cz, double w, double d)
        {
            boxes.Add(new Box { x0 = cx - w / 2, x1 = cx + w / 2, z0 = cz - d / 2, z1 = cz + d / 2 });
        }

        /** Push a circle at p (radius r) out of trees, rocks and buildings. */
        // PORT: the web function takes any object with x and z and moves it. C# has no such loose type, so the
        // position goes in and out through two refs: collide(ref P.x, ref P.z, r). A Vector3 overload follows.
        public static void collide(ref double px, ref double pz, double r)
        {
            double cx = Math.floor(px / CELL), cz = Math.floor(pz / CELL);
            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
            {
                List<Circle> list;
                if (!grid.TryGetValue(cellKey(cx + i, cz + j), out list)) continue;
                foreach (var c in list)
                {
                    double dx = px - c.x, dz = pz - c.z;
                    double d = Math.hypot(dx, dz), min = r + c.r;
                    if (d < min && d > 0.0001) { px = c.x + (dx / d) * min; pz = c.z + (dz / d) * min; }
                }
            }
            foreach (var b in boxes)
            {
                double qx = Math.max(b.x0, Math.min(px, b.x1)), qz = Math.max(b.z0, Math.min(pz, b.z1));
                double dx = px - qx, dz = pz - qz;
                double d = Math.hypot(dx, dz);
                if (d < r)
                {
                    if (d > 0.0001) { px = qx + (dx / d) * r; pz = qz + (dz / d) * r; }
                    else
                    {
                        var opts = new List<double[]> { new double[] { px - b.x0, -1, 0 }, new double[] { b.x1 - px, 1, 0 }, new double[] { pz - b.z0, 0, -1 }, new double[] { b.z1 - pz, 0, 1 } };
                        opts = opts.OrderBy((a) => a[0]).ToList();
                        double sx = opts[0][1], sz = opts[0][2];
                        if (sx != 0) px = sx < 0 ? b.x0 - r : b.x1 + r;
                        if (sz != 0) pz = sz < 0 ? b.z0 - r : b.z1 + r;
                    }
                }
            }
        }
        public static void collide(THREE.Vector3 p, double r) { collide(ref p.x, ref p.z, r); }

        // ---------- Building helpers ----------
        static THREE.MeshStandardMaterial std(THREE.ColorRepresentation color, THREE.MaterialParameters extra = null)
        {
            return new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = color, flatShading = true, roughness = 0.85 }.with(extra));
        }

        static THREE.Mesh mesh(THREE.BufferGeometry geo, THREE.Material mat, double x = 0, double y = 0, double z = 0, THREE.Object3D parent = null)
        {
            var m = new THREE.Mesh(geo, mat);
            m.position.set(x, y, z);
            m.castShadow = true;
            m.receiveShadow = true;
            parent?.add(m);
            return m;
        }

        /** A tiling grain texture for the ground (blotches + speckles), so it never looks like flat plastic. */
        static THREE.CanvasTexture groundDetail()
        {
            const int N = 256; var cv = new HTMLCanvasElement(N, N);
            var x = cv.getContext("2d");
            var img = x.createImageData(N, N);
            var r = seeded(77);
            // tileable value noise at two scales + speckles
            Func<int, Func<double, double, double>> g = (sz) =>
            {
                var a = new double[sz * sz]; for (int n = 0; n < a.Length; n++) a[n] = r();
                return (u, v) =>
                {
                    double fx = u * sz, fy = v * sz, ix = Math.floor(fx), iy = Math.floor(fy), tx = fx - ix, ty = fy - iy;
                    Func<double, double, double> at = (i, j) => a[(int)(((j % sz + sz) % sz) * sz + ((i % sz + sz) % sz))];
                    double sx = tx * tx * (3 - 2 * tx), sy = ty * ty * (3 - 2 * ty);
                    return (at(ix, iy) * (1 - sx) + at(ix + 1, iy) * sx) * (1 - sy) + (at(ix, iy + 1) * (1 - sx) + at(ix + 1, iy + 1) * sx) * sy;
                };
            };
            Func<double, double, double> big = g(8), mid = g(32);
            // grim look: rougher, blotchier earth (mud and dead grass), with a faint warm/cold drift between the blotches
            Func<double, double, double> blot = GRIM ? g(16) : null, fine = GRIM ? g(64) : null;
            Func<double, double> cl = (q) => Math.max(0, Math.min(255, Math.round(q)));
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
            {
                double u = (double)i / N, v = (double)j / N;
                double k = 0.88 + big(u, v) * 0.08 + mid(u, v) * 0.08;
                double tr = 1, tb = 1;
                if (blot != null && fine != null)
                {
                    double bl = blot(u, v);
                    k = 0.68 + big(u, v) * 0.14 + bl * 0.2 + mid(u, v) * 0.1 + fine(u, v) * 0.08;
                    tr = 1.03 - bl * 0.06; tb = 0.92 + bl * 0.12;
                    if (r() < 0.05) k -= 0.2; else if (r() < 0.025) k += 0.14;
                }
                else if (r() < 0.04) k -= 0.12; else if (r() < 0.03) k += 0.08;
                int o = (j * N + i) * 4; double b = k * 255;
                img.data[o] = (byte)cl(b * tr); img.data[o + 1] = (byte)cl(b); img.data[o + 2] = (byte)cl(b * tb); img.data[o + 3] = 255;
            }
            x.putImageData(img, 0, 0);
            var tex = new THREE.CanvasTexture(cv);
            tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
            tex.repeat.set(SIZE / 6, SIZE / 6);
            tex.colorSpace = THREE.SRGBColorSpace;
            tex.anisotropy = 4;
            return tex;
        }

        /** A bare, crooked dead tree: a bent trunk with forked branches, merged into one low-poly mesh with the bark shades baked in. */
        static THREE.BufferGeometry deadTreeGeo(double seed)
        {
            var r = seeded(seed);
            var parts = new List<THREE.BufferGeometry>();
            THREE.Vector3 up = new THREE.Vector3(0, 1, 0), a = new THREE.Vector3(), b = new THREE.Vector3(), d = new THREE.Vector3();
            THREE.Quaternion q = new THREE.Quaternion(); THREE.Matrix4 m = new THREE.Matrix4(); THREE.Vector3 one = new THREE.Vector3(1, 1, 1);
            // type P3 = [number, number, number]  →  double[3]
            Action<double[], double[], double, double, double, int> seg = (p0, p1, r0, r1, shade, sides) =>
            {
                a.fromArray(p0); b.fromArray(p1); d.subVectors(b, a);
                var g = new THREE.CylinderGeometry(r1, r0, d.length(), sides, 1, true).toNonIndexed();
                q.setFromUnitVectors(up, d.normalize());
                g.applyMatrix4(m.compose(a.add(b).multiplyScalar(0.5), q, one));
                int n = g.attributes.position.count; var col = new double[n * 3];
                for (int i = 0; i < n; i += 3)
                { // one shade per facet
                    double k = shade * (0.8 + r() * 0.4);
                    for (int j = 0; j < 3; j++) { col[(i + j) * 3] = k; col[(i + j) * 3 + 1] = k * 0.96; col[(i + j) * 3 + 2] = k * 0.9; }
                }
                g.setAttribute("color", new THREE.BufferAttribute(col, 3));
                g.deleteAttribute("uv");
                parts.Add(g);
            };
            double H = 2.7 + r() * 1.1; Func<double> lean = () => (r() - 0.5) * 0.55;
            double[] t0 = { 0, -0.25, 0 }, t1 = { lean() * 0.5, H * 0.42, lean() * 0.5 };
            double[] t2 = { t1[0] + lean(), H * 0.76, t1[2] + lean() }, t3 = { t2[0] + lean(), H, t2[2] + lean() };
            seg(t0, t1, 0.34, 0.23, 0.78, 6); seg(t1, t2, 0.23, 0.16, 0.9, 5); seg(t2, t3, 0.16, 0.1, 1, 5);
            int nb = 4 + (int)Math.floor(r() * 3); double a0 = r() * 6;
            for (int i = 0; i < nb; i++)
            {
                var from = i < 2 ? t3 : i < 4 ? t2 : t1;
                double ang = a0 + i * 2.4 + r() * 0.8, out_ = 0.9 + r() * 0.9, rise = 0.5 + r() * 1.0;
                double[] e = { from[0] + Math.cos(ang) * out_, from[1] + rise, from[2] + Math.sin(ang) * out_ };
                seg(from, e, 0.11, 0.07, 1.05, 4);
                for (int k = 0; k < 2; k++)
                {
                    double a2 = ang + (k != 0 ? 0.75 : -0.65) + (r() - 0.5) * 0.4, o2 = 0.5 + r() * 0.7;
                    seg(e, new double[] { e[0] + Math.cos(a2) * o2, e[1] + 0.35 + r() * 0.8, e[2] + Math.sin(a2) * o2 }, 0.065, 0.035, 1.18, 4);
                }
            }
            return THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        }

        /** Gathers shapes per material and bakes each material's pieces into one mesh, so a detailed building costs only a few draw calls. */
        // PORT: in the web code this is the closure `batch()` inside buildWorld; the object it returns is this class.
        class Batch
        {
            readonly Dictionary<THREE.Material, List<THREE.BufferGeometry>> lists = new Dictionary<THREE.Material, List<THREE.BufferGeometry>>();
            readonly THREE.Matrix4 tm = new THREE.Matrix4(); readonly THREE.Quaternion tq = new THREE.Quaternion(); readonly THREE.Euler te = new THREE.Euler(); readonly THREE.Vector3 tv = new THREE.Vector3(), one = new THREE.Vector3(1, 1, 1);
            public void add(THREE.BufferGeometry geo, THREE.Material mat, double x = 0, double y = 0, double z = 0, double rx = 0, double ry = 0, double rz = 0)
            {
                var g = geo.index != null ? geo.toNonIndexed() : geo;
                g.deleteAttribute("uv");
                g.applyMatrix4(tm.compose(tv.set(x, y, z), tq.setFromEuler(te.set(rx, ry, rz)), one));
                if (!lists.ContainsKey(mat)) lists[mat] = new List<THREE.BufferGeometry>();
                lists[mat].Add(g);
            }
            public void box(double w, double h, double d, THREE.Material mat, double x = 0, double y = 0, double z = 0, double rx = 0, double ry = 0, double rz = 0) { add(new THREE.BoxGeometry(w, h, d), mat, x, y, z, rx, ry, rz); }
            public void build(THREE.Object3D parent)
            {
                foreach (var kv in lists) { var mat = kv.Key; var list = kv.Value; var m = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(list, false), mat); m.castShadow = true; m.receiveShadow = true; parent.add(m); }
            }
        }

        public static World_ buildWorld(THREE.Object3D scene, double[][] clearings = null)
        {
            if (clearings == null) clearings = new double[0][];
            var rand = seeded(1234);
            var timeU = new THREE.Uniform<double>(0);
            var seeP = new THREE.Uniform<THREE.Vector3>(new THREE.Vector3(0, -999, 0));
            var seeC = new THREE.Uniform<THREE.Vector3>(new THREE.Vector3(0, -998, 0));

            // ---------- Terrain ----------
            const int SEG = 150;
            THREE.BufferGeometry geo = new THREE.PlaneGeometry(SIZE, SIZE, SEG, SEG);
            geo.rotateX(-Math.PI / 2);
            var pos = geo.attributes.position;
            for (int i = 0; i < pos.count; i++) pos.setY(i, height(pos.getX(i), pos.getZ(i)));
            geo.computeVertexNormals();
            // Painted ground: smooth shading, colors blended per vertex from several noise layers (no big flat facets)
            var colors = new double[pos.count * 3];
            THREE.Color c = new THREE.Color(), t = new THREE.Color();
            // Grim look: dead yellow-grey grass, mud, ash and dark wet rock. (Second colour of each pair: the earlier bright world.)
            Func<string, string, THREE.Color> K = (grim, old) => new THREE.Color(pick(grim, old));
            THREE.Color grassDark = K("#494c3d", "#3f7a2e"), grassMid = K("#60624c", "#5f9e3b"), grassSun = K("#7c7959", "#93c255");
            THREE.Color forest = K("#363c32", "#2e5a26"), meadow = K("#827a57", "#b3a84c"), clay = K("#4b4138", "#7d6545");
            THREE.Color dirtA = K("#6c5847", "#8a6a45"), dirtB = K("#857059", "#a5835a");
            THREE.Color rockA = K("#3e4045", "#6f6860"), rockB = K("#595b60", "#8b847b");
            THREE.Color sand = K("#4a443a", "#c9b384"), snow = K("#a9adb4", "#e9ecf2");
            THREE.Color ash = new THREE.Color("#74777b"), mud = new THREE.Color("#4e423a");
            var nrm = geo.attributes.normal;
            for (int i = 0; i < pos.count; i++)
            {
                double x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i);
                double steep = 1 - nrm.getY(i); // 0 flat .. 1 wall
                double n = fbm(x * 0.08, z * 0.08), n2 = fbm(x * 0.35 + 17, z * 0.35 - 9);
                double arenaD = Math.hypot(x - ARENA.x, z - ARENA.z);
                // grass: dark in hollows, sunny on rises, patchy
                c.copy(grassDark).lerp(grassMid, n).lerp(grassSun, Math.max(0, n2 - 0.45) * 0.9);
                double f = fbm(x * 0.03 + 50, z * 0.03);
                if (f > 0.5) c.lerp(forest, Math.min(0.75, (f - 0.5) * 3));
                double m = fbm(x * 0.045 + 200, z * 0.045 - 80);
                if (m > 0.62) c.lerp(meadow, Math.min(0.35, (m - 0.62) * 3));
                if (m < 0.28) c.lerp(clay, Math.min(0.25, (0.28 - m) * 2.5));
                if (GRIM)
                {
                    // drifts of grey ash, and trampled mud in the village square
                    double a = fbm(x * 0.06 + 300, z * 0.06 + 40);
                    if (a > 0.6) c.lerp(ash, Math.min(0.55, (a - 0.6) * 4));
                    double vd = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
                    if (vd < 24) c.lerp(mud, (0.3 + n2 * 0.4) * (1 - smooth(14, 24, vd)));
                }
                // dirt paths with soft edges
                double pd = pathDist(x, z);
                if (pd < 2.1) c.lerp(t.copy(dirtA).lerp(dirtB, n2), Math.min(1, (2.1 - pd) / 0.7));
                // sand by the water
                if (y < WATER_Y + 0.6) c.lerp(sand, Math.min(1, (WATER_Y + 0.6 - y) / 0.4));
                // stone arena floor
                if (arenaD < ARENA.r) c.lerp(t.copy(rockA).lerp(rockB, n2), Math.min(1, (ARENA.r - arenaD) / 2));
                // rock on slopes and heights, snow on peaks
                double rock = Math.max(Math.min(1, (steep - 0.18) * 4), Math.min(1, (y - 3) / 2));
                if (rock > 0) c.lerp(t.copy(rockA).lerp(rockB, n), rock);
                if (y > 12) c.lerp(snow, Math.min(1, (y - 12) / 2));
                // fake ambient occlusion: darker in valleys and at the foot of slopes
                c.multiplyScalar(0.86 + 0.14 * Math.min(1, Math.max(0, (y + 1.5) / 4)) - steep * 0.08);
                colors[i * 3] = c.r; colors[i * 3 + 1] = c.g; colors[i * 3 + 2] = c.b;
            }
            geo.setAttribute("color", new THREE.BufferAttribute(colors, 3));
            var terrain = new THREE.Mesh(geo, new THREE.MeshStandardMaterial(new THREE.MaterialParameters { vertexColors = true, roughness = 0.96, map = groundDetail(), envMapIntensity = 0.35 }));
            terrain.receiveShadow = true;
            scene.add(terrain);

            // ---------- Water ----------
            var waterMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = pick("#14242b", "#155f82"), transparent = true, opacity = 0.9, roughness = pick(0.3, 0.22), metalness = 0.05, envMapIntensity = pick(0.3, 0.22) });
            double waterOpacity = pick(0.9, 0.76);
            // PORT: onBeforeCompile (the wave in the vertex shader) → the Unity shader Embervale/LitWater, same formula.
            waterMat.shader = "Embervale/LitWater";
            waterMat.uniforms = new Dictionary<string, THREE.IUniform> { { "uTime", timeU } };
            var water = new THREE.Mesh(new THREE.PlaneGeometry(SIZE, SIZE, 120, 120), waterMat);
            water.rotation.x = -Math.PI / 2;
            water.position.y = WATER_Y;
            scene.add(water);

            // ---------- Wind shader for grass and leaves ----------
            // Trees sway in the wind, and turn see-through where they block the view of the hero.
            // PORT: onBeforeCompile (sway + the dithered see-through hole) → the Unity shader Embervale/LitWind.
            // The web shader bakes the sway into its text with toFixed(3); here it is the number `Amount`
            // (only the dead trees differ, by a hair: 0.012 * 0.6 was printed as 0.007, the shader uses 0.0072).
            THREE.MeshStandardMaterial windy(THREE.MeshStandardMaterial m, double amount)
            {
                m.shader = "Embervale/LitWind";
                m.uniforms = new Dictionary<string, THREE.IUniform> {
                    { "uTime", timeU },
                    { "uSeeP", seeP },
                    { "uSeeC", seeC },
                    { "Amount", new THREE.Uniform<double>(amount) },
                };
                return m;
            }

            // ---------- Trees ----------
            const int MAXT = 900;
            var trunkGeo = new THREE.CylinderGeometry(0.16, 0.24, 1.2, 6).translate(0, 0.6, 0);
            var pineGeo = new THREE.ConeGeometry(1, 2.2, 7).translate(0, 1.1, 0);
            var roundGeo = new THREE.IcosahedronGeometry(1, 0).translate(0, 0.6, 0);
            var trunks = new THREE.InstancedMesh(trunkGeo, windy(std(pick("#33291f", "#6b4a2b")), 0), MAXT);
            var pineLo = new THREE.InstancedMesh(pineGeo, windy(std("#ffffff"), 0.04), MAXT);
            var pineHi = new THREE.InstancedMesh(pineGeo, windy(std("#ffffff"), 0.06), MAXT);
            var rounds = new THREE.InstancedMesh(roundGeo, windy(std("#ffffff"), 0.08), GRIM ? 1 : MAXT * 3);
            var pineTop = new THREE.InstancedMesh(pineGeo, windy(std("#ffffff"), 0.08), MAXT);
            // Grim look: the leafy round trees are bare, dead ones (three crooked shapes)
            var deadMat = windy(std("#ffffff", new THREE.MaterialParameters { vertexColors = true, roughness = 0.95 }), 0.012);
            var deads = GRIM ? new double[] { 11, 23, 37 }.Select((sd) => new THREE.InstancedMesh(deadTreeGeo(sd), deadMat, MAXT)).ToList() : new List<THREE.InstancedMesh>();
            foreach (var m in new List<THREE.InstancedMesh> { trunks, pineLo, pineHi, rounds, pineTop }.Concat(deads)) { m.castShadow = true; m.receiveShadow = true; m.count = 0; }
            THREE.Matrix4 M = new THREE.Matrix4(); THREE.Quaternion Q = new THREE.Quaternion(); THREE.Vector3 S = new THREE.Vector3(), V = new THREE.Vector3(); THREE.Euler E = new THREE.Euler();
            void put(THREE.InstancedMesh im, double x, double y, double z, double sx, double sy, double sz, double ry, THREE.Color col = null)
            {
                Q.setFromEuler(E.set(0, ry, 0));
                M.compose(V.set(x, y, z), Q, S.set(sx, sy, sz));
                im.setMatrixAt(im.count, M);
                if (col != null) im.setColorAt(im.count, col);
                im.count++;
            }
            bool treeOK(double x, double z)
            {
                double h = height(x, z);
                if (h < 0 || h > 9) return false;
                if (pathDist(x, z) < 4) return false;
                if (Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 27) return false;
                if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r + 3) return false;
                if (Math.abs(z - riverZ(x)) < 7) return false;
                // monster fields are open clearings so fights are easy to read (a few trees stay)
                foreach (var cl in clearings) { double cx = cl[0], cz = cl[1], cr = cl[2]; if (Math.hypot(x - cx, z - cz) < cr && (((Math.sin(x * 12.9898 + z * 78.233) * 43758.5453) % 1) + 1) % 1 > 0.12) return false; }
                return true;
            }
            // Both looks roll the same dice in the same order (`rand`), so every tree, rock and tuft stands in the same place
            // whichever look is on; the grim look takes its own colours and shapes from a second set of dice (`lr`).
            var lr = seeded(4321);
            int nTrees = 0;
            for (int i = 0; i < 6000 && nTrees < MAXT; i++)
            {
                double x = (rand() - 0.5) * 220, z = (rand() - 0.5) * 220;
                bool dense = fbm(x * 0.03 + 50, z * 0.03) > 0.55;
                if (rand() > (dense ? 0.9 : 0.12) || !treeOK(x, z)) continue;
                double y = height(x, z) - 0.1;
                double s = 0.8 + rand() * 0.7;
                double ry = rand() * Math.PI * 2;
                nTrees++;
                var tint = new THREE.Color().setHSL(0.27 + rand() * 0.08, 0.5, 0.25 + rand() * 0.1);
                bool isPine = rand() < 0.55;
                var t2 = tint;
                if (!isPine)
                {
                    // Round trees come in seasons: green, autumn gold and red, and pink blossom near the village
                    double r = rand();
                    bool nearVillage = Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 55;
                    t2 = nearVillage && r < 0.25 ? new THREE.Color("#f0a2c4").offsetHSL(0, 0, (rand() - 0.5) * 0.08)
                        : r < 0.16 ? new THREE.Color("#d9822b").offsetHSL((rand() - 0.5) * 0.03, 0, (rand() - 0.5) * 0.1)
                        : r < 0.26 ? new THREE.Color("#e3b43a").offsetHSL(0, 0, (rand() - 0.5) * 0.08)
                        : r < 0.33 ? new THREE.Color("#b8432f").offsetHSL(0, 0, (rand() - 0.5) * 0.08)
                        : tint.clone().offsetHSL(-0.04, 0.1, 0.08);
                }
                if (GRIM && isPine)
                {
                    // gaunt, dark needle pines on a tall bare trunk; a few are dying and rust-brown
                    bool dying = lr() < 0.14;
                    var needle = dying ? new THREE.Color().setHSL(0.06 + lr() * 0.03, 0.35, 0.06 + lr() * 0.025) : new THREE.Color().setHSL(0.38 + lr() * 0.1, 0.25, 0.03 + lr() * 0.022);
                    double w = 0.82 + lr() * 0.2;
                    put(trunks, x, y, z, s * 0.9, s * 2.3, s * 0.9, ry);
                    if (!dying || lr() < 0.5) put(pineLo, x, y + 1.6 * s, z, 1.2 * s * w, 1.25 * s, 1.2 * s * w, ry, needle);
                    put(pineHi, x, y + 2.8 * s, z, 0.9 * s * w, 1.1 * s, 0.9 * s * w, ry + 0.5, needle.clone().offsetHSL(0, 0, 0.008));
                    put(pineTop, x, y + 3.9 * s, z, 0.58 * s * w, 1.0 * s, 0.58 * s * w, ry + 1, needle.clone().offsetHSL(0, 0, 0.016));
                }
                else if (GRIM)
                {
                    // bare dead trees: grey, cracked bark
                    var bark = new THREE.Color().setHSL(0.07 + lr() * 0.04, 0.1 + lr() * 0.08, 0.13 + lr() * 0.1);
                    double k = s * (0.95 + lr() * 0.35);
                    put(deads[(int)Math.floor(lr() * deads.Count)], x, y, z, k, k * (0.9 + lr() * 0.3), k, ry, bark);
                }
                else if (isPine)
                {
                    put(trunks, x, y, z, s, s, s, ry);
                    put(pineLo, x, y + 1.0 * s, z, 1.4 * s, 1.3 * s, 1.4 * s, ry, tint);
                    put(pineHi, x, y + 2.3 * s, z, 1.05 * s, 1.0 * s, 1.05 * s, ry + 0.5, tint.clone().offsetHSL(0, 0, 0.04));
                    put(pineTop, x, y + 3.4 * s, z, 0.7 * s, 0.85 * s, 0.7 * s, ry + 1, tint.clone().offsetHSL(0, 0, 0.08));
                }
                else
                {
                    put(trunks, x, y, z, s, s, s, ry);
                    put(rounds, x, y + 1.7 * s, z, 1.35 * s, 1.15 * s, 1.35 * s, ry, t2);
                    put(rounds, x + 0.7 * s, y + 1.35 * s, z + 0.3 * s, 0.9 * s, 0.8 * s, 0.9 * s, ry + 1, t2.clone().offsetHSL(0, 0, -0.04));
                    put(rounds, x - 0.5 * s, y + 2.25 * s, z - 0.4 * s, 0.85 * s, 0.75 * s, 0.85 * s, ry + 2, t2.clone().offsetHSL(0.02, 0, 0.05));
                }
                if (height(x, z) < 2.9) addCircle(x, z, 0.5 * s);
            }
            scene.add(trunks, pineLo, pineHi, rounds, pineTop); foreach (var dm in deads) scene.add(dm);

            // ---------- Rocks ----------
            var rocks = new THREE.InstancedMesh(new THREE.DodecahedronGeometry(1, 0), std("#ffffff"), 260);
            rocks.castShadow = true; rocks.receiveShadow = true; rocks.count = 0;
            for (int i = 0; i < 3000 && rocks.count < 260; i++)
            {
                double x = (rand() - 0.5) * 220, z = (rand() - 0.5) * 220;
                double h = height(x, z);
                if (h < 0 || pathDist(x, z) < 3 || Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 24) continue;
                if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r - 1) continue;
                if (rand() > (h > 3 ? 0.5 : 0.06)) continue;
                double s = 0.4 + rand() * (h > 3 ? 1.8 : 0.9);
                Q.setFromEuler(E.set(rand() * 3, rand() * 3, rand() * 3));
                M.compose(V.set(x, h, z), Q, S.set(s * (1 + rand() * 0.5), s * 0.8, s));
                rocks.setMatrixAt(rocks.count, M);
                double rk = rand(); // dark, wet rock in the grim look
                rocks.setColorAt(rocks.count, GRIM ? new THREE.Color().setHSL(0.6, 0.08, 0.07 + rk * 0.07) : new THREE.Color().setHSL(0.08, 0.06, 0.42 + rk * 0.15));
                rocks.count++;
                if (h < 2.9 && s > 0.5) addCircle(x, z, s * 0.9);
            }
            scene.add(rocks);

            // ---------- Grass tufts & flowers ----------
            var tuftGeo = new THREE.ConeGeometry(0.06, 0.62, 3).translate(0, 0.31, 0);
            {
                var tp = tuftGeo.attributes.position;
                var tc = new double[tp.count * 3];
                for (int i = 0; i < tp.count; i++) { double k = 0.45 + 0.75 * Math.min(1, tp.getY(i) / 0.7); tc[i * 3] = k; tc[i * 3 + 1] = k; tc[i * 3 + 2] = k * 0.9; }
                tuftGeo.setAttribute("color", new THREE.BufferAttribute(tc, 3));
            }
            int TUFTS = (int)Math.round((window.matchMedia("(pointer: coarse)").matches ? 9000 : 16000) * pick(0.6, 1));
            var tufts = new THREE.InstancedMesh(tuftGeo, windy(std("#ffffff", new THREE.MaterialParameters { roughness = 1, vertexColors = true }), 0.25), TUFTS);
            tufts.count = 0;
            var flowers = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(0.12, 0), std("#ffffff"), 900);
            flowers.count = 0;
            var flowerCols = pick(new[] { "#b9b19b", "#8f8a78", "#c7bfa8", "#7f7a5c", "#a49a7c" }, new[] { "#f4d03f", "#ec7063", "#f5f5f5", "#af7ac5", "#5dade2" }).Select((x) => new THREE.Color(x)).ToList();
            for (int i = 0; i < 90000 && tufts.count < TUFTS; i++)
            {
                double x = (rand() - 0.5) * 210, z = (rand() - 0.5) * 210;
                double h = height(x, z);
                if (h < WATER_Y + 0.4 || h > 2.6 || pathDist(x, z) < 1.8) continue;
                if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) continue;
                double vd = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
                if (GRIM)
                {
                    // sparse and weedy: dry stalks in patches (most pale as straw, some dead and dark), a few bone-pale weeds in the village
                    if (fbm(x * 0.11 + 7, z * 0.11 + 3) < 0.43) continue;
                    if (vd < 20 && flowers.count < 900 && lr() < 0.07) { put(flowers, x, h + 0.07, z, 0.7, 0.6, 0.7, 0, flowerCols[(int)Math.floor(lr() * 5)]); continue; }
                    for (int k = 0; k < 3; k++)
                    {
                        double s = 0.6 + lr() * 1.0; bool pale = lr() < 0.7;
                        put(tufts, x + (lr() - 0.5) * 0.8, h, z + (lr() - 0.5) * 0.8, s, s * (0.8 + lr() * 0.8), s, lr() * 6,
                            new THREE.Color().setHSL(0.1 + lr() * 0.06, 0.18 + lr() * 0.12, pale ? 0.22 + lr() * 0.14 : 0.07 + lr() * 0.05));
                    }
                    continue;
                }
                if (vd < 20 && flowers.count < 900 && rand() < 0.3)
                {
                    put(flowers, x, h + 0.12, z, 1, 1, 1, 0, flowerCols[(int)Math.floor(rand() * 5)]);
                    continue;
                }
                for (int k = 0; k < 4; k++)
                {
                    double s = 0.6 + rand() * 0.9;
                    put(tufts, x + (rand() - 0.5) * 0.7, h, z + (rand() - 0.5) * 0.7, s, s * (0.8 + rand() * 0.6), s, rand() * 6,
                        new THREE.Color().setHSL(0.22 + rand() * 0.07, 0.45, 0.22 + rand() * 0.14));
                }
            }
            scene.add(tufts, flowers);

            // ---------- Bridge ----------
            THREE.MeshStandardMaterial wood = std(pick("#4f4236", "#8b5e34")), darkWood = std(pick("#2b221b", "#5e3d20"));
            mesh(new THREE.BoxGeometry(BRIDGE.x1 - BRIDGE.x0 + 0.4, 0.3, BRIDGE.z1 - BRIDGE.z0), wood, 0, BRIDGE.y - 0.15, (BRIDGE.z0 + BRIDGE.z1) / 2, scene);
            for (double z = BRIDGE.z0 + 0.5; z < BRIDGE.z1; z += 2.4)
            {
                foreach (var x in new[] { BRIDGE.x0 - 0.1, BRIDGE.x1 + 0.1 })
                {
                    mesh(new THREE.BoxGeometry(0.2, 1.2, 0.2), darkWood, x, BRIDGE.y + 0.4, z, scene);
                    mesh(new THREE.BoxGeometry(0.2, 3, 0.2), darkWood, x, BRIDGE.y - 1.5, z, scene);
                }
            }
            foreach (var x in new[] { BRIDGE.x0 - 0.1, BRIDGE.x1 + 0.1 }) mesh(new THREE.BoxGeometry(0.12, 0.12, BRIDGE.z1 - BRIDGE.z0), wood, x, BRIDGE.y + 0.95, (BRIDGE.z0 + BRIDGE.z1) / 2, scene);

            // ---------- Village ----------
            var windowMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = pick("#ffc878", "#ffd27a"), emissive = pick("#ff9a3a", "#ffb347"), emissiveIntensity = 0.1, flatShading = true });
            var lampMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = pick("#ffd9a0", "#fff1c1"), emissive = pick("#ff9c3c", "#ffcc66"), emissiveIntensity = 0.2 });
            /** Gathers shapes per material and bakes each material's pieces into one mesh, so a detailed building costs only a few draw calls. */
            Batch batch() { return new Batch(); }
            // Weathered materials shared by everything in the grim village
            var G = new
            {
                stone = std("#45433f"), stoneDark = std("#34322f"), beam = std("#241c16"), plank = std("#4a3b2e"), plankDark = std("#33281f"),
                soot = std("#1e1c1b"), iron = std("#2b2a2b", new THREE.MaterialParameters { metalness = 0.45, roughness = 0.6 }), rust = std("#5b3523", new THREE.MaterialParameters { metalness = 0.3, roughness = 0.8 }),
                slate = std("#33363c"), canvas = std("#7b715e"), oxblood = std("#5b211c"),
            };
            /** A triangular gable block: the triangle faces front and back (z), w wide, h tall, d deep. */
            THREE.BufferGeometry gableGeo(double w, double h, double d)
            {
                double x = w / 2, z = d / 2;
                var p = new double[] { -x, 0, z, x, 0, z, 0, h, z, x, 0, -z, -x, 0, -z, 0, h, -z,
                    x, 0, z, x, 0, -z, 0, h, -z, x, 0, z, 0, h, -z, 0, h, z, -x, 0, -z, -x, 0, z, 0, h, z, -x, 0, -z, 0, h, z, 0, h, -z };
                var g = new THREE.BufferGeometry();
                g.setAttribute("position", new THREE.Float32BufferAttribute(p, 3));
                g.computeVertexNormals();
                return g;
            }
            /** Grim look: a crooked timber-framed hovel with a steep slate roof. The only warm colour is the light in its windows. */
            void grimHouse(double x, double z, bool faceSouth, string wall, string roof, bool boarded = false)
            {
                var g = new THREE.Group();
                g.position.set(x, 0.2, z);
                g.rotation.y = faceSouth ? 0 : Math.PI;
                var b = batch(); THREE.MeshStandardMaterial wallM = std(wall), roofM = std(roof); const double F = 2.04; // F: just proud of the front wall
                b.box(5.5, 0.8, 4.5, G.stone, 0, 0.4, 0);
                b.box(5, 2.9, 4, wallM, 0, 2.2, 0);
                b.add(gableGeo(5, 3.2, 4), wallM, 0, 3.65, 0);
                // timber frame: corner posts, plates, door posts, braces, and the gable's king post and collar
                foreach (var sx in new double[] { -1, 1 }) foreach (var sz in new double[] { -1, 1 }) b.box(0.32, 2.9, 0.32, G.beam, sx * 2.44, 2.2, sz * 1.94);
                foreach (var sz in new double[] { -1, 1 }) { b.box(5.2, 0.26, 0.12, G.beam, 0, 3.6, sz * F); b.box(5.2, 0.2, 0.12, G.beam, 0, 0.88, sz * F); b.box(0.2, 2.4, 0.1, G.beam, 0, 5.2, sz * F); b.box(2.5, 0.2, 0.1, G.beam, 0, 5.15, sz * F); }
                foreach (var sx in new double[] { -1, 1 })
                {
                    b.box(0.12, 0.24, 4.1, G.beam, sx * 2.54, 3.6, 0); b.box(0.12, 0.2, 4.1, G.beam, sx * 2.54, 2.15, 0);
                    b.box(0.2, 2.7, 0.12, G.beam, sx * 0.78, 2.25, F);
                    b.box(0.16, 1.7, 0.1, G.beam, sx * 1.75, 1.5, F, 0, 0, sx * 0.72);
                    b.box(0.16, 1.7, 0.1, G.beam, sx * 0.95, 4.4, F, 0, 0, sx * 0.826);
                    // the steep roof: two thick slate slabs that overhang the walls, and a darker lower course
                    b.box(4.95, 0.22, 4.9, roofM, sx * 1.5, 5.02, 0, 0, 0, sx * -0.907);
                    b.box(1.3, 0.1, 5.0, G.soot, sx * 2.72, 3.6, 0, 0, 0, sx * -0.907);
                }
                b.box(0.3, 0.3, 5.1, G.beam, 0, 6.98, 0);
                // chimney, a little crooked, with a sooty cap
                b.box(0.75, 2.7, 0.75, G.stoneDark, 1.35, 5.7, -0.7, 0, 0.3, 0.04);
                b.box(0.9, 0.22, 0.9, G.soot, 1.4, 7.1, -0.7, 0, 0.3, 0.04);
                // door with iron bands, under a heavy lintel
                b.box(1.15, 2.0, 0.14, G.plankDark, 0, 1.8, 2.0);
                b.box(1.6, 0.26, 0.16, G.beam, 0, 2.93, F);
                foreach (var y in new[] { 1.3, 2.25 }) b.box(1.15, 0.09, 0.17, G.iron, 0, y, 2.0);
                b.box(0.12, 0.12, 0.2, G.rust, 0.38, 1.75, 2.02);
                // windows: lit panes behind leaded bars, a sill, and one shutter hanging loose
                var pane = boarded ? G.soot : windowMat;
                foreach (var sx in new double[] { -1, 1 })
                {
                    b.box(0.85, 0.8, 0.1, pane, sx * 1.62, 2.4, 2.0);
                    b.box(0.07, 0.8, 0.14, G.beam, sx * 1.62, 2.4, 2.0); b.box(0.85, 0.07, 0.14, G.beam, sx * 1.62, 2.4, 2.0);
                    b.box(1.1, 0.12, 0.2, G.beam, sx * 1.62, 1.95, F);
                    b.box(0.28, 0.86, 0.07, G.plank, sx * 1.03, 2.37, F, 0, 0, sx * 0.07);
                    if (boarded) { b.box(1.2, 0.16, 0.08, G.plank, sx * 1.62, 2.55, F + 0.04, 0, 0, 0.2); b.box(1.2, 0.16, 0.08, G.plank, sx * 1.62, 2.25, F + 0.04, 0, 0, -0.14); }
                    b.box(0.1, 0.7, 0.8, pane, sx * 2.5, 2.4, 0.2);
                    b.box(0.14, 0.7, 0.07, G.beam, sx * 2.5, 2.4, 0.2); b.box(0.14, 0.07, 0.8, G.beam, sx * 2.5, 2.4, 0.2);
                }
                if (!boarded) b.box(0.5, 0.55, 0.1, windowMat, 0, 4.25, 2.0);
                b.box(0.07, 0.55, 0.14, G.beam, 0, 4.25, 2.0);
                b.build(g);
                scene.add(g);
                addBox(x, z, 5.4, 4.4);
            }
            void house(double x, double z, bool faceSouth, string wall, string roof)
            {
                var g = new THREE.Group();
                g.position.set(x, 0.2, z);
                g.rotation.y = faceSouth ? 0 : Math.PI;
                mesh(new THREE.BoxGeometry(5.4, 0.5, 4.4), std("#8d8a83"), 0, 0.25, 0, g);
                mesh(new THREE.BoxGeometry(5, 3, 4), std(wall), 0, 2, 0, g);
                foreach (var bx in new[] { -2.45, 2.45 }) foreach (var bz in new[] { -1.95, 1.95 }) mesh(new THREE.BoxGeometry(0.3, 3, 0.3), std("#6b4a2b"), bx, 2, bz, g);
                var r = mesh(new THREE.ConeGeometry(4.2, 2.4, 4), std(roof), 0, 4.7, 0, g);
                r.rotation.y = Math.PI / 4;
                r.scale.set(1, 1, 0.8);
                mesh(new THREE.BoxGeometry(0.6, 1.6, 0.6), std("#7a6e66"), 1.4, 5.2, -0.6, g);
                mesh(new THREE.BoxGeometry(1.1, 1.9, 0.12), std("#5e3d20"), 0, 1.45, 2.02, g);
                foreach (var wx in new[] { -1.6, 1.6 })
                {
                    mesh(new THREE.BoxGeometry(0.9, 0.8, 0.1), windowMat, wx, 2.3, 2.02, g);
                    mesh(new THREE.BoxGeometry(1.1, 0.12, 0.16), std("#5e3d20"), wx, 1.85, 2.05, g);
                }
                mesh(new THREE.BoxGeometry(0.1, 0.8, 0.9), windowMat, 2.52, 2.3, 0, g);
                mesh(new THREE.BoxGeometry(0.1, 0.8, 0.9), windowMat, -2.52, 2.3, 0, g);
                scene.add(g);
                addBox(x, z, 5.4, 4.4);
            }
            if (GRIM)
            {
                grimHouse(-12, 66, true, "#7a6f5e", "#33363c");
                grimHouse(12, 66, true, "#6c6456", "#2f2e30");
                grimHouse(-12, 90, false, "#746754", "#3a3431");
                grimHouse(12, 90, false, "#665f54", "#30353a");
            }
            else
            {
                house(-12, 66, true, "#e8d6ae", "#b0413e");
                house(12, 66, true, "#dcc9a0", "#3e6fb0");
                house(-12, 90, false, "#e2d2b0", "#4f8a3e");
                house(12, 90, false, "#e8d6ae", "#8e44ad");
            }

            // Well
            var well = new THREE.Group();
            well.position.set(VILLAGE.x, 0.2, VILLAGE.z);
            mesh(new THREE.CylinderGeometry(1.3, 1.4, 0.9, 10, 1, true), std(pick("#45433f", "#8d8a83"), new THREE.MaterialParameters { side = THREE.DoubleSide }), 0, 0.45, 0, well);
            mesh(new THREE.CircleGeometry(1.2, 10).rotateX(-Math.PI / 2), std(pick("#0f1a20", "#2f6fb0"), GRIM ? new THREE.MaterialParameters { roughness = 0.3 } : new THREE.MaterialParameters()), 0, 0.5, 0, well);
            foreach (var sx in new[] { -1.1, 1.1 }) mesh(new THREE.BoxGeometry(0.15, 2.2, 0.15), pick(G.beam, std("#6b4a2b")), sx, 1.5, 0, well);
            var wr = mesh(new THREE.ConeGeometry(1.8, 0.9, 4), pick(G.slate, std("#b0413e")), 0, 2.9, 0, well);
            wr.rotation.y = Math.PI / 4;
            if (GRIM)
            {
                // windlass, rope and bucket
                mesh(new THREE.CylinderGeometry(0.09, 0.09, 2.2, 6).rotateZ(Math.PI / 2), G.plank, 0, 2.2, 0, well);
                mesh(new THREE.BoxGeometry(0.04, 1.0, 0.04), G.canvas, 0.2, 1.7, 0, well);
                mesh(new THREE.CylinderGeometry(0.2, 0.16, 0.3, 7), G.plankDark, 0.2, 1.1, 0, well);
            }
            scene.add(well);
            addCircle(VILLAGE.x, VILLAGE.z, 1.5);

            // Lanterns
            var lamps = new (double, double)[] { (-6, 71), (6, 71), (-6, 85), (6, 85), (3, 60), (-3, 96) };
            foreach (var (lx, lz) in lamps)
            {
                mesh(new THREE.CylinderGeometry(0.08, 0.1, 2.6, 6), pick(G.iron, std("#3a2a1a")), lx, 1.5, lz, scene);
                mesh(new THREE.BoxGeometry(0.4, 0.45, 0.4), lampMat, lx, 2.95, lz, scene);
                if (GRIM)
                {
                    // an iron cage and cap around the flame, so it reads as a lantern and not a glowing cube
                    var cage = batch();
                    cage.add(new THREE.ConeGeometry(0.42, 0.34, 4).rotateY(Math.PI / 4), G.iron, lx, 3.36, lz);
                    cage.box(0.56, 0.07, 0.56, G.iron, lx, 2.7, lz);
                    foreach (var sx in new double[] { -1, 1 }) foreach (var sz in new double[] { -1, 1 }) cage.box(0.06, 0.5, 0.06, G.iron, lx + sx * 0.22, 2.95, lz + sz * 0.22);
                    cage.build(scene);
                }
                addCircle(lx, lz, 0.25);
            }

            // Shop stall
            var stall = new THREE.Group();
            stall.position.set(-6.5, 0.2, 82);
            if (GRIM)
            {
                // a patched canvas awning (dirty linen and faded oxblood, ragged at the front) over a rough plank counter
                var sb = batch();
                sb.box(3.4, 0.9, 1, G.plank, 0, 0.45, 0); sb.box(3.6, 0.12, 1.15, G.plankDark, 0, 0.96, 0);
                foreach (var sx in new[] { -1.6, 1.6 }) { sb.box(0.15, 2.7, 0.15, G.beam, sx, 1.35, 0.8); sb.box(0.12, 2.2, 0.12, G.beam, sx, 1.1, -0.45); }
                { var lens = new[] { 2.0, 1.75, 2.05, 1.6, 1.9 }; for (int i = 0; i < lens.Length; i++) { double len = lens[i]; sb.box(0.7, 0.09, len, i % 2 != 0 ? G.canvas : G.oxblood, -1.4 + i * 0.7, 2.5 + (i % 2) * 0.02, 0.15 + len / 2 - 0.55, 0.32, 0, 0); } }
                for (int i = 0; i < 4; i++) sb.add(new THREE.IcosahedronGeometry(0.15, 0), i % 2 != 0 ? G.rust : G.oxblood, -1 + i * 0.6, 1.14, 0.05);
                sb.box(0.5, 0.3, 0.4, G.canvas, 1.2, 1.17, -0.1, 0, 0.3, 0);
                sb.build(stall);
            }
            else
            {
                mesh(new THREE.BoxGeometry(3.4, 1, 1), std("#8b5e34"), 0, 0.5, 0, stall);
                foreach (var sx in new[] { -1.6, 1.6 }) mesh(new THREE.BoxGeometry(0.15, 2.6, 0.15), std("#5e3d20"), sx, 1.3, 0.8, stall);
                for (int i = 0; i < 5; i++) mesh(new THREE.BoxGeometry(0.7, 0.12, 2.0), std(i % 2 != 0 ? "#f5f5f5" : "#d64541"), -1.4 + i * 0.7, 2.65, 0.6, stall);
                for (int i = 0; i < 4; i++) mesh(new THREE.IcosahedronGeometry(0.16, 0), std("#e74c3c", new THREE.MaterialParameters { emissive = "#801010", emissiveIntensity = 0.4 }), -1 + i * 0.6, 1.15, 0, stall);
            }
            scene.add(stall);
            addBox(-6.5, 82, 3.6, 1.2);

            // Forge
            var forge = new THREE.Group();
            forge.position.set(7, 0.2, 83.5);
            mesh(new THREE.BoxGeometry(1.8, 1.4, 1.6), pick(G.stoneDark, std("#6e6a66")), 1.4, 0.7, 0, forge);
            mesh(new THREE.BoxGeometry(1.2, 0.3, 1.0), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#ff7a1a", emissive = "#ff5a00", emissiveIntensity = 1.2 }), 1.4, 1.45, 0, forge);
            mesh(new THREE.BoxGeometry(0.4, 0.5, 0.4), pick(G.plankDark, std("#3a3a3a")), -0.6, 0.25, 0, forge);
            mesh(new THREE.BoxGeometry(1.0, 0.3, 0.45), std(pick("#35353a", "#4a4a4f"), new THREE.MaterialParameters { metalness = 0.6, roughness = pick(0.55, 0.4) }), -0.6, 0.65, 0, forge);
            if (GRIM)
            { // a sooty stone flue behind the coals
                mesh(new THREE.BoxGeometry(1.8, 1.5, 0.5), G.stoneDark, 1.4, 2.0, -0.55, forge);
                mesh(new THREE.BoxGeometry(1.0, 1.3, 0.5), G.soot, 1.4, 3.3, -0.55, forge);
            }
            scene.add(forge);
            addBox(7.4, 83.5, 3.6, 1.8);

            // Banners that wave in the wind
            var bannerMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = pick("#5e1f1b", "#a3212a"), side = THREE.DoubleSide, flatShading = true, roughness = pick(0.95, 0.8) });
            // PORT: onBeforeCompile (the cloth wave in the vertex shader) → the Unity shader Embervale/LitBanner, same formula.
            bannerMat.shader = "Embervale/LitBanner";
            bannerMat.uniforms = new Dictionary<string, THREE.IUniform> { { "uTime", timeU } };
            var goldTrim = GRIM ? std("#7a6740", new THREE.MaterialParameters { metalness = 0.35, roughness = 0.7 }) : std("#e5b13a", new THREE.MaterialParameters { metalness = 0.6, roughness = 0.35 });
            var poleMat = std(pick("#2b221b", "#4a3220"));
            foreach (var (bx, bz, ry) in new (double, double, double)[] { (-5, 59, 0), (5, 59, 0), (-15, 78, Math.PI / 2), (15, 78, Math.PI / 2), (-5, 97, 0), (5, 97, 0) })
            {
                var g = new THREE.Group();
                g.position.set(bx, height(bx, bz), bz);
                g.rotation.y = ry;
                mesh(new THREE.CylinderGeometry(0.08, 0.1, 4.6, 6), poleMat, 0, 2.3, 0, g);
                mesh(new THREE.BoxGeometry(1.4, 0.08, 0.08), poleMat, 0, 4.3, 0, g);
                var cloth = mesh(new THREE.PlaneGeometry(1.2, 2.4, 4, 8), bannerMat, 0, 3.05, 0.02, g);
                cloth.castShadow = false;
                mesh(new THREE.BoxGeometry(0.5, 0.5, 0.04), goldTrim, 0, 3.4, 0.06, g).rotation.z = Math.PI / 4;
                mesh(new THREE.IcosahedronGeometry(0.12, 0), goldTrim, 0, 4.75, 0, g);
                scene.add(g);
                addCircle(bx, bz, 0.25);
            }
            // Barrels, crates and hay bales
            THREE.MeshStandardMaterial barrelMat = std(pick("#4a392a", "#7a5230")), ringMat = std(pick("#29292b", "#3a3a40"), new THREE.MaterialParameters { metalness = 0.6 }), crateMat = std(pick("#5b4935", "#a07a48")), hayMat = std(pick("#84754a", "#d8b85a"), new THREE.MaterialParameters { roughness = 1 });
            var props = new (string, double, double)[] {
                ("barrel", -9.5, 69.5), ("barrel", -8.7, 70.3), ("crate", -15, 70), ("crate", -15, 71.2), ("hay", 15.5, 70.5),
                ("barrel", 9.6, 86.5), ("crate", 15.2, 87), ("hay", -15.5, 86.5), ("barrel", -4.6, 83.6), ("crate", -8.8, 83.4),
                ("barrel", 10.2, 82.2), ("hay", 3, 99),
            };
            foreach (var (kind, px, pz) in props)
            {
                double y = height(px, pz);
                if (kind == "barrel")
                {
                    mesh(new THREE.CylinderGeometry(0.42, 0.42, 1.0, 10), barrelMat, px, y + 0.5, pz, scene);
                    foreach (var ry in new[] { 0.18, 0.82 }) mesh(new THREE.CylinderGeometry(0.44, 0.44, 0.07, 10), ringMat, px, y + ry, pz, scene);
                    addCircle(px, pz, 0.45);
                }
                else if (kind == "crate")
                {
                    var c_ = mesh(new THREE.BoxGeometry(0.95, 0.95, 0.95), crateMat, px, y + 0.47, pz, scene); // PORT: `c` in the web code (the name is taken by the terrain colour above)
                    c_.rotation.y = px * 0.7;
                    addCircle(px, pz, 0.6);
                }
                else
                {
                    var h = mesh(new THREE.CylinderGeometry(0.6, 0.6, 1.3, 10), hayMat, px, y + 0.6, pz, scene);
                    h.rotation.z = Math.PI / 2;
                    addCircle(px, pz, 0.75);
                }
            }
            // Fences around the edge of the village (with gaps for the roads)
            var fenceMat = std(pick("#43392f", "#8b6a44"));
            var fb = batch(); // grim look: the whole fence is one mesh, and it is falling apart
            for (double a = 0; a < Math.PI * 2; a += 0.14)
            {
                bool gapN = Math.abs(a - Math.PI * 1.5) < 0.25, gapS = Math.abs(a - Math.PI * 0.5) < 0.25;
                if (gapN || gapS) continue;
                const double r = 23;
                double fx = VILLAGE.x + Math.cos(a) * r, fz = VILLAGE.z + Math.sin(a) * r;
                double fy = height(fx, fz);
                if (fy < 0) continue;
                if (GRIM)
                {
                    double d1 = lr(), d2 = lr(), d3 = lr();
                    if (d1 < 0.1) continue; // a stretch has rotted away
                    fb.box(0.16, 1.2 - d2 * 0.25, 0.16, fenceMat, fx, fy + 0.5, fz, (d2 - 0.5) * 0.3, -a, (d3 - 0.5) * 0.3);
                    if (d1 > 0.22) fb.box(0.08, 0.1, r * 0.145, fenceMat, fx, fy + 0.8, fz, (d3 - 0.5) * 0.12, -a, 0);
                    if (d1 < 0.85) fb.box(0.08, 0.1, r * 0.145, fenceMat, fx, fy + 0.45, fz, (d2 - 0.5) * 0.1, -a, 0);
                    else fb.box(0.08, 0.1, r * 0.13, fenceMat, fx, fy + 0.2, fz, 0.32, -a, 0); // a rail hanging by one end
                    continue;
                }
                mesh(new THREE.BoxGeometry(0.14, 1.1, 0.14), fenceMat, fx, fy + 0.55, fz, scene);
                var rail = mesh(new THREE.BoxGeometry(0.08, 0.1, r * 0.145), fenceMat, fx, fy + 0.8, fz, scene);
                rail.rotation.y = -a;
                var rail2 = mesh(new THREE.BoxGeometry(0.08, 0.1, r * 0.145), fenceMat, fx, fy + 0.45, fz, scene);
                rail2.rotation.y = -a;
            }
            if (GRIM) fb.build(scene);

            // Signpost north of the village
            var sign = new THREE.Group();
            sign.position.set(2.5, height(2.5, 58), 58);
            mesh(new THREE.BoxGeometry(0.15, 2, 0.15), std(pick("#2b221b", "#5e3d20")), 0, 1, 0, sign);
            mesh(new THREE.BoxGeometry(1.4, 0.4, 0.08), std(pick("#4f4033", "#a0703c")), 0.4, 1.7, 0, sign);
            scene.add(sign);

            // ---------- Arena standing stones ----------
            var runeMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = pick("#3a3a40", "#5a5a66"), emissive = pick("#ff5a14", "#ff7a1a"), emissiveIntensity = pick(0.9, 0.4), flatShading = true });
            var pillarMat = std(pick("#3d3c42", "#6e6a70"));
            for (int i = 0; i < 12; i++)
            {
                double a = (i / 12.0) * Math.PI * 2;
                if (Math.abs(Math.sin(a)) < 0.01 && Math.cos(a) < 0) continue;
                if (Math.abs(a - Math.PI / 2) < 0.4) continue; // entrance (south side)
                double x = ARENA.x + Math.cos(a) * (ARENA.r - 1.5), z = ARENA.z + Math.sin(a) * (ARENA.r - 1.5);
                var p = mesh(new THREE.BoxGeometry(1.2, 4 + (i % 3), 1), pillarMat, x, 0.4 + 2, z, scene);
                p.rotation.y = -a;
                mesh(new THREE.BoxGeometry(0.3, 0.8, 0.05), runeMat, x - Math.cos(a) * 0.52, 2.8, z - Math.sin(a) * 0.52, scene).rotation.y = -a + Math.PI / 2;
                addCircle(x, z, 0.8);
            }
            var ring = new THREE.Mesh(new THREE.RingGeometry(ARENA.r - 6, ARENA.r - 5.6, 48).rotateX(-Math.PI / 2), runeMat);
            ring.position.set(ARENA.x, 0.43, ARENA.z);
            scene.add(ring);

            // ---------- Clouds ----------
            var clouds = new THREE.Group();
            var cloudMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#ffffff", flatShading = true, transparent = true, opacity = pick(0.8, 0.9) });
            var cloudDay = new THREE.Color(pick("#565b63", "#ffffff")); // grim look: a low, heavy overcast
            for (int i = 0; i < 18; i++)
            {
                var cg = new THREE.Group();
                for (int k = 0; k < 4; k++)
                {
                    double s = 2 + rand() * 3;
                    var m = new THREE.Mesh(new THREE.IcosahedronGeometry(s, 0), cloudMat);
                    m.position.set(k * 3 - 4, rand() * 1.5, rand() * 3);
                    m.scale.y = pick(0.3, 0.55);
                    if (GRIM) m.scale.x = m.scale.z = 1.7;
                    cg.add(m);
                }
                cg.position.set((rand() - 0.5) * 260, 38 + rand() * 12, (rand() - 0.5) * 260);
                clouds.add(cg);
            }
            scene.add(clouds);

            // ---------- Stars ----------
            var starGeo = new THREE.BufferGeometry();
            var sp = new List<double>();
            for (int i = 0; i < 700; i++)
            {
                double t_ = rand() * Math.PI * 2, u = rand() * 0.9 + 0.1; // PORT: `t` in the web code (the name is taken by the terrain colour above)
                const double r = 400;
                sp.Add(Math.cos(t_) * Math.sqrt(1 - u * u) * r); sp.Add(u * r); sp.Add(Math.sin(t_) * Math.sqrt(1 - u * u) * r);
            }
            starGeo.setAttribute("position", new THREE.Float32BufferAttribute(sp, 3));
            var starMat = new THREE.PointsMaterial(new THREE.MaterialParameters { color = "#ffffff", size = 1.6, sizeAttenuation = false, transparent = true, opacity = 0, fog = false });
            var stars = new THREE.Points(starGeo, starMat);
            scene.add(stars);

            // ---------- Minimap picture ----------
            var minimap = new HTMLCanvasElement(120, 120);
            var mctx = minimap.getContext("2d");
            var img = mctx.createImageData(120, 120);
            for (int j = 0; j < 120; j++) for (int i = 0; i < 120; i++)
            {
                double x = (i / 120.0 - 0.5) * SIZE, z = (j / 120.0 - 0.5) * SIZE;
                double h = height(x, z);
                byte[] col;
                if (GRIM)
                {
                    // an old parchment map: ink-dark water, bone paths, dull moss ground
                    if (h < WATER_Y) col = new byte[] { 38, 58, 70 };
                    else if (h > 3) col = h > 13 ? new byte[] { 150, 152, 156 } : new byte[] { 74, 71, 68 };
                    else if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) col = new byte[] { 112, 106, 98 };
                    else if (pathDist(x, z) < 2) col = new byte[] { 176, 158, 124 };
                    else if (fbm(x * 0.03 + 50, z * 0.03) > 0.55) col = new byte[] { 62, 66, 50 };
                    else col = new byte[] { 98, 94, 66 };
                }
                else if (h < WATER_Y) col = new byte[] { 60, 130, 210 };
                else if (h > 3) col = h > 13 ? new byte[] { 235, 235, 240 } : new byte[] { 120, 112, 104 };
                else if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) col = new byte[] { 150, 145, 135 };
                else if (pathDist(x, z) < 2) col = new byte[] { 190, 150, 100 };
                else if (fbm(x * 0.03 + 50, z * 0.03) > 0.55) col = new byte[] { 50, 110, 50 };
                else col = new byte[] { 90, 160, 70 };
                int o = (j * 120 + i) * 4;
                img.data[o] = col[0]; img.data[o + 1] = col[1]; img.data[o + 2] = col[2]; img.data[o + 3] = 255;
            }
            mctx.putImageData(img, 0, 0);

            return new World_
            {
                minimap = minimap,
                update = (double time) =>
                {
                    timeU.value = time;
                    for (int i = 0; i < clouds.children.Count; i++)
                    {
                        var cg = clouds.children[i];
                        cg.position.x += 0.02 * (1 + (i % 3) * 0.3);
                        if (cg.position.x > 140) cg.position.x = -140;
                    }
                    waterMat.opacity = waterOpacity + Math.sin(time * 0.8) * 0.03;
                },
                /** Where the hero and camera are, so trees in between turn see-through. */
                setSeeThrough = (THREE.Vector3 hero, THREE.Vector3 cam) =>
                {
                    seeP.value.copy(hero);
                    seeC.value.copy(cam);
                },
                setNight = (double n) =>
                {
                    // grim look: windows and lanterns burn all day in the gloom (the only warm colour in the village)
                    windowMat.emissiveIntensity = pick(0.75, 0.1) + n * pick(1.5, 1.6);
                    lampMat.emissiveIntensity = pick(1.1, 0.2) + n * pick(2.2, 2.5);
                    starMat.opacity = n * pick(0.4, 1);
                    cloudMat.color.copy(cloudDay).multiplyScalar(1 - n * pick(0.75, 0.65));
                },
            };
        }
    }
}
