// Embervale gameplay ad: filmed entirely inside the game (free, no outside video or AI services). 1920x1080, 30 fps.
// Mixes cinematic shots (lens blur, no HUD) with real gameplay shots (HUD on) to show how the game plays.
// usage: node tools/ad.cjs <outdir> <from> <to> [every]     needs the game served at $URL (default http://localhost:4173/)
// Every shot sets itself up, so any frame range can be shot on its own (run a few ranges side by side).
const { chromium } = require('playwright');
const fs = require('fs');
const out = process.argv[2], FROM = +(process.argv[3] || 0), TO = +(process.argv[4] || 1e9), EVERY = +(process.argv[5] || 1);
const W = +(process.env.W || 1920), H = +(process.env.H || 1080), URL = process.env.URL || 'http://localhost:4173/';
fs.mkdirSync(out, { recursive: true });

// ---------- the shot list (frames at 30 fps) ----------
const SHOTS = [
  { id: 'wake', len: 135, tier: 0, kicker: 'Embervale', cap: 'You wake beneath the roots of a dead tree.' },
  { id: 'camp', len: 120, tier: 0, kicker: 'The Hollow', cap: 'Your camp. Merchants, a smith, and other players.' },
  { id: 'reveal', len: 120, tier: 2, kicker: 'The Ashen Valley', cap: 'Then the tunnel opens onto a whole valley.' },
  { id: 'fight', len: 330, tier: 2, ui: true, kicker: 'Combat', cap: 'Hack, dodge, cast. Four skills, real fights.', cap2: [165, 'Cut through the horde and level up.'] },
  { id: 'loot', len: 150, tier: 2, ui: true, kicker: 'Loot', cap: 'Every kill can drop gear. Legendaries glow.' },
  { id: 'chest', len: 120, tier: 2, kicker: 'Secrets', cap: 'Chests and hidden places all over the map.' },
  { id: 'shrine', len: 135, tier: 2, ui: true, high: true, kicker: 'Ember Shrines', cap: 'Rest to heal, refill your flasks and travel.' },
  { id: 'death', len: 165, tier: 2, ui: true, kicker: 'Death', cap: 'Fall, and your gold stays where you died.', cap2: [75, 'Go back and take it. Die first, and it is gone.'] },
  { id: 'boss', len: 330, tier: 2, kicker: 'Bosses', cap: 'Beyond the fog, a boss waits.', cap2: [200, 'There is no way out until one of you falls.'] },
  { id: 'end', len: 135, tier: 2, kicker: '', cap: '' },
];
let t0 = 0;
for (const s of SHOTS) { s.from = t0; t0 += s.len; }
const TOTAL = t0;

