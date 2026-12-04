// Port of src/places.ts
// Dungeons (closed, torch-lit levels) and the secret places in the open world.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    /// <summary>
    /// Anything with a position on the ground that can be pushed around (TS: `{ x: number; z: number }`).
    /// The player object, enemies and plain points implement it so `collide` / `pushBox` can move them.
    /// </summary>
    public interface IXZ { double x { get; set; } double z { get; set; } }
    /// <summary>A plain point for callers that have no object of their own: `new XZ { x = .., z = .. }`.</summary>
    public class XZ : IXZ { public double x { get; set; } public double z { get; set; } }

    public class Level
    {
        public Func<double, double, bool> walkable;
        public Func<double, double, double> groundY;
        public Action<IXZ, double> collide;
    }

    // ---------------------------------------------------------------------
    // Dungeon maps
    //   #  wall          .  floor           S  exit portal (start)
    //   D  locked door   K  key             C  chest
    //   X  cracked wall (secret! hit it)    ^  spike trap
    //   e  monster       B  mini-boss       R  reward (Ember Shard)
    // ---------------------------------------------------------------------
    public class DungeonDef
    {
        public string id; public string name; public List<string> map; public (double x, double z) entrance; public bool secret;
        public string wall; public string floor; public string fog; public string torch; public string moss;
        public List<string> types; public string mini; public string reward; // 'shard' | 'sword' | 'stairs'
        /** Endless Depths floor number (only set on generated floors) */
        public double? depth;
    }

    // The item types of the lists inside `Dungeon` (anonymous object types in the TS interface).
    public class DungeonTorch { public double x, y, z; public THREE.Object3D flame; }
    /// <summary>A door, a cracked wall or a key: its map cell and its model.</summary>
    public class DungeonTile { public int r, c; public THREE.Object3D mesh; }
    public class DungeonSpike { public double x, z; public THREE.Object3D group; public double phase; }
    public class DungeonReward { public double x, z; public THREE.Object3D shard; public THREE.Object3D beam; }

    public class Dungeon
    {
        public DungeonDef def; public THREE.Group group; public List<List<string>> rows; public int W; public int H;
        public double ox; public double oz; public HashSet<string> open; public HashSet<string> seen; public Level level;
        public Func<double, double, (double x, double z)> toW;
        public Func<double, double, (int c, int r)> cell;
        public Func<int, int, bool> solidAt;
        public List<DungeonTorch> torches;
        public List<DungeonTile> doors;
        public List<DungeonTile> cracks;
        public List<DungeonSpike> spikes;
        public List<DungeonTile> keys;
        public List<(double x, double z, int r, int c)> chests; // x, z, r, c
        public List<(double x, double z)> spawns;
        public (double x, double z) boss;
        public DungeonReward reward;
        public List<(double x, double z)> exits;
    }

    public static partial class Places
    {
        public const double TILE = 4;

        /** Push circle p (radius r) out of an axis-aligned box. */
        public static void pushBox(IXZ p, double r, double x0, double x1, double z0, double z1)
        {
            double qx = Math.max(x0, Math.min(p.x, x1)), qz = Math.max(z0, Math.min(p.z, z1));
            double dx = p.x - qx, dz = p.z - qz, d = Math.hypot(dx, dz);
            if (d >= r) return;
            if (d > 0.0001) { p.x = qx + (dx / d) * r; p.z = qz + (dz / d) * r; return; }
            var opts = new List<(double, double, double)> { (p.x - x0, -1, 0), (x1 - p.x, 1, 0), (p.z - z0, 0, -1), (z1 - p.z, 0, 1) };
            opts = opts.OrderBy((a) => a.Item1).ToList(); // stable, like JS sort((a, b) => a[0] - b[0])
            var (_, sx, sz) = opts[0];
            if (sx != 0) p.x = sx < 0 ? x0 - r : x1 + r;
            if (sz != 0) p.z = sz < 0 ? z0 - r : z1 + r;
        }

        // ---------------------------------------------------------------------
        // The Endless Depths: a new random floor every time you go down
        // ---------------------------------------------------------------------
        class DepthLook { public string wall, floor, fog, torch, moss; }
        static readonly List<DepthLook> DEPTH_LOOKS = new List<DepthLook> {
            new DepthLook { wall = "#4d4a5c", floor = "#55525e", fog = "#06050c", torch = "#b06bff", moss = "#5a3f8a" },
            new DepthLook { wall = "#5e4a3e", floor = "#4f443b", fog = "#0c0604", torch = "#ff7a2a", moss = "#a3461c" },
            new DepthLook { wall = "#3f5a5a", floor = "#45564f", fog = "#030a0a", torch = "#5fe0c8", moss = "#2f7a66" },
            new DepthLook { wall = "#5a3e46", floor = "#4e3f44", fog = "#0a0305", torch = "#ff4a6a", moss = "#8a2f44" },
        };
        static readonly List<List<string>> DEPTH_MONSTERS = new List<List<string>> {
            new List<string> { "slime", "wolf", "spider" }, new List<string> { "skeleton", "caveSlime", "spider" }, new List<string> { "goblin", "wolf", "skeleton" }, new List<string> { "spider", "skeleton", "goblin" },
        };
        static readonly List<string> DEPTH_BOSSES = new List<string> { "boneKnight", "sentinel", "guardian" };

        class Room { public int c, r, w, h; }

        /** Rooms joined by corridors. Room 1 holds the way out (S); the last room holds the floor boss (B) and the way down (R). */
        public static DungeonDef makeDepthsDef(double floor, double? seedBase_ = null)
        {
            // PORT: the default `seedBase = Date.now()` is the wall clock in milliseconds (JS.now() is performance.now(), not this).
            double seedBase = seedBase_ ?? (double)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            double seed = (seedBase + floor * 7919) % 2147483647;
            if (seed == 0 || double.IsNaN(seed)) seed = 1; // `|| 1`
            Func<double> rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };
            Func<int, int, int> ri = (a, b) => a + (int)Math.floor(rnd() * (b - a + 1));
            const int W = 26, H = 30;
            var g = new string[H][];
            for (int k = 0; k < H; k++) { g[k] = new string[W]; for (int j = 0; j < W; j++) g[k][j] = "#"; }
            var rooms = new List<Room>();
            double want = Math.min(8, 5 + Math.floor(floor / 3));
            for (int tries = 0; tries < 300 && rooms.Count < want; tries++)
            {
                int w = ri(4, 7), h = ri(3, 6);
                int c = ri(1, W - w - 2), r = ri(1, H - h - 2);
                if (rooms.Any((o) => c < o.c + o.w + 2 && c + w + 2 > o.c && r < o.r + o.h + 2 && r + h + 2 > o.r)) continue;
                rooms.Add(new Room { c = c, r = r, w = w, h = h });
            }
            // Order rooms into a path from bottom to top so the walk is a journey.
            // (stable, like JS sort((a, b) => b.r + b.h / 2 - (a.r + a.h / 2)))
            rooms = rooms.OrderByDescending((o) => o.r + o.h / 2.0).ToList();
            foreach (var o in rooms) for (int r = o.r; r < o.r + o.h; r++) for (int c = o.c; c < o.c + o.w; c++) g[r][c] = ".";
            Func<Room, (int, int)> mid = (o) => (o.c + (int)Math.floor(o.w / 2.0), o.r + (int)Math.floor(o.h / 2.0));
            for (int i = 1; i < rooms.Count; i++)
            {
                var (c0, r0) = mid(rooms[i - 1]);
                var (c1, r1) = mid(rooms[i]);
                bool horizFirst = rnd() < 0.5;
                Action stepC = () => { while (c0 != c1) { c0 += (int)Math.sign(c1 - c0); if (g[r0][c0] == "#") g[r0][c0] = "."; } };
                Action stepR = () => { while (r0 != r1) { r0 += (int)Math.sign(r1 - r0); if (g[r0][c0] == "#") g[r0][c0] = "."; } };
                if (horizFirst) { stepC(); stepR(); } else { stepR(); stepC(); }
            }
            void put(Room o, string ch, bool avoidCenter = false)
            {
                for (int k = 0; k < 40; k++)
                {
                    int c = ri(o.c, o.c + o.w - 1), r = ri(o.r, o.r + o.h - 1);
                    if (g[r][c] != ".") continue;
                    if (avoidCenter) { var (mc, mr) = mid(o); if (Math.abs(c - mc) + Math.abs(r - mr) < 2) continue; }
                    g[r][c] = ch;
                    return;
                }
            }
            Room first = rooms[0], last = rooms[rooms.Count - 1];
            { var (c, r) = mid(first); g[r][c] = "S"; }
            { var (c, r) = mid(last); g[r][c] = "R"; g[(int)Math.max(last.r, r - 1)][c] = g[(int)Math.max(last.r, r - 1)][c] == "." ? "B" : g[(int)Math.max(last.r, r - 1)][c]; }
            if (!g.Any((row) => row.Contains("B"))) put(last, "B");
            double monsters = Math.min(4, 2 + Math.floor(floor / 3));
            foreach (var o in rooms.Skip(1).Take(System.Math.Max(0, rooms.Count - 2)).ToList()) // rooms.slice(1, -1)
            {
                for (int k = 0; k < monsters; k++) put(o, "e", true);
                if (rnd() < 0.3) put(o, "C", true);
                if (floor >= 2 && rnd() < 0.4) put(o, "^", true);
            }
            var look = DEPTH_LOOKS[(int)((floor - 1) % DEPTH_LOOKS.Count)];
            return new DungeonDef
            {
                id = $"depths-{JS.str(floor)}-{JS.str(seedBase)}", name = $"The Endless Depths · Floor {JS.str(floor)}", entrance = (0, 0),
                wall = look.wall, floor = look.floor, fog = look.fog, torch = look.torch, moss = look.moss, // ...look
                types = DEPTH_MONSTERS[(int)((floor - 1) % DEPTH_MONSTERS.Count)], mini = DEPTH_BOSSES[(int)((floor - 1) % DEPTH_BOSSES.Count)],
                reward = "stairs", depth = floor, map = g.Select((row) => string.Join("", row)).ToList(),
            };
        }

        public static readonly List<DungeonDef> DUNGEONS = new List<DungeonDef> {
            new DungeonDef {
                id = "crypt", name = "The Mossy Crypt", entrance = (-58, 50), wall = "#56604f", floor = "#5f5c52", fog = "#05080a", torch = "#ffb35c", moss = "#4f7a3a",
                types = new List<string> { "skeleton", "ghoul", "caveSlime", "spider" }, mini = "boneKnight", reward = "shard",
                map = new List<string> {
                    "######################",
                    "#######.....##########",
                    "#######..B..##########",
                    "#######.....##########",
                    "#######..R..##########",
                    "#######.....##########",
                    "#########D############",
                    "#...#.........#....###",
                    "#.K.X....^....X..C.###",
                    "#...#..e...e..#....###",
                    "#####....^....########",
                    "#########.############",
                    "###....e..e.....#....#",
                    "###.K.......^^..D..C.#",
                    "###.....e.......#....#",
                    "#########.############",
                    "#######.....##########",
                    "#######..S..##########",
                    "#######.....##########",
                    "######################",
                },
            },
            new DungeonDef {
                id = "mines", name = "The Ember Mines", entrance = (62, -30), wall = "#5e4a3e", floor = "#4f443b", fog = "#0c0604", torch = "#ff7a2a", moss = "#a3461c",
                types = new List<string> { "skeleton", "imp", "goblin", "spider" }, mini = "sentinel", reward = "shard",
                map = new List<string> {
                    "########################",
                    "#.....#########.......##",
                    "#..C..#########...B...##",
                    "#.....D.......D.......##",
                    "#.....#...e...#...R...##",
                    "#######.......#.......##",
                    "##########.#############",
                    "##........^^^........###",
                    "##.e......^^^......e.###",
                    "##........^^^........###",
                    "######.#######.####X####",
                    "######.#######.####.####",
                    "####.....###.....##.K.##",
                    "####..K..###..e..##.C.##",
                    "####.....###.....#######",
                    "######.#######.#########",
                    "######.........#########",
                    "##########.#############",
                    "########.....###########",
                    "########..S..###########",
                    "########.....###########",
                    "########################",
                },
            },
            new DungeonDef {
                id = "vault", name = "The Forgotten Vault", entrance = (-70, -36), secret = true, wall = "#45455f", floor = "#4a4a62", fog = "#05051a", torch = "#7a8cff", moss = "#6a4fa3",
                types = new List<string> { "skeleton", "ghoul", "imp", "caveSlime" }, mini = "guardian", reward = "sword",
                map = new List<string> {
                    "##################",
                    "#######....#######",
                    "#######.RB.#######",
                    "#######....#######",
                    "#########D########",
                    "##.e...#....#...C#",
                    "##.K...X.^^.X..e.#",
                    "##.....#....#....#",
                    "#########.########",
                    "######.......#####",
                    "######.^.e.^.#####",
                    "######.......#####",
                    "#########.########",
                    "#######..S..######",
                    "#######.....######",
                    "##################",
                },
            },
        };

        // ---------------------------------------------------------------------
        // Building a dungeon
        // ---------------------------------------------------------------------
        static THREE.MeshStandardMaterial std(THREE.ColorRepresentation color, THREE.MaterialParameters extra = null) =>
            new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = color, flatShading = true, roughness = 0.9 }.with(extra));
        static THREE.MeshBasicMaterial glowMat(THREE.ColorRepresentation color) => new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color(color).multiplyScalar(3), toneMapped = false });

        static THREE.Mesh add(THREE.Object3D parent, THREE.BufferGeometry geo, THREE.Material mat, double x = 0, double y = 0, double z = 0)
        {
            var m = new THREE.Mesh(geo, mat);
            m.position.set(x, y, z);
            m.castShadow = true;
            m.receiveShadow = true;
            parent.add(m);
            return m;
        }

        static THREE.Sprite halo(string color, double size)
        {
            var c = new HTMLCanvasElement(64, 64); // document.createElement('canvas'); c.width = c.height = 64;
            var g = c.getContext("2d");
            var grad = g.createRadialGradient(32, 32, 0, 32, 32, 32);
            grad.addColorStop(0, color);
            grad.addColorStop(1, "rgba(0,0,0,0)");
            g.fillStyle = grad;
            g.fillRect(0, 0, 64, 64);
            var s = new THREE.Sprite(new THREE.SpriteMaterial(new THREE.MaterialParameters { map = new THREE.CanvasTexture(c), blending = THREE.AdditiveBlending, depthWrite = false, transparent = true }));
            s.scale.setScalar(size);
            return s;
        }

        class Brick { public double x, y, z, w; public bool along; }

        public static Dungeon buildDungeon(DungeonDef def, THREE.Object3D parent, double ox, double oz)
        {
            int W = (int)Math.max(def.map.Select((r) => (double)r.Length));
            var rows = def.map.Select((r) => r.PadRight(W, '#').Select((t) => t.ToString()).ToList()).ToList();
            int H = rows.Count;
            var group = new THREE.Group();
            group.visible = false;
            parent.add(group);
            var open = new HashSet<string>();
            Func<double, double, (double x, double z)> toW = (c, r) => (ox + c * TILE + TILE / 2, oz + r * TILE + TILE / 2);
            Func<double, double, (int c, int r)> cell = (x, z) => ((int)Math.floor((x - ox) / TILE), (int)Math.floor((z - oz) / TILE));
            Func<int, int, string> ch = (c, r) => r >= 0 && r < rows.Count && c >= 0 && c < rows[r].Count ? rows[r][c] : "#"; // rows[r]?.[c] ?? '#'
            Func<int, int, bool> solidAt = (c, r) =>
            {
                var t = ch(c, r);
                if (t == "#") return true;
                if ((t == "D" || t == "X") && !open.Contains($"{r},{c}")) return true;
                return false;
            };
            var level = new Level
            {
                walkable = (x, z) => { var (c, r) = cell(x, z); return !solidAt(c, r); },
                groundY = (x, z) => 0,
                collide = (p, rad) =>
                {
                    var (c0, r0) = cell(p.x, p.z);
                    for (int dr = -1; dr <= 1; dr++) for (int dc = -1; dc <= 1; dc++)
                    {
                        int c = c0 + dc, r = r0 + dr;
                        if (!solidAt(c, r)) continue;
                        pushBox(p, rad, ox + c * TILE, ox + (c + 1) * TILE, oz + r * TILE, oz + (r + 1) * TILE);
                    }
                },
            };

            double seed = def.id.Length * 977;
            Func<double> rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };

            // Floors and walls as instanced boxes
            var floorTiles = new List<(int, int)>();
            var wallTiles = new List<(int, int)>();
            for (int r = 0; r < H; r++) for (int c = 0; c < W; c++)
            {
                var t = ch(c, r);
                if (t != "#") floorTiles.Add((c, r));
                else
                {
                    bool near = false;
                    for (int dr = -1; dr <= 1; dr++) for (int dc = -1; dc <= 1; dc++) if (ch(c + dc, r + dr) != "#") near = true;
                    if (near) wallTiles.Add((c, r));
                }
            }
            var M = new THREE.Matrix4();
            var col = new THREE.Color();
            // Floors: four worn stone slabs per tile, over a dark grout base
            var @base = new THREE.InstancedMesh(new THREE.BoxGeometry(TILE, 0.2, TILE), std("#141210"), floorTiles.Count);
            var floor = new THREE.InstancedMesh(new THREE.BoxGeometry(TILE / 2 - 0.09, 0.3, TILE / 2 - 0.09), std("#ffffff", new THREE.MaterialParameters { roughness = 0.8 }), floorTiles.Count * 4);
            floor.receiveShadow = @base.receiveShadow = true;
            THREE.Quaternion Q = new THREE.Quaternion(); THREE.Vector3 V = new THREE.Vector3(), SC = new THREE.Vector3(1, 1, 1); THREE.Euler E = new THREE.Euler();
            for (int i = 0; i < floorTiles.Count; i++)
            {
                var (c, r) = floorTiles[i];
                var (x, z) = toW(c, r);
                M.makeTranslation(x, -0.18, z);
                @base.setMatrixAt(i, M);
                for (int k = 0; k < 4; k++)
                {
                    Q.setFromEuler(E.set((rnd() - 0.5) * 0.02, (rnd() - 0.5) * 0.06, (rnd() - 0.5) * 0.02));
                    M.compose(V.set(x + ((k % 2) - 0.5) * (TILE / 2), -0.16 + rnd() * 0.05, z + (Math.floor(k / 2.0) - 0.5) * (TILE / 2)), Q, SC);
                    floor.setMatrixAt(i * 4 + k, M);
                    col.set(def.floor).offsetHSL(0, (rnd() - 0.5) * 0.04, (rnd() - 0.5) * 0.08);
                    if (rnd() < 0.12) col.lerp(new THREE.Color(def.moss), 0.35);
                    floor.setColorAt(i * 4 + k, col);
                }
            }
            group.add(@base);
            const double WALL_H = 3.2;
            var walls = new THREE.InstancedMesh(new THREE.BoxGeometry(TILE, WALL_H, TILE), std("#ffffff"), wallTiles.Count);
            walls.castShadow = true;
            walls.receiveShadow = true;
            for (int i = 0; i < wallTiles.Count; i++)
            {
                var (c, r) = wallTiles[i];
                var (x, z) = toW(c, r);
                M.makeTranslation(x, WALL_H / 2, z);
                walls.setMatrixAt(i, M);
                col.set(def.wall).offsetHSL(0, 0, (rnd() - 0.5) * 0.08);
                walls.setColorAt(i, col);
            }
            group.add(floor, walls);

            // Brick lines on walls facing floors, and moss/ember streaks
            var lineMat = std(new THREE.Color(def.wall).multiplyScalar(0.7));
            var mossMat = std(def.moss, def.id == "mines" ? new THREE.MaterialParameters { emissive = def.moss, emissiveIntensity = 1.2 } : new THREE.MaterialParameters());
            var torchFlame = glowMat(def.torch);
            var torches = new List<DungeonTorch>();
            var bricks = new List<Brick>();
            var DIRS = new List<(int, int)> { (1, 0), (-1, 0), (0, 1), (0, -1) };
            foreach (var (c, r) in wallTiles)
            {
                foreach (var (dc, dr) in DIRS)
                {
                    if (ch(c + dc, r + dr) == "#" || solidAt(c + dc, r + dr) && ch(c + dc, r + dr) != "D") continue;
                    var (x, z) = toW(c, r);
                    double fx = x + dc * (TILE / 2 + 0.02), fz = z + dr * (TILE / 2 + 0.02);
                    bool along = dc != 0;
                    // Brick courses, offset every other row
                    for (int row = 0; row < 3; row++)
                    {
                        double y = 0.55 + row * 1.05;
                        double[] xs = row % 2 != 0 ? new[] { -TILE / 2 + TILE / 8, 0, TILE / 2 - TILE / 8 } : new[] { -TILE / 4, TILE / 4 };
                        double[] ws = row % 2 != 0 ? new[] { TILE / 4, TILE / 2, TILE / 4 } : new[] { TILE / 2, TILE / 2 };
                        for (int j = 0; j < xs.Length; j++) { double o = xs[j]; bricks.Add(new Brick { x = fx + (along ? 0 : o), y = y, z = fz + (along ? o : 0), w = ws[j] - 0.1, along = along }); }
                    }
                    if (rnd() < 0.25)
                    {
                        var m = add(group, new THREE.BoxGeometry(along ? 0.06 : 0.3 + rnd(), 0.8 + rnd() * 1.4, along ? 0.3 + rnd() : 0.06), mossMat, fx, 0.5 + rnd() * 0.8, fz + (along ? (rnd() - 0.5) * 2 : 0));
                        m.castShadow = false;
                    }
                    if ((r * 7 + c * 3) % 4 == 0)
                    {
                        var tg = new THREE.Group();
                        tg.position.set(x + dc * (TILE / 2 + 0.25), 2.1, z + dr * (TILE / 2 + 0.25));
                        add(tg, new THREE.BoxGeometry(0.15, 0.6, 0.15), std("#2a2420"), 0, -0.3, 0);
                        add(tg, new THREE.CylinderGeometry(0.16, 0.1, 0.22, 6), std("#3a3029"), 0, 0.05, 0);
                        var flame = add(tg, new THREE.IcosahedronGeometry(0.17, 0), torchFlame, 0, 0.28, 0);
                        flame.castShadow = false;
                        flame.add(halo(def.torch, 2.2));
                        group.add(tg);
                        torches.Add(new DungeonTorch { x = tg.position.x, y = 2.5, z = tg.position.z, flame = flame });
                    }
                }
            }

            var brickMesh = new THREE.InstancedMesh(new THREE.BoxGeometry(1, 1, 1), std("#ffffff", new THREE.MaterialParameters { roughness = 0.95 }), (int)Math.max(1, bricks.Count));
            brickMesh.castShadow = false;
            brickMesh.receiveShadow = true;
            for (int i = 0; i < bricks.Count; i++)
            {
                var b = bricks[i];
                M.compose(V.set(b.x, b.y + (rnd() - 0.5) * 0.04, b.z), Q.identity(), SC.set(b.along ? 0.14 : b.w, 0.92, b.along ? b.w : 0.14));
                brickMesh.setMatrixAt(i, M);
                col.set(def.wall).offsetHSL(0, (rnd() - 0.5) * 0.05, (rnd() - 0.5) * 0.1 + 0.03);
                brickMesh.setColorAt(i, col);
            }
            SC.set(1, 1, 1);
            group.add(brickMesh);
            _ = lineMat;

            // Special tiles
            List<DungeonTile> doors = new List<DungeonTile>(), cracks = new List<DungeonTile>(); var spikes = new List<DungeonSpike>(); var keys = new List<DungeonTile>();
            var chests = new List<(double x, double z, int r, int c)>(); List<(double x, double z)> spawns = new List<(double x, double z)>(), exits = new List<(double x, double z)>();
            (double x, double z) boss = toW(1, 1);
            DungeonReward reward = null;
            THREE.MeshStandardMaterial wood = std("#6b4423"), iron = std("#3a3a40", new THREE.MaterialParameters { metalness = 0.6, roughness = 0.4 }), gold = std("#e5b13a", new THREE.MaterialParameters { metalness = 0.7, roughness = 0.3, emissive = "#7a5a10", emissiveIntensity = 0.5 });
            for (int r = 0; r < H; r++) for (int c = 0; c < W; c++)
            {
                var t = ch(c, r);
                var (x, z) = toW(c, r);
                if (t == "D")
                {
                    var g = new THREE.Group();
                    g.position.set(x, 0, z);
                    bool ns = ch(c - 1, r) == "#" && ch(c + 1, r) == "#";
                    if (!ns) g.rotation.y = Math.PI / 2;
                    add(g, new THREE.BoxGeometry(TILE, 3.2, 0.6), wood, 0, 1.6, 0);
                    foreach (var y in new[] { 0.6, 1.6, 2.6 }) add(g, new THREE.BoxGeometry(TILE + 0.05, 0.22, 0.68), iron, 0, y, 0);
                    add(g, new THREE.BoxGeometry(0.5, 0.6, 0.75), gold, 0, 1.6, 0);
                    group.add(g);
                    doors.Add(new DungeonTile { r = r, c = c, mesh = g });
                }
                else if (t == "X")
                {
                    var g = new THREE.Group();
                    g.position.set(x, 0, z);
                    var crackCol = new THREE.Color(def.wall).offsetHSL(0, -0.05, 0.05);
                    add(g, new THREE.BoxGeometry(TILE, WALL_H, TILE), std(crackCol), 0, WALL_H / 2, 0);
                    var dark = std("#1a1612");
                    for (int k = 0; k < 6; k++)
                    {
                        foreach (var s in new[] { -1, 1 })
                        {
                            var ln = add(g, new THREE.BoxGeometry(0.1, 0.7 + rnd() * 0.7, 0.1), dark, (rnd() - 0.5) * 2.4, 0.6 + rnd() * 1.9, s * (TILE / 2 + 0.03));
                            ln.rotation.z = (rnd() - 0.5) * 1.6;
                            var ln2 = add(g, new THREE.BoxGeometry(0.1, 0.7 + rnd() * 0.7, 0.1), dark, s * (TILE / 2 + 0.03), 0.6 + rnd() * 1.9, (rnd() - 0.5) * 2.4);
                            ln2.rotation.x = (rnd() - 0.5) * 1.6;
                        }
                    }
                    group.add(g);
                    cracks.Add(new DungeonTile { r = r, c = c, mesh = g });
                }
                else if (t == "^")
                {
                    var g = new THREE.Group();
                    g.position.set(x, 0, z);
                    add(group, new THREE.BoxGeometry(TILE - 0.3, 0.06, TILE - 0.3), std("#2a2a2e"), x, 0.03, z);
                    var metal = std("#b8bcc4", new THREE.MaterialParameters { metalness = 0.8, roughness = 0.3 });
                    for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) add(g, new THREE.ConeGeometry(0.16, 0.9, 5), metal, -1.35 + i * 0.9, 0.45, -1.35 + j * 0.9);
                    group.add(g);
                    spikes.Add(new DungeonSpike { x = x, z = z, group = g, phase = (c + r) * 0.37 });
                }
                else if (t == "K")
                {
                    var g = new THREE.Group();
                    g.position.set(x, 1.2, z);
                    add(g, new THREE.TorusGeometry(0.22, 0.07, 6, 12), gold, 0, 0.35, 0);
                    add(g, new THREE.BoxGeometry(0.1, 0.6, 0.1), gold, 0, -0.05, 0);
                    add(g, new THREE.BoxGeometry(0.22, 0.08, 0.1), gold, 0.1, -0.25, 0);
                    add(g, new THREE.BoxGeometry(0.16, 0.08, 0.1), gold, 0.08, -0.1, 0);
                    g.add(halo("#ffd23f", 2));
                    group.add(g);
                    keys.Add(new DungeonTile { r = r, c = c, mesh = g });
                }
                else if (t == "C") chests.Add((x, z, r, c));
                else if (t == "e") spawns.Add((x, z));
                else if (t == "B") boss = (x, z);
                else if (t == "S")
                {
                    exits.Add((x, z));
                    add(group, new THREE.CylinderGeometry(1.4, 1.6, 0.2, 16), std("#77777f"), x, 0.1, z);
                    var ring = add(group, new THREE.TorusGeometry(1.2, 0.08, 6, 32), glowMat("#7fe3ff"), x, 0.25, z);
                    ring.rotation.x = Math.PI / 2;
                    var beam = add(group, new THREE.CylinderGeometry(1.1, 1.1, 2.4, 20, 1, true), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = "#7fe3ff", transparent = true, opacity = 0.08, blending = THREE.AdditiveBlending, depthWrite = false, side = THREE.DoubleSide }), x, 1.2, z);
                    beam.castShadow = false;
                }
                else if (t == "R")
                {
                    add(group, new THREE.CylinderGeometry(0.9, 1.1, 1.1, 8), std("#6e6a70"), x, 0.55, z);
                    add(group, new THREE.CylinderGeometry(1.1, 1.1, 0.15, 8), std("#8a8690"), x, 1.15, z);
                    bool isSword = def.reward == "sword";
                    bool isStairs = def.reward == "stairs";
                    var shard = new THREE.Group();
                    shard.position.set(x, 2.2, z);
                    if (isStairs)
                    {
                        // A swirling portal leading one floor deeper
                        var purple = glowMat("#b06bff");
                        var ring = add(shard, new THREE.TorusGeometry(1.0, 0.09, 8, 40), purple, 0, 0, 0);
                        ring.castShadow = false;
                        var ring2 = add(shard, new THREE.TorusGeometry(0.65, 0.06, 8, 32), glowMat("#e0c0ff"), 0, 0, 0);
                        ring2.rotation.y = Math.PI / 2;
                        ring2.castShadow = false;
                        shard.add(halo("#b06bff", 4));
                    }
                    else if (isSword)
                    {
                        var blue = glowMat("#7fd3ff");
                        add(shard, new THREE.BoxGeometry(0.14, 1.6, 0.05), blue, 0, 0.3, 0);
                        add(shard, new THREE.BoxGeometry(0.6, 0.1, 0.12), gold, 0, -0.5, 0);
                        add(shard, new THREE.BoxGeometry(0.1, 0.4, 0.1), std("#3a2a1a"), 0, -0.75, 0);
                        shard.add(halo("#7fd3ff", 3.5));
                    }
                    else
                    {
                        add(shard, new THREE.OctahedronGeometry(0.45, 0), glowMat("#ff8c1a"), 0, 0, 0).scale.set(0.7, 1.4, 0.7);
                        shard.add(halo("#ff8c1a", 3.5));
                    }
                    shard.visible = false;
                    group.add(shard);
                    var beam = add(group, new THREE.CylinderGeometry(0.9, 0.9, 12, 16, 1, true), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = isStairs ? "#b06bff" : isSword ? "#7fd3ff" : "#ffb347", transparent = true, opacity = 0.16, blending = THREE.AdditiveBlending, depthWrite = false, side = THREE.DoubleSide }), x, 6, z);
                    beam.visible = false;
                    beam.castShadow = false;
                    reward = new DungeonReward { x = x, z = z, shard = shard, beam = beam };
                }
                // Floor clutter: bones and rubble
                if (".e".Contains(t) && rnd() < 0.18)
                {
                    double bx = x + (rnd() - 0.5) * 3, bz = z + (rnd() - 0.5) * 3;
                    if (rnd() < 0.5)
                    {
                        var b = add(group, new THREE.BoxGeometry(0.7, 0.1, 0.1), std("#d8d0bc"), bx, 0.06, bz);
                        b.rotation.y = rnd() * 3;
                        add(group, new THREE.IcosahedronGeometry(0.16, 0), std("#d8d0bc"), bx + 0.4, 0.14, bz);
                    }
                    else add(group, new THREE.DodecahedronGeometry(0.2 + rnd() * 0.3, 0), std(def.wall), bx, 0.1, bz).rotation.set(rnd(), rnd(), rnd());
                }
            }

            return new Dungeon
            {
                def = def, group = group, rows = rows, W = W, H = H, ox = ox, oz = oz, open = open, seen = new HashSet<string>(), level = level, toW = toW, cell = cell, solidAt = solidAt,
                torches = torches, doors = doors, cracks = cracks, spikes = spikes, keys = keys, chests = chests, spawns = spawns, boss = boss, reward = reward, exits = exits,
            };
        }

        // ---------------------------------------------------------------------
        // Open-world places
        // ---------------------------------------------------------------------
        /** A rocky cave mouth that leads into a dungeon. */
        public static THREE.Group caveEntrance(string torch)
        {
            var g = new THREE.Group();
            THREE.MeshStandardMaterial rock = std("#6e6a64"), rock2 = std("#7e7a73");
            foreach (var s in new[] { -1, 1 })
            {
                add(g, new THREE.DodecahedronGeometry(1.6, 0), rock, s * 2.3, 1.4, 0).scale.set(0.8, 1.5, 1);
                add(g, new THREE.DodecahedronGeometry(1.1, 0), rock2, s * 2.6, 0.6, 0.6);
            }
            add(g, new THREE.DodecahedronGeometry(1.8, 0), rock2, 0, 4.1, 0).scale.set(1.8, 0.7, 1);
            var dark = add(g, new THREE.PlaneGeometry(3.4, 3.6), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = "#000000" }), 0, 1.8, 0.2);
            dark.castShadow = false;
            foreach (var s in new[] { -1, 1 })
            {
                var flame = add(g, new THREE.IcosahedronGeometry(0.16, 0), glowMat(torch), s * 1.9, 2.9, 1.1);
                flame.add(halo(torch, 2));
                add(g, new THREE.BoxGeometry(0.12, 0.9, 0.12), std("#2a2420"), s * 1.9, 2.4, 1.1);
            }
            return g;
        }

        /// <summary>What sealGate() returns (TS: `{ g, doors, sockets }`).</summary>
        public class SealGateParts { public THREE.Group g; public List<THREE.Object3D> doors; public List<THREE.Mesh> sockets; }

        /** The great stone gate that seals Warden Pass. */
        public static SealGateParts sealGate()
        {
            var g = new THREE.Group();
            var stone = std("#5f5d66");
            var rune = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#3a3a44", emissive = "#ff7a1a", emissiveIntensity = 1.5, flatShading = true });
            var doors = new List<THREE.Object3D>();
            foreach (var s in new[] { -1, 1 })
            {
                add(g, new THREE.BoxGeometry(2.4, 9, 2.4), stone, s * 10.5, 4.5, 0);
                var d = new THREE.Group();
                d.position.x = s * 4.6;
                add(d, new THREE.BoxGeometry(9.2, 7.5, 1), std("#6e6c76"), 0, 3.75, 0);
                for (int i = 0; i < 3; i++) add(d, new THREE.BoxGeometry(0.4, 0.4, 1.1), rune, s * -2 + i * s * -1.2 + s * 2, 2 + i * 1.6, 0);
                g.add(d);
                doors.Add(d);
            }
            add(g, new THREE.BoxGeometry(23.5, 1.6, 2.6), stone, 0, 9.2, 0);
            var sockets = new List<THREE.Mesh>();
            foreach (var s in new[] { -1, 1 })
            {
                var sock = add(g, new THREE.OctahedronGeometry(0.5, 0), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#2a2a30", emissive = "#000000", flatShading = true }), s * 1.2, 5.6, 0.7);
                sock.scale.y = 1.4;
                sockets.Add(sock);
            }
            return new SealGateParts { g = g, doors = doors, sockets = sockets };
        }

        /// <summary>What loreStone() returns (TS: `{ g, rune }`).</summary>
        public class LoreStoneParts { public THREE.Group g; public THREE.Mesh rune; }

        /** A glowing rune stone with a piece of lore. */
        public static LoreStoneParts loreStone()
        {
            var g = new THREE.Group();
            add(g, new THREE.BoxGeometry(1.1, 2.4, 0.5), std("#77757e"), 0, 1.2, 0).rotation.z = 0.05;
            var rune = add(g, new THREE.BoxGeometry(0.5, 0.9, 0.05), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#7fe3ff").multiplyScalar(2.5), toneMapped = false }), 0, 1.4, 0.27);
            rune.add(halo("#7fe3ff", 2));
            return new LoreStoneParts { g = g, rune = rune };
        }

        /** The hidden fairy fountain. */
        public static THREE.Group fountain()
        {
            var g = new THREE.Group();
            add(g, new THREE.CylinderGeometry(2.6, 2.8, 0.7, 12, 1, true), std("#c8c4d0", new THREE.MaterialParameters { side = THREE.DoubleSide }), 0, 0.35, 0);
            add(g, new THREE.CylinderGeometry(2.5, 2.5, 0.1, 12), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#ff9ce6", emissive = "#ff5ccf", emissiveIntensity = 0.8, transparent = true, opacity = 0.85 }), 0, 0.5, 0);
            add(g, new THREE.CylinderGeometry(0.3, 0.4, 2, 8), std("#d8d4e0"), 0, 1, 0);
            add(g, new THREE.IcosahedronGeometry(0.45, 0), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#ffd6f5").multiplyScalar(3), toneMapped = false }), 0, 2.3, 0).add(halo("#ff8ce0", 4));
            return g;
        }

        /** The cracked boulder hiding the secret vault. */
        public static THREE.Group crackedBoulder()
        {
            var g = new THREE.Group();
            add(g, new THREE.DodecahedronGeometry(2.2, 0), std("#7a756d"), 0, 1.8, 0).scale.set(1.3, 1, 1);
            var dark = std("#1a1612");
            for (int i = 0; i < 7; i++)
            {
                var l = add(g, new THREE.BoxGeometry(0.12, 1.2, 0.12), dark, -1.2 + i * 0.4, 1.4 + Math.sin(i * 2) * 0.6, 1.95);
                l.rotation.z = Math.sin(i * 3) * 0.9;
            }
            return g;
        }
    }
}
