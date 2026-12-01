// How to use: run the game locally on port 5199 (npx vite --port 5199), then: node tools/film.cjs <outdir> [from] [to] [every]
// Films a 30 s vertical cinematic inside the real game: frames are stepped by hand, the camera is scripted.
// usage: node film.cjs <outdir> [from] [to] [every]   (frame numbers; "every" > 1 = quick preview)
const { chromium } = require('playwright');
const fs = require('fs');
const out = process.argv[2], FROM = +(process.argv[3] || 0), TO = +(process.argv[4] || 900), EVERY = +(process.argv[5] || 1);
const W = +(process.env.W || 1080), H = +(process.env.H || 1920), FPS = 30;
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
  // warm every armor tier so the power-up cuts are instant
  for (const t of [1, 2, 3, 0]) { await pg.evaluate((t) => window.game.setTier(t), t); await pg.waitForFunction((t) => window.game.heroTier === t, t, { timeout: 60000 }); }
  await pg.addStyleTag({ content: `
    body * { visibility: hidden !important; } canvas#c, #cineov, #cineov * { visibility: visible !important; }
    #cineov { position: fixed; inset: 0; pointer-events: none; z-index: 99999; font-family: 'Marcellus SC', serif; color: #f6ead0; text-align: center; }
    #cineov .cap { position: absolute; left: 6%; right: 6%; bottom: 17%; font-size: ${Math.round(W * 0.062)}px; letter-spacing: 0.06em; text-shadow: 0 3px 18px #000, 0 0 3px #000; }
    #cineov .shade { position: absolute; inset: 0; background: radial-gradient(ellipse at 50% 45%, rgba(8,5,14,0.25), rgba(8,5,14,0.92)); }
    #cineov .title { position: absolute; left: 0; right: 0; top: 33%; font-size: ${Math.round(W * 0.15)}px; letter-spacing: 0.1em; color: #ffe2a6; text-shadow: 0 0 40px rgba(255,150,40,0.75), 0 4px 22px #000; }
    #cineov .sub { position: absolute; left: 0; right: 0; top: 46%; font-family: 'Alegreya Sans', sans-serif; font-weight: 700; font-size: ${Math.round(W * 0.05)}px; letter-spacing: 0.04em; }
    #cineov .bar { position: absolute; left: 0; right: 0; height: 0; background: #000; } #cineov .fade { position: absolute; inset: 0; background: #000; }` });
  await pg.evaluate(() => {
    const o = document.createElement('div'); o.id = 'cineov';
    o.innerHTML = '<div class="shade" style="opacity:0"></div><div class="cap"></div><div class="title" style="opacity:0">EMBERVALE</div><div class="sub" style="opacity:0">Play free in your browser</div><div class="fade" style="opacity:1"></div>';
    document.body.append(o);
    const g = window.game;
    g.cine.manual = true;
    g.P.baseAtk = 34; g.P.maxMp = g.P.mp = 9999;
    for (const e of [...g.enemies]) { g.scene.remove(e.m.root); e.bar.remove(); } g.enemies.length = 0;
    for (const z of g.zones) z.max = 0; // nothing wanders in on its own
    window.F = {
      V: { x: 1, z: 80 }, B: { x: -34, z: 46 },
      ease: (k) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2), lerp: (a, b, k) => a + (b - a) * k,
      horde(list, cx, cz, r0, spread, face) {
        list.forEach((k, i) => { const a = face + (i / (list.length - 1) - 0.5) * spread, r = r0 + (i % 3) * 1.4; g.spawnAt(g.TYPES[k], cx + Math.sin(a) * r, cz + Math.cos(a) * r, g.zones[0], 'x'); });
        for (const e of g.enemies) if (e.state === 'wander') { e.state = 'chase'; e.t = 0; }
      },
    };
  });
  const cap = (t) => pg.evaluate((t) => { document.querySelector('#cineov .cap').textContent = t; }, t);
  let shot = 0;
  const START = FROM >= 720 ? 720 : FROM >= 270 ? 270 : 0; // shots after a hard cut can be filmed on their own
  if (START > 0) {
    await pg.evaluate(() => window.game.setTier(3)); await pg.waitForFunction(() => window.game.heroTier === 3, null, { timeout: 60000 });
    await pg.evaluate(() => { const g = window.game, F = window.F; g.P.x = F.B.x; g.P.z = F.B.z; g.P.face = Math.PI; document.querySelector('#cineov .fade').style.opacity = 0; for (let i = 0; i < 20; i++) g.step(33); });
  }
  for (let f = START; f < TO; f++) {
    const t = f / FPS;
    // ---------- events (run even on frames we don't save, so a preview matches the final) ----------
    if (f === 0) { await pg.evaluate(() => { const g = window.game, F = window.F; g.setDay(0.07); g.P.x = F.V.x; g.P.z = F.V.z; g.P.face = 0.5; }); await cap(''); }
    if (f === 30) await cap('A quiet village.');
    if (f === 135) await cap('');
    if (f === 150) { await pg.evaluate(() => { window.game.setDay(0.13); window.game.P.face = 0.2; }); await cap('One young knight.'); }
    if (f === 176) await pg.evaluate(() => window.game.setTier(1));
    if (f === 206) await pg.evaluate(() => window.game.setTier(2));
    if (f === 236) await pg.evaluate(() => window.game.setTier(3));
    if (f === 262) await cap('');
    if (f === 270) { await pg.evaluate(() => { const g = window.game, F = window.F; g.setDay(0.58); g.P.x = F.B.x; g.P.z = F.B.z; g.P.face = Math.PI; F.horde(['skeleton', 'goblin', 'wolf', 'orc', 'skeleton', 'ghoul', 'spider', 'goblin', 'goblinArcher'], F.B.x, F.B.z, 13.5, 1.5, Math.PI); }); await cap('And everything that wants him gone.'); }
    if (f === 380) await cap('');
    if (f === 520) await pg.evaluate(() => { const g = window.game, F = window.F; F.horde(['skeleton', 'ghoul', 'goblin', 'imp', 'wolf'], g.P.x, g.P.z, 10, 5.5, g.P.face); });
    if (f === 465) await pg.evaluate(() => window.game.useSkill('whirl'));
    if (f === 545) await pg.evaluate(() => window.game.fire());
    if (f === 585) await pg.evaluate(() => window.game.useSkill('cry'));
    if (f === 630) await pg.evaluate(() => window.game.useSkill('charge'));
    if (f === 675) await pg.evaluate(() => window.game.useSkill('whirl'));
    if (f === 706) await pg.evaluate(() => { const g = window.game; for (const e of [...g.enemies]) if (e.state !== 'dead') g.killEnemy(e); });
    if (f === 720) { await pg.evaluate(() => { const g = window.game; g.setDay(0.685); for (const e of [...g.enemies]) { g.scene.remove(e.m.root); e.bar.remove(); } g.enemies.length = 0; g.P.face = Math.PI; g.spawnAt(g.TYPES.boneKnight, g.P.x, g.P.z - 8.5, g.zones[0], 'x'); const e = g.enemies[0]; e.state = 'chase'; e.face = 0; e.m.root.scale.multiplyScalar(1.35); e.base *= 1.35; }); await cap('Will you stand?'); }
    if (f === 835) await cap('');
    // ---------- per-frame: hero input, camera, overlay ----------
    await pg.evaluate(({ f, t }) => {
      const g = window.game, F = window.F, P = g.P, L = F.lerp;
      P.hp = P.maxHp;
      if (f >= 372 && f < 706 && f % 11 === 0) g.attack();
      let pos, look, fov = 42, slow = 1;
      const hy = P.y;
      if (f < 150) { // A: crane down over the village to the hero
        const k = F.ease(f / 150);
        pos = [L(P.x + 9, P.x + 2.6, k), L(hy + 30, hy + 2.0, k), L(P.z + 30, P.z + 6.2, k)];
        look = [P.x, L(hy + 5, hy + 1.45, k), L(P.z - 8, P.z, k)]; fov = L(50, 40, k);
      } else if (f < 270) { // B: slow orbit close on the hero while his armor upgrades
        const k = (f - 150) / 120, a = P.face - 0.75 + k * 1.3, r = L(4.3, 3.3, k);
        pos = [P.x + Math.sin(a) * r, hy + L(1.0, 1.5, k), P.z + Math.cos(a) * r]; look = [P.x, hy + 1.3, P.z]; fov = 36;
      } else if (f < 372) { // C: over the shoulder as the horde charges in
        const k = (f - 270) / 102, a = P.face + Math.PI + 0.42;
        pos = [P.x + Math.sin(a) * L(4.6, 3.6, k), hy + L(2.3, 1.9, k), P.z + Math.cos(a) * L(4.6, 3.6, k)];
        look = [P.x + Math.sin(P.face) * 7, hy + 1.1, P.z + Math.cos(P.face) * 7]; fov = L(48, 42, k);
      } else if (f < 525) { // D1: orbit the fight
        const k = (f - 372) / 153, a = 0.6 + k * 2.2, r = L(7.8, 6.6, k);
        pos = [P.x + Math.sin(a) * r, hy + L(3.6, 2.8, k), P.z + Math.cos(a) * r]; look = [P.x, hy + 1.1, P.z]; fov = 44;
      } else if (f < 615) { // D2: low hero shot, slowed down
        const k = (f - 525) / 90, a = 2.9 + k * 0.9, r = 4.1;
        pos = [P.x + Math.sin(a) * r, hy + 0.75, P.z + Math.cos(a) * r]; look = [P.x, hy + 1.45, P.z]; fov = 40; slow = 0.5;
      } else if (f < 720) { // D3: crane up and away over the battlefield
        const k = F.ease((f - 615) / 105), a = 3.9 + k * 0.9, r = L(6.5, 11.5, k);
        pos = [P.x + Math.sin(a) * r, hy + L(2.6, 8.5, k), P.z + Math.cos(a) * r]; look = [P.x, hy + 1.0, P.z]; fov = 46;
      } else { // E + F: the boss, from low behind the hero, pushing in
        const e = g.enemies[0] || { x: P.x, z: P.z - 8, y: hy };
        const k = F.ease(Math.min(1, (f - 720) / 150));
        const dx = e.x - P.x, dz = e.z - P.z, d = Math.hypot(dx, dz) || 1, ux = dx / d, uz = dz / d;
        const sx = -uz, sz = ux; // sideways
        pos = [L(P.x - ux * 3.4 + sx * 1.5, P.x + ux * 0.6 + sx * 1.9, k), hy + L(1.5, 0.7, k), L(P.z - uz * 3.4 + sz * 1.5, P.z + uz * 0.6 + sz * 1.9, k)];
        look = [e.x, e.y + L(2.2, 2.9, k), e.z]; fov = L(46, 38, k);
        if (f > 760) slow = 0.55;
      }
      g.cine.cam = { pos, look, fov };
      const q = (s) => document.querySelector('#cineov ' + s);
      q('.fade').style.opacity = f < 24 ? 1 - f / 24 : f >= 264 && f < 270 ? (f - 263) / 6 : f >= 270 && f < 278 ? 1 - (f - 270) / 8 : f >= 714 && f < 720 ? (f - 713) / 6 : f >= 720 && f < 728 ? 1 - (f - 720) / 8 : 0;
      const tk = Math.max(0, Math.min(1, (f - 842) / 26));
      q('.shade').style.opacity = tk; q('.title').style.opacity = tk; q('.sub').style.opacity = Math.max(0, Math.min(1, (f - 858) / 22));
      q('.title').style.transform = `scale(${1.12 - 0.12 * tk})`;
      g.step((1000 / 30) * slow);
    }, { f, t });
    if (f >= FROM && (f - FROM) % EVERY === 0) { await pg.screenshot({ path: `${out}/f${String(shot++).padStart(4, '0')}.jpg`, type: 'jpeg', quality: 93 }); if (shot % 30 === 0) console.log('frame', f); }
  }
  await b.close();
})();