(async () => {
  const b = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
  const pg = await b.newPage({ viewport: { width: W, height: H } });
  pg.on('pageerror', (e) => console.log('ERR', e.message));
  await pg.goto(`${URL}?debug&weather=clear`);
  await pg.waitForFunction('window.game', null, { timeout: 120000 });
  await pg.evaluate(() => { localStorage.clear(); window.game.startGame(null); });
  await pg.waitForTimeout(2500);
  await pg.keyboard.press('KeyK');
  const names = ['elder', 'pip', 'bram', 'skeleton', 'boss', 'orc', 'ghoul', 'imp'];
  await pg.waitForFunction((n) => n.every((x) => window.game.aiReady(x)) && ['wolf', 'spider'].every((x) => window.game.beastReady(x)), names, { timeout: 240000 }).catch(() => console.log('some models not ready'));
  for (const t of [1, 2, 0]) { await pg.evaluate((t) => window.game.setTier(t, true), t); await pg.waitForFunction((t) => window.game.heroTier === t, t, { timeout: 60000 }); }
  await pg.addStyleTag({ content: `
    html.cine body * { visibility: hidden !important; } html.cine canvas#c, html.cine #floaters, html.cine #floaters * { visibility: visible !important; }
    #cineov, #cineov * { visibility: visible !important; }
    #tutorial, #touch, #qarrow, #party { display: none !important; }
    html.cine .nametag:not(.player) { display: none !important; }
    #cineov { position: fixed; inset: 0; pointer-events: none; z-index: 99999; color: #f6ead0; }
    #cineov .vig { position: absolute; inset: 0; background: radial-gradient(ellipse at 50% 46%, rgba(0,0,0,0) 50%, rgba(4,2,8,0.5) 100%); }
    html.ui #cineov .vig { opacity: 0.45; }
    #cineov .lower { position: absolute; left: 50%; bottom: 15.5%; transform: translateX(-50%); text-align: center; white-space: nowrap; transition: none; }
    html.ui #cineov .lower { bottom: 21%; }
    html.high #cineov .lower { bottom: 47%; }
    html.nofloat #floaters { display: none !important; }
    #cineov .kick { font-family: 'Alegreya Sans', sans-serif; font-weight: 800; font-size: ${Math.round(H * 0.022)}px; letter-spacing: 0.32em; text-transform: uppercase; color: #ffb35c; text-shadow: 0 2px 10px #000; }
    #cineov .kick::before, #cineov .kick::after { content: ''; display: inline-block; width: ${Math.round(H * 0.05)}px; height: 2px; background: #ff9a3a; vertical-align: middle; margin: 0 ${Math.round(H * 0.016)}px 4px; opacity: 0.8; }
    #cineov .cap { margin-top: ${Math.round(H * 0.008)}px; font-family: 'Marcellus SC', serif; font-size: ${Math.round(H * 0.05)}px; letter-spacing: 0.03em; text-shadow: 0 3px 18px #000, 0 0 5px #000, 0 0 2px #000; }
    #cineov .shade { position: absolute; inset: 0; background: radial-gradient(ellipse at 50% 48%, rgba(8,5,14,0.4), rgba(8,5,14,0.95)); }
    #cineov .title { position: absolute; left: 0; right: 0; top: 34%; text-align: center; font-family: 'Marcellus SC', serif; font-size: ${Math.round(H * 0.15)}px; letter-spacing: 0.1em; color: #ffe2a6; text-shadow: 0 0 50px rgba(255,150,40,0.75), 0 5px 24px #000; }
    #cineov .sub { position: absolute; left: 0; right: 0; top: 55%; text-align: center; font-family: 'Alegreya Sans', sans-serif; font-weight: 700; font-size: ${Math.round(H * 0.036)}px; letter-spacing: 0.08em; }
    #cineov .sub2 { position: absolute; left: 0; right: 0; top: 62%; text-align: center; font-family: 'Alegreya Sans', sans-serif; font-weight: 800; font-size: ${Math.round(H * 0.022)}px; letter-spacing: 0.3em; text-transform: uppercase; color: #ffb35c; }
    #cineov .fade { position: absolute; inset: 0; background: #000; }` });
  await pg.evaluate(() => {
    const o = document.createElement('div'); o.id = 'cineov';
    o.innerHTML = '<div class="vig"></div><div class="lower"><div class="kick"></div><div class="cap"></div></div><div class="shade" style="opacity:0"></div><div class="title" style="opacity:0">EMBERVALE</div><div class="sub" style="opacity:0">A dark action RPG. Free in your browser.</div><div class="sub2" style="opacity:0">Solo or with friends</div><div class="fade" style="opacity:1"></div>';
    document.body.append(o);
    const g = window.game;
    g.cine.manual = true;
    g.P.baseAtk = 26; g.P.maxMp = g.P.mp = 140; g.P.lvl = 7;
    g.online.token = 'film'; // show other players (made up for the film)
    // answer the game's server calls inside the page, so filming never touches the network
    const realFetch = window.fetch.bind(window);
    window.fetch = (u, o) => (o && o.method === 'POST' && typeof o.body === 'string' && o.body.includes('"action"'))
      ? Promise.resolve(new Response(JSON.stringify({ others: window.FRIENDS || [], party: null, ok: true }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
      : realFetch(u, o);
    g.setGrade(0.45, 1.08); g.setBloom(0.32);
    for (const z of g.zones) z.max = 0;
    const clear = () => { for (const e of [...g.enemies]) { g.scene.remove(e.m.root); e.bar.remove(); } g.enemies.length = 0; };
    const clearDrops = () => { for (const d of [...g.drops]) { g.scene.remove(d.mesh); d.label.remove(); } g.drops.length = 0; };
    window.F = {
      clear, clearDrops,
      ease: (k) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2), lerp: (a, b, k) => a + (b - a) * k, cl: (k) => Math.max(0, Math.min(1, k)),
      horde(list, cx, cz, r0, spread, face) {
        list.forEach((k, i) => {
          const a = face + (list.length > 1 ? i / (list.length - 1) - 0.5 : 0) * spread, r = r0 + (i % 3) * 1.6;
          let x = cx + Math.sin(a) * r, z = cz + Math.cos(a) * r; if (!g.walkable(x, z)) { x = cx + Math.sin(a) * 6; z = cz + Math.cos(a) * 6; }
          g.spawnAt(g.TYPES[k], x, z, g.zones[0], 'x');
        });
        for (const e of g.enemies) if (e.state === 'wander') { e.state = 'chase'; e.t = 0; }
      },
      embers(x, y, z, n) { for (let i = 0; i < n; i++) g.sparks.burst(x + (Math.random() - 0.5) * 7, y + Math.random() * 4, z + (Math.random() - 0.5) * 7, Math.random() < 0.5 ? '#ff9a3a' : '#ffd27a', 1, 0.7, 0.05, 1.8, 0, 0.9); },
      /** other players, drawn the way the game draws real ones */
      friends(list) { g.online.others = window.FRIENDS = list.map(([name, x, z, face, anim, level, mate]) => ({ name, x, z, face, anim, level, mate, hp: 100, maxHp: 100, zone: 'world', tier: 2, isBot: false })); },
      stand(x, z, face) { const P = g.P; P.x = x; P.z = z; P.face = face; P.state = 'idle'; P.kbx = P.kbz = 0; P.hp = P.maxHp; },
    };
  });
  const setCap = (s, which) => pg.evaluate(([k, c]) => { document.querySelector('#cineov .kick').textContent = k; document.querySelector('#cineov .cap').textContent = c; document.querySelector('#cineov .kick').style.display = k ? '' : 'none'; }, [s.kicker, which]);

  let shot = 0;
  const start = SHOTS.find((s) => FROM < s.from + s.len) ?? SHOTS[0];
  for (let f = start.from; f < Math.min(TO, TOTAL); f++) {
    const s = SHOTS.find((x) => f >= x.from && f < x.from + x.len), k = f - s.from;
    if (k === 0) {
      await pg.evaluate(([ui, high, id]) => { document.documentElement.classList.toggle('high', !!high); document.documentElement.classList.toggle('nofloat', id === 'end'); document.documentElement.classList.toggle('cine', !ui); document.documentElement.classList.toggle('ui', !!ui); window.game.cine.ui = !!ui; }, [s.ui, s.high, s.id]);
      // wear armor of the shot's tier, so the hero's look follows his gear (no 'armor donned' banners mid-shot)
      await pg.evaluate((t) => { const g = window.game; const it = g.makeItem(10, { slot: 'armor' }); it.rarity = t; g.gear.armor = it; g.setTier(t, true); }, s.tier);
      await pg.waitForFunction((t) => window.game.heroTier === t, s.tier, { timeout: 60000 });
      await setCap(s, '');
    }
    if (k === 12) await setCap(s, s.cap);
    if (s.cap2 && k === s.cap2[0]) await setCap(s, s.cap2[1]);
    if (k === s.len - 8) await setCap(s, '');
    // ---------- per frame: set the scene up (k === 0), drive events, place the camera ----------
    await pg.evaluate(({ id, k, len, f, TOTAL }) => {
      const g = window.game, F = window.F, P = g.P, L = F.lerp, E = F.ease, C = F.cl;
      let cam = null, slow = 1;
      P.mp = P.maxMp;
      const hy = () => P.y;
      if (id === 'wake') {
        if (k === 0) { F.clear(); F.clearDrops(); F.stand(0, 324.2, Math.PI); g.setDay(0.1); F.friends([]); }
        const q = E(C(k / (len - 10)));
        // down the shaft of light onto the hero
        cam = { pos: [L(0.6, 3.2, q), L(15, 2.2, q), L(319, 328.6, q)], look: [L(0, 0, q), L(0, 1.1, q), L(320.5, 324, q)], fov: L(52, 38, q), ap: 0.00025 };
        P.state = 'idle';
      } else if (id === 'camp') {
        if (k === 0) { F.stand(-1.2, 323.5, 2.4); F.friends([['Kael', 3.4, 322.8, -2.2, 'idle', 9, true], ['Saria', -3.2, 317.2, 0.9, 'idle', 12, true], ['Dusk', 2.6, 316.4, -0.7, 'walk', 6, false]]); }
        const q = k / len, a = L(1.05, -0.15, q) * Math.PI;
        // a slow orbit round the fire: Pip's stall, the heart, Bram's forge
        cam = { pos: [Math.cos(a) * 9.5, 3.6, 320 + Math.sin(a) * 9.5], look: [Math.cos(a) * 2.2, 1.0, 320 + Math.sin(a) * 2.2], fov: 46, ap: 0.00012 };
      } else if (id === 'reveal') {
        if (k === 0) { F.clear(); g.setDay(0.67); const m = { x: -1, z: 95 }; F.stand(m.x + 0.5, m.z - 7.5, Math.PI); F.friends([]); }
        const q = E(C(k / len));
        // from behind the hero, crane up and out over the village and the valley
        cam = { pos: [P.x + L(1.2, 3, q), hy() + L(1.6, 14, q), P.z + L(3.8, 9, q)], look: [P.x + L(0, -2, q), hy() + L(1.6, 0, q), P.z + L(-4, -40, q)], fov: L(42, 50, q), ap: L(0.0002, 0.00004, q) };
        if (k > 20 && k < 90) { P.z -= 0.06; P.state = 'run'; } else P.state = 'idle';
      } else if (id === 'fight') {
        const B = { x: -27, z: 31 };
        if (k === 0) {
          F.clear(); F.clearDrops(); g.setDay(0.42); F.stand(B.x, B.z, 0); g.setStage(1);
          g.setCam(Math.PI + 0.35, 0.66, 8.6);
          F.horde(['skeleton', 'goblin', 'orc', 'wolf', 'skeleton', 'ghoul', 'goblin', 'spider'], B.x, B.z, 9, 1.8, 0);
        }
        // two party members fight beside you
        { const a = k * 0.05; F.friends([['Kael', B.x + 2.6 + Math.sin(a) * 0.6, B.z + 3.5, 0.2, k % 24 < 8 ? 'attack' : 'walk', 9, true], ['Saria', B.x - 3, B.z + 2.4 + Math.cos(a) * 0.5, -0.3, k % 30 < 9 ? 'attack' : 'idle', 12, true]]); }
        if (k === 150) F.horde(['skeleton', 'imp', 'ghoul', 'wolf', 'skeleton', 'goblin', 'orc'], P.x, P.z, 7, 5.6, 0);
        P.hp = Math.max(P.hp, P.maxHp * 0.62);
        if (k % 9 === 0 && k > 20) g.attack();
        if (k === 46) g.fire();
        if (k === 95) g.useSkill('whirl');
        if (k === 132) g.useSkill('charge');
        if (k === 165) g.useSkill('cry');
        if (k === 190) g.useSkill('whirl');
        if (k === 238) g.fire();
        if (k === 262) g.roll();
        if (k === 286) g.useSkill('whirl');
        if (k === 120) g.gainXp(g.xpNeed(P.lvl) - P.xp + 1); // a level up mid-fight
        if (k > 300) slow = 0.6;
      } else if (id === 'loot') {
        if (k === 0) {
          F.clear(); F.friends([]); g.setDay(0.42); F.stand(-27, 31, 0); g.setCam(Math.PI + 0.35, 0.72, 8.2);
          window.L0 = [];
        }
        if (k === 8 || k === 22 || k === 36 || k === 50) {
          const i = (k - 8) / 14, slots = ['weapon', 'ring', 'helm', 'amulet'];
          const it = g.makeItem(12, { minRarity: [3, 2, 1, 3][i], legendaryBonus: 40, slot: slots[i] });
          const x = P.x - 3 + i * 2, z = P.z + 3.2 + (i % 2) * 1.2;
          g.dropItem(it, x, z); window.L0.push([x, z]);
        }
        // walk over the drops and pick them up
        const tgt = window.L0[Math.min(window.L0.length - 1, Math.floor(C((k - 62) / 80) * 4))];
        if (k > 62 && tgt) g.walkTo(tgt[0], tgt[1]);
      } else if (id === 'chest') {
        if (k === 0) {
          F.clear(); F.clearDrops(); g.setDay(0.66);
          const c = g.chests.find((c) => c.id === 'c3'); c.opened = false; window.C0 = c;
          F.stand(c.x + 1.6, c.z + 1.4, Math.atan2(-1.6, -1.4));
        }
        const c = window.C0, gy = g.groundY(c.x, c.z), q = E(C(k / len));
        if (k === 34) g.interact();
        cam = { pos: [c.x + L(2.8, 1.9, q), gy + L(0.9, 1.4, q), c.z - L(2.4, 2.0, q)], look: [c.x, gy + 0.6, c.z], fov: 40, ap: 0.0004 };
      } else if (id === 'shrine') {
        if (k === 0) {
          F.clear(); g.setDay(0.8); const s = g.SHRINES.find((s) => s.id === 'cliff'); window.S0 = s;
          F.stand(s.x + 0.2, s.z - 2.6, 0); P.hp = P.maxHp * 0.35; P.potions = 0; g.setCam(Math.PI - 0.5, 0.62, 8.5);
          g.flags.delete('shrine:cliff');
        }
        if (k === 30) g.restAtShrine(window.S0);
      } else if (id === 'death') {
        const B = { x: -27, z: 31 };
        if (k === 0) {
          F.clear(); F.clearDrops(); g.closeMenu && g.closeMenu();
          document.getElementById('dialog').hidden = true;
          g.setDay(0.45); F.stand(B.x, B.z, 0); P.gold = 240; g.setCam(Math.PI + 0.35, 0.7, 9);
          g.showDeath();
        }
        if (k === 60) { document.getElementById('b-rise').click(); }
        if (k === 61) { const lg = g.lostGold; if (lg) { F.stand(lg.x + 1.5, lg.z + 7, Math.PI); g.setCam(0.3, 0.68, 8.6); } }
        if (k > 72 && g.lostGold) g.walkTo(g.lostGold.x, g.lostGold.z);
      } else if (id === 'boss') {
        if (k === 0) {
          F.clear(); F.clearDrops(); g.setDay(0.7); g.flags.add('gate'); g.applyFlags();
          const B = g.B; B.beaten = false; B.state = 'sleep'; B.hp = B.max; B.x = 0; B.z = -89;
          F.stand(g.GATE.x, -63, Math.PI); g.setCam(0.15, 0.6, 10.5);
          P.potions = 3;
        }
        const B = g.B;
        if (k < 95) { g.walkTo(0.4, -76); } // walk through the fog: the Warden wakes
        if (k >= 110 && k < 330 && k % 10 === 0) g.attack();
        if (k === 150) g.fire();
        if (k === 205) g.useSkill('whirl');
        if (k === 250) g.roll();
        if (k === 270) g.useSkill('charge');
        if (k > 120) B.hp = Math.max(B.max * 0.38, B.hp - B.max * 0.0021);
        P.hp = Math.max(P.hp, P.maxHp * 0.5);
        if (k >= 95 && k < 200) {
          // the Warden, low and close, through the fog
          const q = (k - 95) / 105, bx = B.x, bz = B.z, by = g.groundY(bx, bz);
          const a = 0.5 + q * 0.5;
          cam = { pos: [bx + Math.sin(a) * L(9, 7, q), by + L(0.8, 1.4, q), bz + Math.cos(a) * L(9, 7, q)], look: [L(bx, P.x, 0.3), by + 3.2, L(bz, P.z, 0.3)], fov: 42, ap: 0.00022 };
          if (k % 2 === 0) F.embers(bx, by, bz, 2);
          if (k > 160 && k < 190) slow = 0.5;
        }
        document.documentElement.classList.toggle('cine', !!cam); document.documentElement.classList.toggle('ui', !cam); g.cine.ui = !cam;
      } else if (id === 'end') {
        if (k === 0) { F.clear(); F.clearDrops(); g.setDay(0.1); F.stand(0, 324.2, Math.PI); }
        const q = k / len;
        cam = { pos: [L(-2.2, -1.2, q), L(2.6, 3.4, q), L(329.5, 330.5, q)], look: [0, 1.6, 321], fov: 44, ap: 0.0002 };
      }
      if (cam) { const sub = id === 'boss' ? [g.B.x, P.y + 2.5, g.B.z] : id === 'chest' ? [window.C0.x, 0.6 + g.groundY(window.C0.x, window.C0.z), window.C0.z] : [P.x, P.y + 1.2, P.z]; cam.focus = Math.hypot(cam.pos[0] - sub[0], cam.pos[1] - sub[1], cam.pos[2] - sub[2]); }
      g.cine.cam = cam;
      // fades between shots, the title at the end
      const q = (sel) => document.querySelector('#cineov ' + sel);
      const into = k < 6 ? 1 - k / 6 : 0, outof = k > len - 6 ? (k - (len - 6)) / 6 : 0;
      q('.fade').style.opacity = f < 18 ? 1 - f / 18 : f > TOTAL - 20 ? (f - (TOTAL - 20)) / 20 : Math.max(id === 'fight' || id === 'boss' ? 0 : into * 0.9, outof * 0.9);
      const tk = id === 'end' ? C((k - 10) / 24) : 0;
      q('.shade').style.opacity = tk; q('.title').style.opacity = tk; q('.sub').style.opacity = id === 'end' ? C((k - 30) / 18) : 0; q('.sub2').style.opacity = id === 'end' ? C((k - 44) / 18) : 0;
      q('.title').style.transform = `scale(${1.08 - 0.08 * tk})`;
      g.step((1000 / 30) * slow);
    }, { id: s.id, k, len: s.len, f, TOTAL });
    if (f >= FROM && (f - FROM) % EVERY === 0) {
      await pg.screenshot({ path: `${out}/f${String(f).padStart(4, '0')}.jpg`, type: 'jpeg', quality: 93 });
      if (++shot % 30 === 0) console.log('frame', f);
    }
  }
  console.log('done', FROM, TO, 'total', TOTAL);
  await b.close();
})();
