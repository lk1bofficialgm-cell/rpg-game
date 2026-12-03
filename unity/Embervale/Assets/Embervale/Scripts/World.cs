using System.Collections.Generic;
using UnityEngine;

namespace Embervale
{
    /// <summary>
    /// The valley, built from code: a 512 m terrain with painted layers and grass, dead oaks and pines, rocks,
    /// ruins, a camp, two shrines, a pond, and the Warden's arena walled by cliffs behind a fog gate.
    /// </summary>
    public class World : MonoBehaviour
    {
        public const float Size = 512f, Height = 90f;
        const int Res = 513;

        public Terrain terrain;
        public Vector3 shrineA, shrineB, gatePos, arenaCenter, chestPos, pondCenter;
        public float gateYaw;
        public FogGate gate;
        public GameObject chest;
        public readonly List<(EnemyKind kind, Vector3 pos, float yaw)> spawns = new List<(EnemyKind, Vector3, float)>();
        public readonly List<(string name, Vector3 pos, float radius)> areas = new List<(string, Vector3, float)>();

        static readonly Vector2[] Path =
        {
            new Vector2(256, 70), new Vector2(248, 110), new Vector2(262, 150), new Vector2(256, 190), new Vector2(256, 222),
            new Vector2(238, 255), new Vector2(210, 280), new Vector2(192, 300), new Vector2(205, 330), new Vector2(232, 352),
            new Vector2(248, 368), new Vector2(256, 398), new Vector2(256, 432)
        };

        struct Flat { public Vector2 c; public float r, fall; public float h; }
        readonly List<Flat> flats = new List<Flat>();
        static readonly Vector2 Arena = new Vector2(256, 432);
        const float ArenaR = 28f, GateDist = ArenaR + 9f;
        System.Random rng = new System.Random(7);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        Transform propsRoot, natureRoot;
        readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();

        public static World Build()
        {
            var w = new GameObject("World").AddComponent<World>();
            w.Make();
            return w;
        }

        public float GroundY(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;
        public Vector3 OnGround(float x, float z) { var p = new Vector3(x, 0f, z); p.y = GroundY(p); return p; }

        // ------------------------------------------------------------------ shape of the land
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static float Fbm(float x, float z, int oct, float freq)
        {
            float s = 0f, amp = 1f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                s += (Mathf.PerlinNoise(x * freq + 31.7f * i, z * freq + 17.3f * i) - 0.5f) * amp;
                norm += amp; amp *= 0.5f; freq *= 2.03f;
            }
            return s / norm * 2f; // about -1..1
        }

        static float PathDist(float x, float z, out float along)
        {
            float best = float.MaxValue; along = 0f; float acc = 0f;
            var p = new Vector2(x, z);
            for (int i = 0; i < Path.Length - 1; i++)
            {
                Vector2 a = Path[i], b = Path[i + 1], ab = b - a;
                float len = ab.magnitude;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / (len * len));
                float d = (a + ab * t - p).magnitude;
                if (d < best) { best = d; along = acc + t * len; }
                acc += len;
            }
            return best;
        }

