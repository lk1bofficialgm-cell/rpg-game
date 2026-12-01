// Embervale cinematic v2: filmed entirely inside the game (no outside video). 1080x1920, lens blur, dusk light.
// usage: node film2.cjs <outdir> <from> <to> [every]    segments that can be shot on their own: 0-210, 210-540, 540-690, 690-900
const { chromium } = require('playwright');
const fs = require('fs');
const out = process.argv[2], FROM = +(process.argv[3] || 0), TO = +(process.argv[4] || 900), EVERY = +(process.argv[5] || 1);
const W = +(process.env.W || 1080), H = +(process.env.H || 1920);
fs.mkdirSync(out, { recursive: true });
(async () => {
  const b = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--ignore-gpu-blocklist'] });
  const pg = await b.newPage({ viewport: { width: W, height: H } });
  pg.on('pageerror', (e) => console.log('ERR', e.message));
  await pg.goto('http://localhost:5199/?debug');
  await pg.waitForFunction('window.game', null, { timeout: 120000 });
  await pg.evaluate(() => window.game.startGame());
  await pg.waitForTimeout(2500);
  await pg.keyboard.press('Escape'); await pg.keyboard.press('Enter');
  const names = ['elder', 'lysa', 'pip', 'bram', 'guard', 'wren', 'kaito', 'mira', 'juno', 'cultist', 'skeleton', 'boss', 'orc', 'archer', 'ghoul', 'imp'];
  await pg.waitForFunction((n) => n.every((x) => window.game.aiReady(x)) && ['wolf', 'spider', 'slime'].every((x) => window.game.beastReady(x)), names, { timeout: 240000 });
  for (const t of [1, 2, 0]) { await pg.evaluate((t) => window.game.setTier(t), t); await pg.waitForFunction((t) => window.game.heroTier === t, t, { timeout: 60000 }); }
  const START = FROM >= 690 ? 690 : FROM >= 540 ? 540 : FROM >= 210 ? 210 : 0;
  if (START > 0) { await pg.evaluate(() => window.game.setTier(2)); await pg.waitForFunction(() => window.game.heroTier === 2, null, { timeout: 60000 }); }
  await pg.addStyleTag({ content: `
    body * { visibility: hidden !important; } canvas#c, #cineov, #cineov * { visibility: visible !important; }
    #cineov { position: fixed; inset: 0; pointer-events: none; z-index: 99999; font-family: 'Marcellus SC', serif; color: #f6ead0; text-align: center; }
    #cineov .cap { position: absolute; left: 6%; right: 6%; bottom: 19%; font-size: ${Math.round(W * 0.064)}px; letter-spacing: 0.06em; text-shadow: 0 3px 18px #000, 0 0 4px #000; }
    #cineov .vig { position: absolute; inset: 0; background: radial-gradient(ellipse at 50% 46%, rgba(0,0,0,0) 45%, rgba(4,2,8,0.55) 100%); }
    #cineov .shade { position: absolute; inset: 0; background: radial-gradient(ellipse at 50% 45%, rgba(8,5,14,0.35), rgba(8,5,14,0.94)); }
    #cineov .title { position: absolute; left: 0; right: 0; top: 35%; font-size: ${Math.round(W * 0.155)}px; letter-spacing: 0.09em; color: #ffe2a6; text-shadow: 0 0 44px rgba(255,150,40,0.8), 0 5px 24px #000; }
    #cineov .sub { position: absolute; left: 0; right: 0; top: 47.5%; font-family: 'Alegreya Sans', sans-serif; font-weight: 700; font-size: ${Math.round(W * 0.052)}px; letter-spacing: 0.05em; }
    #cineov .fade { position: absolute; inset: 0; background: #000; }` });
  await pg.evaluate((START) => {
    const o = document.createElement('div'); o.id = 'cineov';
    o.innerHTML = '<div class="vig"></div><div class="shade" style="opacity:0"></div><div class="cap"></div><div class="title" style="opacity:0">EMBERVALE</div><div class="sub" style="opacity:0">Play free in your browser</div><div class="fade" style="opacity:1"></div>';
    document.body.append(o);
    const g = window.game;
    g.cine.manual = true;
    g.P.baseAtk = 30; g.P.maxMp = g.P.mp = 9999;
    g.setGrade(0.5, 1.1); g.setBloom(0.34);
    const clear = () => { for (const e of [...g.enemies]) { g.scene.remove(e.m.root); e.bar.remove(); } g.enemies.length = 0; };
    clear();
    for (const z of g.zones) z.max = 0;
    const F = window.F = {
      V: { x: 1, z: 80 }, B: { x: -27, z: 31 }, clear,
      ease: (k) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2), lerp: (a, b, k) => a + (b - a) * k, cl: (k) => Math.max(0, Math.min(1, k)),
      horde(list, cx, cz, r0, spread, face) {
        list.forEach((k, i) => { const a = face + (list.length > 1 ? i / (list.length - 1) - 0.5 : 0) * spread, r = r0 + (i % 3) * 1.6; let x = cx + Math.sin(a) * r, z = cz + Math.cos(a) * r; if (!g.walkable(x, z)) { x = cx + Math.sin(a) * 6; z = cz + Math.cos(a) * 6; } g.spawnAt(g.TYPES[k], x, z, g.zones[0], 'x'); });
        for (const e of g.enemies) if (e.state === 'wander') { e.state = 'chase'; e.t = 0; }
      },
      boss(x, z, scale) { g.spawnAt(g.TYPES.boneKnight, x, z, g.zones[0], 'x'); const e = g.enemies[g.enemies.length - 1]; e.m.root.scale.multiplyScalar(scale); e.base *= scale; return e; },
      embers(x, y, z, n) { for (let i = 0; i < n; i++) g.sparks.burst(x + (Math.random() - 0.5) * 7, y + Math.random() * 4, z + (Math.random() - 0.5) * 7, Math.random() < 0.5 ? '#ff9a3a' : '#ffd27a', 1, 0.7, 0.05, 1.8, 0, 0.9); },
    };
    if (START > 0) { g.P.x = F.B.x; g.P.z = F.B.z; g.P.face = 0; }
    for (let i = 0; i < 12; i++) g.step(33);
  }, START);
  const cap = (t) => pg.evaluate((t) => { document.querySelector('#cineov .cap').textContent = t; }, t);
  let shot = 0;
  for (let f = START; f < TO; f++) {
    // ---------- events ----------
    if (f === 0) await pg.evaluate(() => { const g = window.game, F = window.F; g.setDay(0.685); g.P.x = F.V.x; g.P.z = F.V.z; g.P.face = 0.3; const e = F.boss(F.B.x, F.B.z, 1.5); window.B0 = { x: e.x, z: e.z }; });
    if (f === 75) { await pg.evaluate(() => { const g = window.game, F = window.F; F.clear(); g.setDay(0.1); }); await cap('One young knight.'); }
    if (f === 118) await pg.evaluate(() => window.game.setTier(1));
    if (f === 162) await pg.evaluate(() => window.game.setTier(2));
    if (f === 200) await cap('');
    if (f === 210) { await pg.evaluate(() => { const g = window.game, F = window.F; F.clear(); g.setDay(0.6); g.P.x = F.B.x; g.P.z = F.B.z; g.P.face = 0; F.horde(['skeleton', 'goblin', 'orc', 'wolf', 'skeleton', 'ghoul', 'goblin', 'spider', 'skeleton'], F.B.x, F.B.z, 15, 1.3, 0); }); await cap('A world that wants him gone.'); }
    if (f === 292) await cap('');
    if (f === 400) await pg.evaluate(() => window.game.useSkill('whirl'));
    if (f === 470) await pg.evaluate(() => window.game.fire());
    if (f === 540) await pg.evaluate(() => { const g = window.game, F = window.F; F.clear(); g.setDay(0.63); g.P.x = F.B.x; g.P.z = F.B.z; F.horde(['skeleton', 'ghoul', 'goblin', 'orc', 'wolf', 'skeleton', 'imp', 'goblin', 'spider', 'skeleton'], g.P.x, g.P.z, 7.5, 5.6, 0); });
    if (f === 552) await pg.evaluate(() => window.game.useSkill('cry'));
    if (f === 575) await pg.evaluate(() => window.game.useSkill('whirl'));
    if (f === 626) await pg.evaluate(() => window.game.useSkill('charge'));
    if (f === 664) await pg.evaluate(() => window.game.useSkill('whirl'));
    if (f === 690) { await pg.evaluate(() => { const g = window.game, F = window.F; F.clear(); g.setDay(0.685); g.P.x = F.B.x; g.P.z = F.B.z; g.P.face = 0; const e = F.boss(g.P.x + 1.5, g.P.z + 10, 1.55); e.state = 'chase'; e.face = Math.PI; }); await cap('Will you stand?'); }
    if (f === 820) await cap('');
    // ---------- per frame ----------
    await pg.evaluate(({ f }) => {
      const g = window.game, F = window.F, P = g.P, L = F.lerp;
      P.hp = P.maxHp;
      if (f >= 296 && f < 690 && f % 11 === 0) g.attack();
      let pos, look, fov = 40, slow = 1, ap = 0.00022;
      const hy = P.y, dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);
      if (f < 75) { // 0: cold open on the boss, low angle, dusk, embers
        const e = g.enemies[0], k = f / 75;
        if (e) { e.x = window.B0.x; e.z = window.B0.z; e.state = 'wander'; e.wx = e.x; e.wz = e.z; e.t = 0; e.face = 0.25; }
        const bx = window.B0.x, bz = window.B0.z, by = g.groundY(bx, bz);
        if (f % 2 === 0) F.embers(bx, by, bz - 1, 2);
        pos = [bx + 0.9 - k * 0.5, by + 0.55, bz + L(5.2, 3.9, k)]; look = [bx, by + L(2.6, 3.5, k), bz]; fov = 36; ap = 0.0003;
      } else if (f < 210) { // 1: the hero, close orbit at dawn, armor upgrades
        const k = (f - 75) / 135, a = P.face - 0.8 + k * 1.25, r = L(3.9, 3.0, k);
        pos = [P.x + Math.sin(a) * r, hy + L(1.05, 1.5, k), P.z + Math.cos(a) * r]; look = [P.x, hy + L(1.2, 1.45, k), P.z]; fov = 34; ap = 0.0003;
      } else if (f < 296) { // 2: the horde charges, low and close
        const k = (f - 210) / 86;
        pos = [P.x + L(2.5, 1.2, k), hy + 0.5, P.z + L(5.5, 3.2, k)]; look = [P.x, hy + 1.3, P.z + 14]; fov = 44;
      } else if (f < 375) { // 3a: over the shoulder as they arrive
        const k = (f - 296) / 79, a = P.face + Math.PI + 0.5;
        pos = [P.x + Math.sin(a) * L(4.2, 3.4, k), hy + 2.0, P.z + Math.cos(a) * L(4.2, 3.4, k)]; look = [P.x + Math.sin(P.face) * 3, hy + 1.2, P.z + Math.cos(P.face) * 3]; fov = 46;
      } else if (f < 450) { // 3b: side tracking, whirlwind
        const k = (f - 375) / 75, a = 1.2 + k * 0.9, r = 6.2;
        pos = [P.x + Math.sin(a) * r, hy + 1.5, P.z + Math.cos(a) * r]; look = [P.x, hy + 1.1, P.z]; fov = 42;
      } else if (f < 540) { // 3c: low hero shot, slowed down, fireball
        const k = (f - 450) / 90, a = 0.4 + k * 0.8, r = 3.6; // a fixed sweep: the hero keeps turning to face new targets
        pos = [P.x + Math.sin(a) * r, hy + 0.6, P.z + Math.cos(a) * r]; look = [P.x, hy + 1.5, P.z]; fov = 38; slow = 0.45; ap = 0.0003;
      } else if (f < 615) { // 3d: wide crane over the surrounded hero
        const k = F.ease((f - 540) / 75), a = 2.4 + k * 0.8, r = L(7.5, 10.5, k);
        pos = [P.x + Math.sin(a) * r, hy + L(3.2, 7.0, k), P.z + Math.cos(a) * r]; look = [P.x, hy + 1.0, P.z]; fov = 46; ap = 0.00012;
      } else if (f < 690) { // 3e: chase cam for the charge, slow-mo finish
        const k = (f - 615) / 75, a = P.face + Math.PI - 0.35;
        pos = [P.x + Math.sin(a) * 4.6, hy + 1.7, P.z + Math.cos(a) * 4.6]; look = [P.x + Math.sin(P.face) * 2, hy + 1.2, P.z + Math.cos(P.face) * 2]; fov = 48;
        if (f > 664) slow = 0.4;
      } else { // 4 + 5: face-off with the boss from low behind the hero, then the title
        const e = g.enemies[0] || { x: P.x, z: P.z + 9, y: hy };
        const k = F.ease(F.cl((f - 690) / 170));
        const dx = e.x - P.x, dz = e.z - P.z, d = Math.hypot(dx, dz) || 1, ux = dx / d, uz = dz / d, sx = -uz, sz = ux;
        pos = [L(P.x - ux * 3.6 + sx * 1.3, P.x - ux * 1.2 + sx * 1.7, k), hy + L(1.3, 0.55, k), L(P.z - uz * 3.6 + sz * 1.3, P.z - uz * 1.2 + sz * 1.7, k)];
        look = [L(P.x, e.x, 0.75), hy + L(1.9, 3.1, k), L(P.z, e.z, 0.75)]; fov = L(44, 36, k); ap = 0.00016;
        if (f % 2 === 0) F.embers(e.x, hy, e.z, 2);
        if (d < 6.5) slow = 0.45;
      }
      // keep the subject sharp: focus on the hero, or on the boss in the boss shots
      const sub = f < 75 ? [window.B0.x, hy + 2.5, window.B0.z] : f >= 210 && f < 296 ? [P.x, hy + 1, P.z + 9] : f >= 690 ? (() => { const e = g.enemies[0]; return e ? [e.x, hy + 2.5, e.z] : [P.x, hy, P.z]; })() : [P.x, hy + 1.2, P.z];
      g.cine.cam = { pos, look, fov, focus: dist(pos, sub), ap };
      const q = (s) => document.querySelector('#cineov ' + s);
      const dip = (c) => (f >= c - 5 && f < c ? (f - (c - 6)) / 6 : f >= c && f < c + 7 ? 1 - (f - c) / 7 : 0);
      q('.fade').style.opacity = f < 14 ? 1 - f / 14 : Math.max(dip(75), dip(210), dip(690));
      const tk = F.cl((f - 838) / 24);
      q('.shade').style.opacity = tk; q('.title').style.opacity = tk; q('.sub').style.opacity = F.cl((f - 852) / 20);
      q('.title').style.transform = `scale(${1.1 - 0.1 * tk})`;
      g.step((1000 / 30) * slow);
    }, { f });
    if (f >= FROM && (f - FROM) % EVERY === 0) { await pg.screenshot({ path: `${out}/f${String(shot++).padStart(4, '0')}.jpg`, type: 'jpeg', quality: 94 }); if (shot % 30 === 0) console.log('frame', f); }
  }
  await b.close();
})();