        /// <summary>raw land height in metres (no flattening)</summary>
        float RawHeight(float x, float z)
        {
            float ex = (x - 256f) / 150f, ez = (z - 250f) / 240f;
            float r = Mathf.Sqrt(ex * ex + ez * ez);
            float h = 6f + Fbm(x, z, 4, 0.012f) * 3.2f + Fbm(x, z, 3, 0.05f) * 0.6f;
            float m = Smooth(0.78f, 1.18f, r);
            h += m * (38f + Fbm(x + 400f, z, 5, 0.008f) * 22f + Mathf.Abs(Fbm(x, z + 300f, 4, 0.03f)) * 14f);
            // arena cliffs, with a gap to the south for the gate
            Vector2 d = new Vector2(x, z) - Arena;
            float dr = d.magnitude;
            float ang = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 180f));
            float gap = 1f - Smooth(6f, 10f, ang);
            float wall = Smooth(ArenaR + 1.5f, ArenaR + 7f, dr) * (1f - Smooth(ArenaR + 12f, ArenaR + 26f, dr));  // a ring of cliffs
            h += wall * (1f - gap) * (26f + Fbm(x, z, 3, 0.09f) * 6f);
            return h;
        }

        float LandHeight(float x, float z)
        {
            float h = RawHeight(x, z);
            // the path: settle it into a gentle groove
            float pd = PathDist(x, z, out _);
            float k = (1f - Smooth(3f, 9f, pd)) * Smooth(ArenaR + 24f, ArenaR + 30f, Vector2.Distance(new Vector2(x, z), Arena)); // not through the cliffs
            if (k > 0f) h = Mathf.Lerp(h, Mathf.Min(h, 6f + Fbm(x, z, 2, 0.012f) * 2.6f) - 0.25f, k * 0.8f);
            foreach (var f in flats)
            {
                float dd = Vector2.Distance(new Vector2(x, z), f.c);
                float w = 1f - Smooth(f.r, f.r + f.fall, dd);
                if (w > 0f) h = Mathf.Lerp(h, f.h, w);
            }
            // pond bowl
            float pdist = Vector2.Distance(new Vector2(x, z), new Vector2(pondCenter.x, pondCenter.z));
            h -= (1f - Smooth(4f, 14f, pdist)) * 2.6f;
            return h;
        }

        void AddFlat(Vector2 c, float r, float fall) => flats.Add(new Flat { c = c, r = r, fall = fall, h = RawHeight(c.x, c.y) });

        // ------------------------------------------------------------------ build
        void Make()
        {
            pondCenter = new Vector3(300f, 0f, 110f);
            AddFlat(new Vector2(256, 70), 11f, 10f);
            AddFlat(new Vector2(256, 222), 20f, 12f);
            AddFlat(new Vector2(192, 300), 15f, 10f);
            AddFlat(new Vector2(248, 368), 9f, 8f);
            flats.Add(new Flat { c = Arena, r = ArenaR, fall = 2f, h = 7f });
            AddFlat(new Vector2(256, Arena.y - GateDist), 2.5f, 3f);

            propsRoot = new GameObject("Props").transform; propsRoot.SetParent(transform, false);
            natureRoot = new GameObject("Nature").transform; natureRoot.SetParent(transform, false);

            BuildTerrain();

            shrineA = OnGround(256f, 70f);
            shrineB = OnGround(248f, 368f);
            arenaCenter = OnGround(Arena.x, Arena.y);
            gatePos = OnGround(256f, Arena.y - GateDist);
            gateYaw = 0f;
            chestPos = OnGround(322f, 118f);

            areas.Add(("Ember Shrine", shrineA, 22f));
            areas.Add(("The Hollow Ruins", OnGround(256, 222), 34f));
            areas.Add(("Cinder Camp", OnGround(192, 300), 28f));
            areas.Add(("Warden's Rest", shrineB, 18f));
            areas.Add(("The Ashen Hollow", arenaCenter, 26f));

            PlaceShrine(shrineA, 180f);
            PlaceShrine(shrineB, 200f);
            PlaceRuins(OnGround(256, 222));
            PlaceCamp(OnGround(192, 300));
            PlaceArena();
            PlacePathDressing();
            PlacePond();
            PlaceTrees();
            PlaceRocks();
            PlaceEnemies();
        }

        void BuildTerrain()
        {
            var td = new TerrainData();
            td.heightmapResolution = Res;
            td.size = new Vector3(Size, Height, Size);
            var hs = new float[Res, Res];
            for (int iz = 0; iz < Res; iz++)
                for (int ix = 0; ix < Res; ix++)
                {
                    float x = ix / (float)(Res - 1) * Size, z = iz / (float)(Res - 1) * Size;
                    hs[iz, ix] = Mathf.Clamp01(LandHeight(x, z) / Height);
                }
            td.SetHeights(0, 0, hs);

            // layers: grass, dirt, rock, ash
            TerrainLayer L(string tex, float tile, float smooth)
            {
                var l = new TerrainLayer();
                l.diffuseTexture = Gfx.Tex(tex);
                l.normalMapTexture = Gfx.Tex(tex + "_n");
                l.normalScale = 1f;
                l.tileSize = new Vector2(tile, tile);
                l.smoothness = smooth; l.metallic = 0f;
                return l;
            }
            td.terrainLayers = new[] { L("grass", 9f, 0.05f), L("dirt", 7f, 0.08f), L("rock", 14f, 0.15f), L("ash", 8f, 0.05f) };

            const int A = 512;
            td.alphamapResolution = A;
            var al = new float[A, A, 4];
            for (int iz = 0; iz < A; iz++)
                for (int ix = 0; ix < A; ix++)
                {
                    float x = (ix + 0.5f) / A * Size, z = (iz + 0.5f) / A * Size;
                    float steep = td.GetSteepness((ix + 0.5f) / A, (iz + 0.5f) / A);
                    float rock = Smooth(26f, 40f, steep);
                    float pd = PathDist(x, z, out _);
                    float n = Fbm(x, z, 3, 0.04f);
                    float dirt = Mathf.Clamp01(1f - Smooth(1.6f + n * 0.8f, 4.2f + n * 1.2f, pd));
                    dirt = Mathf.Max(dirt, Smooth(0.25f, 0.6f, Fbm(x + 50f, z, 3, 0.02f)) * 0.7f);
                    float ash = 0f;
                    float da = Vector2.Distance(new Vector2(x, z), Arena);
                    ash = Mathf.Max(ash, 1f - Smooth(ArenaR - 4f, ArenaR + 16f, da));
                    ash = Mathf.Max(ash, (1f - Smooth(4f, 14f, Vector2.Distance(new Vector2(x, z), new Vector2(192, 300)))) * 0.85f);
                    ash = Mathf.Max(ash, (1f - Smooth(3f, 9f, Vector2.Distance(new Vector2(x, z), new Vector2(256, 70)))) * 0.7f);
                    ash = Mathf.Max(ash, (1f - Smooth(3f, 8f, Vector2.Distance(new Vector2(x, z), new Vector2(248, 368)))) * 0.7f);
                    float ex = (x - 256f) / 150f, ez = (z - 250f) / 240f;
                    rock = Mathf.Max(rock, Smooth(0.86f, 1.0f, Mathf.Sqrt(ex * ex + ez * ez) + n * 0.05f));
                    float grass = 1f;
                    // stack: grass under dirt under ash under rock
                    float[] w = new float[4];
                    w[0] = grass * (1f - dirt) * (1f - ash) * (1f - rock);
                    w[1] = dirt * (1f - ash) * (1f - rock);
                    w[3] = ash * (1f - rock);
                    w[2] = rock;
                    float s = w[0] + w[1] + w[2] + w[3];
                    for (int k = 0; k < 4; k++) al[iz, ix, k] = w[k] / s;
                }
            td.SetAlphamaps(0, 0, al);

            // grass blades where the ground is grass
            var grassTex = Gfx.Tex("grass_blades");
            if (grassTex != null)
            {
                var proto = new DetailPrototype
                {
                    prototypeTexture = grassTex,
                    renderMode = DetailRenderMode.Grass,
                    usePrototypeMesh = false,
                    minWidth = 0.5f, maxWidth = 0.9f, minHeight = 0.35f, maxHeight = 0.75f,
                    healthyColor = new Color(0.62f, 0.6f, 0.36f), dryColor = new Color(0.55f, 0.42f, 0.26f),
                    noiseSpread = 0.3f,
                };
                td.detailPrototypes = new[] { proto };
                const int D = 512;
                td.SetDetailResolution(D, 16);
                // newer Unity: count instances per cell (the default is a 0-255 "coverage")
                var mode = typeof(TerrainData).GetMethod("SetDetailScatterMode");
                var enumType = System.Type.GetType("UnityEngine.DetailScatterMode, UnityEngine.TerrainModule");
                if (mode != null && enumType != null)
                {
                    try { mode.Invoke(td, new[] { System.Enum.Parse(enumType, "InstanceCountMode") }); } catch { }
                }
                var dl = new int[D, D];
                for (int iz = 0; iz < D; iz++)
                    for (int ix = 0; ix < D; ix++)
                    {
                        int ax = Mathf.Min(A - 1, ix * A / D), az = Mathf.Min(A - 1, iz * A / D);
                        float g = al[az, ax, 0];
                        float x = (ix + 0.5f) / D * Size, z = (iz + 0.5f) / D * Size;
                        float n = Mathf.PerlinNoise(x * 0.08f, z * 0.08f);
                        dl[iz, ix] = g > 0.55f ? Mathf.RoundToInt(g * (2f + n * 7f)) : 0;
                    }
                td.SetDetailLayer(0, 0, 0, dl);
            }

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.SetParent(transform, false);
            terrain = go.GetComponent<Terrain>();
            var tm = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (tm != null)
            {
                var mat = new Material(tm);
                mat.EnableKeyword("_NORMALMAP");                          // use the layers' normal maps
                mat.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
                terrain.materialTemplate = mat;
            }
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 260f;
            terrain.detailObjectDistance = 110f;
            terrain.detailObjectDensity = 1f;
            terrain.drawInstanced = true;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            terrain.Flush();
        }

        // ------------------------------------------------------------------ props
        GameObject Template(string path, float height, float smooth, float metal)
        {
            string key = path + "@" + height;
            if (templates.TryGetValue(key, out var t)) return t;
            var holder = new GameObject("tpl " + path);
            holder.transform.SetParent(transform, false);
            ModelLib.Spawn(path, holder.transform, height, smooth, metal);  // renderers only have bounds while active
            holder.SetActive(false);
            templates[key] = holder;
            return holder;
        }

        /// <summary>place a copy of a model; collider: 0 none, 1 box, 2 mesh</summary>
        GameObject Prop(string path, Vector3 pos, float yaw, float scale = 1f, int collider = 1, float height = 0f, float smooth = 0.25f, float metal = 0f, Transform parent = null)
        {
            var tpl = Template(path, height, smooth, metal);
            var go = Instantiate(tpl, parent != null ? parent : propsRoot);
            go.name = path;
            go.SetActive(true);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;   // fit the box before turning, so it follows the prop
            go.transform.localScale = Vector3.one * scale;
            go.isStatic = true;
            if (collider == 1)
            {
                var b = ModelLib.Bounds(go);
                var bc = go.AddComponent<BoxCollider>();
                bc.center = go.transform.InverseTransformPoint(b.center);
                Vector3 s = go.transform.InverseTransformVector(b.size);
                bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) * 0.92f;
            }
            else if (collider == 2)
            {
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null) continue;
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        Vector3 G(Vector3 p, float dx, float dz) => OnGround(p.x + dx, p.z + dz);

        void PlaceShrine(Vector3 at, float yaw)
        {
            var root = new GameObject("Shrine").transform; root.SetParent(propsRoot, false);
            var b = Prop("Props/iron_brazier", at, yaw, 1.4f, 1, 0f, 0.3f, 0.6f, root);
            float top = ModelLib.Bounds(b).max.y;
            Fx.Fire(new Vector3(at.x, top - 0.1f, at.z), 1.2f, true, root);
            var sw = Prop("Props/sword", at + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0.9f, 0f, 0.3f) + Vector3.up * 1.1f, yaw + 20f, 1.3f, 0, 0f, 0.6f, 0.8f, root);
            sw.transform.rotation = Quaternion.Euler(8f, yaw + 20f, 172f);   // point down, driven into the ground
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * 360f + 15f;
                Vector3 p = at + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 5.5f;
                p.y = GroundY(p);
                Prop("Props/stone_pillar", p, a + R(-8, 8), R(0.7f, 1.05f), 2, 0f, 0.2f, 0f, root);
            }
            Prop("Props/candle_cluster", G(at, 1.6f, -1.2f), R(0, 360), 1f, 0, 0f, 0.3f, 0f, root);
            Prop("Props/candle_cluster", G(at, -1.4f, 1.5f), R(0, 360), 1f, 0, 0f, 0.3f, 0f, root);
            Prop("Props/bench", G(at, -3f, -2f), yaw + 40f, 1f, 1, 0f, 0.2f, 0f, root);
            Prop("Props/banner_tattered", G(at, 3.2f, 2.6f), yaw - 30f, 1.2f, 0, 0f, 0.1f, 0f, root);
        }

        void PlaceRuins(Vector3 c)
        {
            var root = new GameObject("Ruins").transform; root.SetParent(propsRoot, false);
            Prop("Props/ruined_arch", c + new Vector3(0f, 0f, -14f), 0f, 1.8f, 2, 0f, 0.2f, 0f, root).transform.position = G(c, 0f, -14f);
            Prop("Props/ruined_arch", G(c, 0f, 14f), 180f, 1.8f, 2, 0f, 0.2f, 0f, root);
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * 360f;
                if (Mathf.Abs(Mathf.DeltaAngle(a, 0f)) < 20f || Mathf.Abs(Mathf.DeltaAngle(a, 180f)) < 20f) continue;
                Vector3 p = c + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 15f; p.y = GroundY(p);
                float s = R(0.9f, 1.5f);
                var pil = Prop("Props/stone_pillar", p, R(0, 360), s, 2, 0f, 0.2f, 0f, root);
                if (rng.NextDouble() < 0.35) pil.transform.rotation = Quaternion.Euler(R(-12, 12), R(0, 360), R(-12, 12));
            }
            for (int i = 0; i < 7; i++) Prop("Props/bone_pile", G(c, R(-12, 12), R(-12, 12)), R(0, 360), R(0.8f, 1.3f), 0, 0f, 0.2f, 0f, root);
            for (int i = 0; i < 5; i++) Prop("Props/grave_marker", G(c, R(-16, -8) * (i % 2 == 0 ? 1 : -1), R(-10, 10)), R(-20, 20), R(0.9f, 1.2f), 1, 0f, 0.2f, 0f, root);
            Prop("Props/broken_cart", G(c, 9f, 5f), 35f, 1.2f, 1, 0f, 0.2f, 0f, root);
            Prop("Props/weapon_rack", G(c, -8f, 4f), 100f, 1.1f, 1, 0f, 0.3f, 0.4f, root);
            var lan = Prop("Props/lantern", G(c, 2.5f, -11f), 0f, 2.2f, 0, 0f, 0.3f, 0.5f, root);
            AddLantern(lan);
        }

        void PlaceCamp(Vector3 c)
        {
            var root = new GameObject("Camp").transform; root.SetParent(propsRoot, false);
            Prop("Props/campfire", c, 0f, 1.3f, 0, 0f, 0.2f, 0f, root);
            Fx.Fire(c + Vector3.up * 0.25f, 1.0f, true, root);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 20f;
                Vector3 p = c + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 3.6f; p.y = GroundY(p);
                Prop("Props/bench", p, a + 90f, 1f, 1, 0f, 0.2f, 0f, root);
            }
            Prop("Props/table", G(c, 7f, 3f), 15f, 1.1f, 1, 0f, 0.2f, 0f, root);
            Prop("Props/anvil", G(c, -6.5f, 4f), 60f, 1f, 1, 0f, 0.4f, 0.7f, root);
            for (int i = 0; i < 6; i++) Prop(i % 2 == 0 ? "Props/crate" : "Props/barrel", G(c, R(6, 11) * (i < 3 ? 1 : -1), R(-8, -3)), R(0, 360), R(0.9f, 1.2f), 1, 0f, 0.2f, 0f, root);
            Prop("Props/weapon_rack", G(c, -4f, -6f), 200f, 1.1f, 1, 0f, 0.3f, 0.4f, root);
            Prop("Props/banner_tattered", G(c, 0f, 9f), 0f, 1.4f, 0, 0f, 0.1f, 0f, root);
            for (int i = 0; i < 3; i++)
            {
                var b = Prop("Props/iron_brazier", G(c, R(-12, 12), R(6, 12)), 0f, 1.1f, 1, 0f, 0.3f, 0.6f, root);
                Fx.Fire(new Vector3(b.transform.position.x, ModelLib.Bounds(b).max.y - 0.1f, b.transform.position.z), 0.7f, true, root);
            }
        }

        void PlaceArena()
        {
            var root = new GameObject("Arena").transform; root.SetParent(propsRoot, false);
            // burning braziers around the rim
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * 360f + 22.5f;
                if (Mathf.Abs(Mathf.DeltaAngle(a, 180f)) < 20f) continue;
                Vector3 p = arenaCenter + Quaternion.Euler(0f, a, 0f) * Vector3.forward * (ArenaR - 3f); p.y = GroundY(p);
                var b = Prop("Props/iron_brazier", p, a, 1.6f, 1, 0f, 0.3f, 0.6f, root);
                Fx.Fire(new Vector3(p.x, ModelLib.Bounds(b).max.y - 0.1f, p.z), 1.1f, i % 2 == 0, root);
            }
            for (int i = 0; i < 10; i++) Prop("Props/bone_pile", G(arenaCenter, R(-20, 20), R(-20, 20)), R(0, 360), R(1f, 1.6f), 0, 0f, 0.2f, 0f, root);
            for (int i = 0; i < 6; i++)
            {
                float sc = R(1f, 1.4f);
                var s = Prop("Props/sword", G(arenaCenter, R(-18, 18), R(-18, 18)) + Vector3.up * 0.85f * sc, 0f, sc, 0, 0f, 0.5f, 0.8f, root);
                s.transform.rotation = Quaternion.Euler(R(-15, 15), R(0, 360), 180f + R(-15, 15));
            }
            // the gate: a ruined arch with a wall of fog
            Prop("Props/ruined_arch", gatePos, 0f, 2.0f, 2, 0f, 0.2f, 0f, root);
            var fg = new GameObject("Fog Gate");
            fg.transform.SetParent(root, false);
            fg.transform.position = gatePos + Vector3.up * 3.6f;
            gate = fg.AddComponent<FogGate>();
            gate.Build(6.6f, 7.2f);
            spawns.Add((EnemyKind.Warden, arenaCenter + Vector3.forward * 6f, 180f));
        }

        void PlacePathDressing()
        {
            var root = new GameObject("Path").transform; root.SetParent(propsRoot, false);
            float total = 0f;
            for (int i = 0; i < Path.Length - 1; i++) total += (Path[i + 1] - Path[i]).magnitude;
            // lanterns and signposts along the way
            for (float s = 18f; s < total - 10f; s += 34f)
            {
                Vector2 p = PointOnPath(s, out Vector2 dir);
                Vector2 side = new Vector2(dir.y, -dir.x) * (rng.NextDouble() < 0.5 ? 4.2f : -4.2f);
                var at = OnGround(p.x + side.x, p.y + side.y);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                if (((int)(s / 34f)) % 3 == 1) Prop("Props/signpost", at, yaw + 90f, 1.2f, 1, 0f, 0.2f, 0f, root);
                else AddLantern(Prop("Props/lantern", at, yaw, 2.2f, 1, 0f, 0.3f, 0.5f, root));
                if (rng.NextDouble() < 0.5) Prop("Props/grave_marker", OnGround(p.x - side.x * 1.4f, p.y - side.y * 1.4f), yaw + R(-20, 20), R(0.9f, 1.2f), 1, 0f, 0.2f, 0f, root);
            }
        }

        Vector2 PointOnPath(float s, out Vector2 dir)
        {
            for (int i = 0; i < Path.Length - 1; i++)
            {
                Vector2 a = Path[i], b = Path[i + 1];
                float len = (b - a).magnitude;
                dir = (b - a) / len;
                if (s <= len) return a + dir * s;
                s -= len;
            }
            dir = Vector2.up;
            return Path[Path.Length - 1];
        }

        void AddLantern(GameObject lantern)
        {
            var b = ModelLib.Bounds(lantern);
            var lg = new GameObject("Lantern Light");
            lg.transform.SetParent(lantern.transform, true);
            lg.transform.position = new Vector3(b.center.x, b.max.y - b.size.y * 0.3f, b.center.z);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.62f, 0.3f); l.range = 7f; l.intensity = 1.6f; l.shadows = LightShadows.None;
            lg.AddComponent<Flicker>().baseIntensity = l.intensity;
            var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(glow.GetComponent<Collider>());
            glow.name = "Glow";
            glow.transform.SetParent(lg.transform, false);
            glow.transform.localScale = Vector3.one * 0.9f;
            glow.AddComponent<Billboard>();
            glow.GetComponent<Renderer>().sharedMaterial = Fx.GlowMaterial;
            glow.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void PlacePond()
        {
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Destroy(water.GetComponent<Collider>());
            water.name = "Pond";
            water.transform.SetParent(natureRoot, false);
            float rim = GroundY(pondCenter + new Vector3(15f, 0f, 0f));
            water.transform.position = new Vector3(pondCenter.x, Mathf.Min(rim, GroundY(pondCenter) + 2.2f) - 0.35f, pondCenter.z);
            water.transform.localScale = Vector3.one * 3.2f;
            var m = Gfx.Lit(new Color(0.07f, 0.1f, 0.11f, 0.82f), null, 0.96f, 0f, Gfx.Tex("rock_n"), 6f);
            Gfx.Transparent(m);
            water.GetComponent<Renderer>().sharedMaterial = m;
            water.AddComponent<WaterRipple>();
            chest = Prop("Props/treasure_chest", chestPos, 250f, 0.6f, 1, 0f, 0.3f, 0.3f);
            for (int i = 0; i < 9; i++)
            {
                float a = R(0, 360);
                Vector3 p = pondCenter + Quaternion.Euler(0f, a, 0f) * Vector3.forward * R(12f, 15f);
                p.y = GroundY(p) - 0.2f;
                Prop("Props/rock_small", p, R(0, 360), R(0.8f, 1.6f), 1, 0f, 0.2f, 0f, natureRoot);
            }
        }

        bool Clear(float x, float z, float pathGap)
        {
            if (PathDist(x, z, out _) < pathGap) return false;
            foreach (var f in flats) if (Vector2.Distance(new Vector2(x, z), f.c) < f.r + 3f) return false;
            if (Vector2.Distance(new Vector2(x, z), Arena) < ArenaR + 6f) return false;
            if (Vector2.Distance(new Vector2(x, z), new Vector2(pondCenter.x, pondCenter.z)) < 16f) return false;
            return true;
        }

        void PlaceTrees()
        {
            var root = new GameObject("Trees").transform; root.SetParent(natureRoot, false);
            var mat = Gfx.Lit(Color.white, Gfx.Tex("tree_atlas"), 0.08f, 0f, Gfx.Tex("tree_atlas_n"));
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.doubleSidedGI = true;
            string[] oaks = { "Trees/DeadOak0", "Trees/DeadOak1", "Trees/DeadOak2", "Trees/DeadOak3" };
            string[] pines = { "Trees/Pine0", "Trees/Pine1", "Trees/Pine2" };
            int placed = 0, tries = 0;
            while (placed < 380 && tries < 6000)
            {
                tries++;
                float x = R(40f, Size - 40f), z = R(30f, Size - 30f);
                float ex = (x - 256f) / 150f, ez = (z - 250f) / 240f;
                float r = Mathf.Sqrt(ex * ex + ez * ez);
                if (r > 1.12f) continue;
                if (!Clear(x, z, 6.5f)) continue;
                // thicker woods toward the valley sides, in clumps
                float clump = Mathf.PerlinNoise(x * 0.025f + 9f, z * 0.025f);
                if (clump < 0.42f - r * 0.25f) continue;
                Vector3 p = OnGround(x, z);
                if (terrain.terrainData.GetSteepness(x / Size, z / Size) > 32f) continue;
                bool pine = r > 0.55f ? rng.NextDouble() < 0.65 : rng.NextDouble() < 0.3;
                string path = pine ? pines[rng.Next(pines.Length)] : oaks[rng.Next(oaks.Length)];
                float h = pine ? 12f : 9f;
                var tree = Prop(path, p + Vector3.down * 0.15f, R(0, 360), R(0.75f, 1.3f), 0, h, 0.08f, 0f, root);
                foreach (var rr in tree.GetComponentsInChildren<Renderer>())
                {
                    var ms = rr.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++) ms[i] = mat;
                    rr.sharedMaterials = ms;
                }
                var cap = tree.AddComponent<CapsuleCollider>();
                cap.radius = 0.45f / tree.transform.localScale.x; cap.height = 6f; cap.center = Vector3.up * 3f;
                placed++;
            }
        }

        void PlaceRocks()
        {
            var root = new GameObject("Rocks").transform; root.SetParent(natureRoot, false);
            int placed = 0, tries = 0;
            while (placed < 180 && tries < 4000)
            {
                tries++;
                float x = R(40f, Size - 40f), z = R(30f, Size - 30f);
                float ex = (x - 256f) / 150f, ez = (z - 250f) / 240f;
                float r = Mathf.Sqrt(ex * ex + ez * ez);
                if (r > 1.15f || !Clear(x, z, 4.5f)) continue;
                bool big = rng.NextDouble() < 0.4 + r * 0.3;
                Vector3 p = OnGround(x, z) + Vector3.down * 0.3f;
                var rock = Prop(big ? "Props/rock" : "Props/rock_small", p, R(0, 360), big ? R(1.4f, 3.6f) : R(0.8f, 1.8f), big ? 2 : 0, 0f, 0.15f, 0f, root);
                rock.transform.rotation = Quaternion.Euler(R(-10, 10), R(0, 360), R(-10, 10));
                placed++;
            }
            // boulders on the arena rim
            for (int i = 0; i < 22; i++)
            {
                float a = R(0, 360);
                if (Mathf.Abs(Mathf.DeltaAngle(a, 180f)) < 18f) continue;
                Vector3 p = arenaCenter + Quaternion.Euler(0f, a, 0f) * Vector3.forward * R(ArenaR + 1f, ArenaR + 4f);
                p.y = GroundY(p) - 0.5f;
                Prop("Props/rock", p, R(0, 360), R(2.5f, 4.5f), 2, 0f, 0.15f, 0f, root);
            }
        }

        void PlaceEnemies()
        {
            void Add(EnemyKind k, float x, float z, float yaw = -1f) => spawns.Add((k, OnGround(x, z), yaw < 0f ? R(0, 360) : yaw));
            // the road out of the shrine
            Add(EnemyKind.Skeleton, 250, 118);
            Add(EnemyKind.Imp, 266, 150);
            Add(EnemyKind.Skeleton, 258, 160);
            Add(EnemyKind.Ghoul, 312, 122);       // guards the chest by the pond
            // the ruins
            Add(EnemyKind.Skeleton, 248, 214);
            Add(EnemyKind.Skeleton, 266, 230);
            Add(EnemyKind.Ghoul, 256, 222);
            Add(EnemyKind.Orc, 256, 240, 180f);
            // the camp
            Add(EnemyKind.Cultist, 188, 296);
            Add(EnemyKind.Cultist, 199, 306);
            Add(EnemyKind.Imp, 182, 308);
            Add(EnemyKind.Imp, 202, 292);
            Add(EnemyKind.Orc, 210, 318);
            // the approach
            Add(EnemyKind.Ghoul, 224, 345);
            Add(EnemyKind.Skeleton, 240, 390);
            Add(EnemyKind.Cultist, 263, 386);
        }
    }

    /// <summary>a wall of slowly moving fog that blocks the way until the knight walks through it</summary>
    public class FogGate : MonoBehaviour
    {
        Material mat; BoxCollider block; float t; bool open = true;
        public bool Sealed => block != null && block.enabled;

        public void Build(float width, float height)
        {
            mat = new Material(Gfx.UnlitShader);
            var tex = Gfx.Tex("fog_wall");
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            var tint = new Color(1f, 0.92f, 0.82f, 0.85f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            mat.color = tint;
            Gfx.Transparent(mat);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            for (int i = 0; i < 3; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.name = "Fog " + i;
                q.transform.SetParent(transform, false);
                q.transform.localPosition = new Vector3(0f, 0f, (i - 1) * 0.18f);
                q.transform.localScale = new Vector3(width, height, 1f);
                var r = q.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            gameObject.layer = 2;  // the camera's wall check ignores it
            block = gameObject.AddComponent<BoxCollider>();
            block.size = new Vector3(width, height, 0.8f);
            for (int side = -1; side <= 1; side += 2)
            {
                var wall = new GameObject("Gate Wall");
                wall.layer = 2;
                wall.transform.SetParent(transform, false);
                wall.transform.localPosition = new Vector3(side * (width * 0.5f + 5f), 0f, 0f);
                wall.AddComponent<BoxCollider>().size = new Vector3(10f, height * 3f, 1.5f);
            }
            var l = new GameObject("Fog Light").AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.transform.localPosition = new Vector3(0f, 0f, -1.2f);
            l.type = LightType.Point; l.color = new Color(1f, 0.85f, 0.65f); l.range = 9f; l.intensity = 1.2f; l.shadows = LightShadows.None;
        }

        public void SetPassable(bool pass) { if (block != null) block.enabled = !pass; }
        public void Dissolve() { open = false; SetPassable(true); }
        public void Restore() { open = true; gameObject.SetActive(true); SetPassable(false); SetAlpha(0.85f); }

        void SetAlpha(float a)
        {
            var c = new Color(1f, 0.92f, 0.82f, a);
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }

        void Update()
        {
            t += Time.deltaTime;
            var off = new Vector2(t * 0.04f, Mathf.Sin(t * 0.3f) * 0.05f + t * 0.015f);
            mat.mainTextureOffset = off;
            if (mat.HasProperty("_BaseMap")) mat.SetTextureOffset("_BaseMap", off);
            if (!open)
            {
                float a = Mathf.MoveTowards(mat.color.a, 0f, Time.deltaTime * 0.6f);
                SetAlpha(a);
                if (a <= 0f) gameObject.SetActive(false);
            }
        }
    }

    /// <summary>turns a quad to the camera</summary>
    public class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            var c = Camera.main;
            if (c != null) transform.rotation = Quaternion.LookRotation(transform.position - c.transform.position);
        }
    }

    /// <summary>slow ripples: scroll the water's normal map</summary>
    public class WaterRipple : MonoBehaviour
    {
        Material m;
        void Start() { m = GetComponent<Renderer>().material; }
        void Update()
        {
            if (m == null) return;
            var o = new Vector2(Time.time * 0.012f, Time.time * 0.007f);
            if (m.HasProperty("_BumpMap")) m.SetTextureOffset("_BumpMap", o);
            if (m.HasProperty("_BaseMap")) m.SetTextureOffset("_BaseMap", o);
        }
    }
}
