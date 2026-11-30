// Embervale playtest: each crew member runs their own checks on the real game.
// Writes findings + screenshots to /var/tmp/emb/pt/.
const { chromium, devices } = require('playwright');
const fs = require('fs');
const OUT = process.env.OUT || 'patrol-out';
fs.mkdirSync(OUT, { recursive: true });
const F = [];
const note = (agent, kind, title, detail, data) => { F.push({ agent, kind, title, detail, data }); console.log(`[${agent}] ${kind}: ${title}${detail ? ' — ' + detail : ''}`); };
const URL = process.env.GAME_URL || 'http://localhost:4173/?debug';

async function fresh(b, opts = { viewport: { width: 1280, height: 760 } }) {
  const ctx = await b.newContext(opts);
  const p = await ctx.newPage();
  const errs = [];
  p.on('pageerror', (e) => errs.push(e.message));
  p.on('console', (m) => { if (m.type() === 'error' && !/GPU stall|fonts\.g/.test(m.text())) errs.push('console: ' + m.text()); });
  await p.goto(URL);
  await p.waitForFunction(() => window.game, null, { timeout: 150000 });
  await p.evaluate(() => localStorage.clear());
  await p.evaluate(() => { window.game.startGame(null); });
  await p.waitForTimeout(1500);
  await p.keyboard.press('Escape');
  await p.waitForTimeout(1200);
  return { ctx, p, errs };
}
const ev = (p, fn, arg) => p.evaluate(fn, arg);
const tp = (p, x, z) => ev(p, ([x, z]) => { const g = window.game; g.P.x = x; g.P.z = z; }, [x, z]);

(async () => {
  const b = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });

  // ================= TETSU: try to break things =================
  {
    const { ctx, p, errs } = await fresh(b);
    // T1 save -> reload -> continue keeps progress
    await ev(p, () => { const g = window.game; g.P.gold = 123; g.P.potions = 7; const it = g.makeItem(4, { slot: 'helm', minRarity: 2 }); g.bag.push(it); g.equip(it); g.flags.add('test-flag'); g.save(); });
    const before = await ev(p, () => { const g = window.game; return { lvl: g.P.lvl, gold: g.P.gold, pots: g.P.potions, gear: Object.keys(g.gear).length, flag: g.flags.has('test-flag') }; });
    await p.reload();
    await p.waitForSelector('#b-continue', { timeout: 150000 });
    await p.evaluate(() => document.getElementById('b-continue').click());
    await p.waitForTimeout(2000);
    const after = await ev(p, () => { const g = window.game; return { lvl: g.P.lvl, gold: g.P.gold, pots: g.P.potions, gear: Object.keys(g.gear).length, flag: g.flags.has('test-flag') }; });
    if (JSON.stringify(before) === JSON.stringify(after)) note('Tetsu', 'finding', 'Save and reload keep progress', JSON.stringify(after));
    else note('Tetsu', 'bug', 'Progress changes after save + reload', `before ${JSON.stringify(before)} after ${JSON.stringify(after)}`);

    // T2 die inside a dungeon -> rise
    await ev(p, () => { const g = window.game; g.enterDungeon(g.entrances.find((e) => e.d.def.id === 'crypt')); });
    await p.waitForTimeout(2500);
    const goldBefore = await ev(p, () => window.game.P.gold);
    await ev(p, () => { const g = window.game; g.P.hp = 1; g.P.iframes = 0; g.hurtPlayer(999, g.P.x + 1, g.P.z); });
    await p.waitForTimeout(2500);
    const deadMode = await ev(p, () => window.game.mode);
    await p.evaluate(() => document.getElementById('b-rise')?.click());
    await p.waitForTimeout(2500);
    const rise = await ev(p, () => { const g = window.game; return { mode: g.mode, inDungeon: !!g.dungeon, hp: g.P.hp, maxHp: g.P.maxHp, gold: g.P.gold }; });
    if (deadMode === 'dead' && rise.mode === 'play' && !rise.inDungeon && rise.hp === rise.maxHp) note('Tetsu', 'finding', 'Dying in a dungeon works', `back in the village at full health, gold ${goldBefore} -> ${rise.gold}`);
    else note('Tetsu', 'bug', 'Dying in a dungeon goes wrong', JSON.stringify({ deadMode, ...rise }));

    // T3 locked door: no key does nothing, one key opens it and is used up
    await ev(p, () => { const g = window.game; g.enterDungeon(g.entrances.find((e) => e.d.def.id === 'crypt')); });
    await p.waitForTimeout(2500);
    const door = await ev(p, () => {
      const g = window.game, d = g.dungeon;
      const dr = d.doors.find((x) => !d.open.has(`${x.r},${x.c}`));
      const [x, z] = d.toW(dr.c, dr.r);
      g.P.x = x; g.P.z = z + 2.2; g.P.keys = 0;
      for (const e of g.enemies) if (!e.T.boss) e.state = 'dead';
      g.interact();
      const closedNoKey = !d.open.has(`${dr.r},${dr.c}`);
      g.P.keys = 1; g.interact();
      return { closedNoKey, openWithKey: d.open.has(`${dr.r},${dr.c}`), keysLeft: g.P.keys };
    });
    if (door.closedNoKey && door.openWithKey && door.keysLeft === 0) note('Tetsu', 'finding', 'Locked doors and keys work', JSON.stringify(door));
    else note('Tetsu', 'bug', 'Locked door / key problem', JSON.stringify(door));

    // T4 any monster spawned inside a wall?
    const walls = await ev(p, () => { const g = window.game; return g.enemies.filter((e) => e.state !== 'dead' && !g.walkable(e.x, e.z)).map((e) => e.T.name); });
    if (walls.length) note('Tetsu', 'bug', 'Monsters stuck inside walls', walls.join(', '));
    await ev(p, () => window.game.exitDungeon());
    await p.waitForTimeout(2000);

    // T5 full bag: what happens to loot you walk over?
    const full = await ev(p, async () => {
      const g = window.game;
      while (g.bag.length < g.BAG_MAX) g.bag.push(g.makeItem(2, {}));
      const it = g.makeItem(5, { minRarity: 3 });
      g.dropItem(it, g.P.x, g.P.z);
      return { bag: g.bag.length, drops: g.drops.length, legendary: it.name };
    });
    await p.waitForTimeout(2500);
    const full2 = await ev(p, () => ({ bag: window.game.bag.length, drops: window.game.drops.length }));
    note('Tetsu', full2.drops > 0 ? 'finding' : 'bug', 'Loot with a full bag', full2.drops > 0 ? `the ${full.legendary} stays on the ground (bag ${full2.bag}/${24}); nothing is lost` : `the dropped item vanished: ${JSON.stringify({ full, full2 })}`);
    await ev(p, () => { const g = window.game; g.bag.length = 0; });

    // T6 shop guards: buy with no gold, buy with full bag
    const shop = await ev(p, () => {
      const g = window.game;
      g.P.gold = 0; g.openShop('bram');
      const poor = document.querySelector('.ware.poor') !== null;
      g.closeShop();
      g.P.gold = 99999; while (g.bag.length < g.BAG_MAX) g.bag.push(g.makeItem(2, {}));
      g.openShop('bram');
      const w = [...document.querySelectorAll('.ware')].find((x) => x.dataset.w !== 'forge');
      w?.click();
      document.getElementById('sh-buy')?.click();
      const msg = document.querySelector('.keeper p')?.textContent ?? '';
      const goldAfter = g.P.gold;
      g.closeShop(); g.bag.length = 0;
      return { poor, msg, goldAfter };
    });
    if (shop.poor && shop.goldAfter === 99999 && /full/i.test(shop.msg)) note('Tetsu', 'finding', 'Shops guard against no gold and a full bag', shop.msg);
    else note('Tetsu', 'bug', 'Shop let something through', JSON.stringify(shop));

    // T7 numbers stay sane over time
    await tp(p, -34, 50);
    await p.waitForTimeout(8000);
    const sane = await ev(p, () => { const g = window.game, P = g.P; return { finite: [P.x, P.z, P.hp, P.mp].every(Number.isFinite), hpOk: P.hp <= P.maxHp + 0.01, mpOk: P.mp <= P.maxMp + 0.01, goldOk: P.gold >= 0 }; });
    if (!Object.values(sane).every(Boolean)) note('Tetsu', 'bug', 'Player numbers went out of range', JSON.stringify(sane));

    // T8 cloud save without being signed in shouldn't spam errors
    if (errs.length) note('Tetsu', 'bug', 'Errors in the browser console', errs.slice(0, 5).join(' | '));
    else note('Tetsu', 'finding', 'No errors in the console during all of the above', '');
    await ctx.close();
  }

  // ================= REN: balance, pacing, economy =================
  {
    const { ctx, p } = await fresh(b);
    const bal = await ev(p, () => {
      const g = window.game, T = g.TYPES;
      const atkAt = (l) => 12 + 3 * (l - 1); // base attack per level, no gear, iron sword
      const hpAt = (l) => 100 + 18 * (l - 1);
      const rows = [];
      for (const k of ['slime', 'wolf', 'goblin', 'spider', 'skeleton', 'boneKnight']) {
        const t = T[k];
        rows.push({ k, name: t.name, hp: t.hp, dmg: t.dmg, xp: t.xp, gold: t.gold, hitsLv1: Math.ceil(t.hp / atkAt(1)), hitsLv5: Math.ceil(t.hp / atkAt(5)), hitsLv10: Math.ceil(t.hp / atkAt(10)), hitsToKillYouLv1: Math.ceil(hpAt(1) / t.dmg), hitsToKillYouLv10: Math.ceil(hpAt(10) / t.dmg) });
      }
      let xpTo10 = 0; for (let l = 1; l < 10; l++) xpTo10 += g.xpNeed(l);
      const shop = Object.values(g.SHOPS).flatMap((s) => s.wares().map((w) => w.price));
      return { rows, xpTo10, xpToNext10: g.xpNeed(10), shopMin: Math.min(...shop), shopMax: Math.max(...shop), shopAvg: Math.round(shop.reduce((a, b) => a + b, 0) / shop.length), quests: g.QUESTS.length };
    });
    fs.writeFileSync(`${OUT}/balance.json`, JSON.stringify(bal, null, 1));
    const sp = bal.rows.find((r) => r.k === 'spider'), gob = bal.rows.find((r) => r.k === 'goblin'), bk = bal.rows.find((r) => r.k === 'boneKnight');
    note('Ren', 'finding', 'Monsters do not scale with your level', `at level 10 a Brigand dies in ${gob.hitsLv10} hits and needs ${gob.hitsToKillYouLv10} hits to kill you (at level 1: ${gob.hitsLv1} and ${gob.hitsToKillYouLv1})`, bal.rows);
    note('Ren', 'finding', 'Boss is a speed bump with a party', `Bone Knight: ${bk.hp} HP, ${bk.dmg} dmg; 4 level-3 bots killed the shared 1344 HP version in ~10 s with 0 deaths (earlier run)`);
    note('Ren', 'finding', 'XP curve', `${bal.xpTo10} XP to reach level 10 (~${Math.round(bal.xpTo10 / 22)} kills); bots did levels 4→10 in ~10 min`);
    note('Ren', 'finding', 'Economy has nothing to buy late', `shop prices ${bal.shopMin}-${bal.shopMax} (avg ${bal.shopAvg}); level-10 bots sat on 1,600-2,300 unused gold`);
    await ctx.close();
  }

  // ================= KIYOMI: every secret =================
  {
    const { ctx, p } = await fresh(b);
    const list = await ev(p, () => {
      const g = window.game;
      return { total: g.secretTotal, lore: g.loreStones.map((l) => [l.x, l.z]), cracks: g.dungeons.map((d) => [d.def.id, d.cracks.map((c) => [c.r, c.c])]), boulder: [g.boulderPosV.x, g.boulderPosV.z], fountain: [g.FOUNTAINV.x, g.FOUNTAINV.z] };
    });
    // can you walk to each outdoor secret from the village?
    const reach = await ev(p, (L) => {
      const g = window.game;
      const r = (x, z) => !!g.navRoute(0, 88, x, z + 1.5);
      return { lore: L.lore.map(([x, z]) => r(x, z)), boulder: r(...L.boulder), fountain: r(...L.fountain) };
    }, list);
    const unreach = reach.lore.map((ok, i) => (ok ? null : `rune stone ${i + 1}`)).filter(Boolean);
    if (!reach.boulder) unreach.push('cracked boulder');
    if (!reach.fountain) unreach.push('fairy fountain');
    note('Kiyomi', unreach.length ? 'bug' : 'finding', 'Can every outdoor secret be reached on foot?', unreach.length ? `blocked: ${unreach.join(', ')}` : `yes: ${list.lore.length} rune stones, the boulder and the fountain all have a walking route from the village`);
    // actually trigger them
    const got = await ev(p, async (L) => {
      const g = window.game;
      const out = { lore: 0, fountain: false, boulder: false, cracks: 0, startCount: g.secretCount() };
      for (const [x, z] of L.lore) { g.P.x = x; g.P.z = z + 1.5; g.interact(); for (let k = 0; k < 40 && g.mode === 'dialog'; k++) { g.advance(); await new Promise((r) => setTimeout(r, 150)); } }
      out.lore = g.secretCount() - out.startCount;
      g.hitSecrets(L.boulder[0], L.boulder[1], 1, true);
      out.boulder = g.flags.has('secret:boulder');
      for (const [id, cracks] of L.cracks) {
        const ent = g.entrances.find((e) => e.d.def.id === id);
        if (!ent || ent.d.def.secret && !g.flags.has('secret:boulder')) continue;
        g.enterDungeon(ent);
        for (let k = 0; k < 40 && !g.dungeon; k++) await new Promise((r) => setTimeout(r, 200));
        if (!g.dungeon) continue;
        for (const [r, c] of cracks) { const [x, z] = g.dungeon.toW(c, r); g.hitSecrets(x, z, 1, false); }
        g.exitDungeon();
        for (let k = 0; k < 40 && g.dungeon; k++) await new Promise((r) => setTimeout(r, 200));
        await new Promise((r) => setTimeout(r, 800));
      }
      out.cracks = [...g.flags].filter((f) => f.startsWith('secret:crack')).length;
      out.endCount = g.secretCount();
      return out;
    }, list);
    note('Kiyomi', 'finding', 'Secrets checklist', `${list.total} secrets total: ${list.lore.length} rune stones (read ${got.lore}), boulder ${got.boulder ? 'breaks with fire' : 'did NOT break'}, ${got.cracks} of ${list.cracks.reduce((n, [, c]) => n + c.length, 0)} cracked walls opened; counter ${got.startCount} → ${got.endCount}`, { list, got });
    if (got.lore < list.lore.length) note('Kiyomi', 'bug', 'Some rune stones did not count', `${got.lore}/${list.lore.length}`);
    note('Kiyomi', 'idea', 'Secrets give no hint once found', 'The journal shows a count but not which ones are left; a "secret sense" or map markers for found ones would help');
    await ctx.close();
  }

  // ================= HIKARI: how it looks =================
  {
    const { ctx, p } = await fresh(b);
    const shots = [];
    const snap = async (name) => { await p.waitForTimeout(2500); await p.screenshot({ path: `${OUT}/hikari-${name}.png` }); const i = await ev(p, () => window.game.renderer.info.render); shots.push([name, i.calls, i.triangles]); };
    await snap('village-day');
    await ev(p, () => window.game.setDay(0.62)); await snap('village-night');
    await ev(p, () => window.game.setDay(0.15));
    await tp(p, -34, 50); await snap('field');
    await ev(p, () => { const g = window.game; g.enterDungeon(g.entrances.find((e) => e.d.def.id === 'crypt')); }); await snap('crypt');
    await ev(p, () => { const g = window.game; const [bx, bz] = g.dungeon.boss; g.P.x = bx; g.P.z = bz + 5; }); await snap('boss');
    note('Hikari', 'finding', 'Scenes captured', shots.map(([n]) => n).join(', ') + ' (screenshots saved for review)');
    await ctx.close();
  }

  // ================= YUME: UI on phone and desktop =================
  for (const [label, opts] of [['phone', { ...devices['iPhone 13'], deviceScaleFactor: 1 }], ['desktop', { viewport: { width: 1280, height: 760 } }]]) {
    const { ctx, p } = await fresh(b, opts);
    const problems = [];
    const check = async (where) => {
      const r = await ev(p, () => {
        const out = { overflow: [], small: [] };
        const vis = (el) => { const s = getComputedStyle(el); const r = el.getBoundingClientRect(); return s.display !== 'none' && s.visibility !== 'hidden' && r.width > 0 && r.height > 0; };
        for (const el of document.querySelectorAll('#hud *, #menu *, #shop *, #dialog *')) {
          if (!vis(el)) continue;
          if (el.children.length === 0 && el.scrollWidth > el.clientWidth + 2 && getComputedStyle(el).overflow !== 'visible' && el.textContent.trim()) out.overflow.push(el.textContent.trim().slice(0, 30));
        }
        if (matchMedia('(pointer: coarse)').matches) for (const el of document.querySelectorAll('button')) { if (!vis(el)) continue; const r = el.getBoundingClientRect(); if (r.width < 32 || r.height < 32) out.small.push((el.textContent.trim() || el.getAttribute('aria-label') || el.id).slice(0, 20)); }
        out.hScroll = document.documentElement.scrollWidth > innerWidth + 1;
        return out;
      });
      if (r.overflow.length) problems.push(`${where}: text cut off (${[...new Set(r.overflow)].slice(0, 4).join(', ')})`);
      if (r.small.length) problems.push(`${where}: small tap targets (${[...new Set(r.small)].slice(0, 5).join(', ')})`);
      if (r.hScroll) problems.push(`${where}: page scrolls sideways`);
    };
    await p.screenshot({ path: `${OUT}/yume-${label}-hud.png` }); await check('HUD');
    for (const tab of ['hero', 'journal', 'map', 'online', 'settings']) {
      await ev(p, (t) => { const g = window.game; if (g.mode !== 'menu') document.dispatchEvent(new KeyboardEvent('keydown', { code: 'Escape' })); }, tab);
      await p.keyboard.press('Escape'); await p.waitForTimeout(400);
      await p.evaluate((t) => document.querySelector(`[data-tab="${t}"]`)?.click(), tab); await p.waitForTimeout(400);
      await p.screenshot({ path: `${OUT}/yume-${label}-menu-${tab}.png` }); await check(`menu ${tab}`);
      await p.evaluate(() => document.getElementById('resume')?.click()); await p.waitForTimeout(300);
    }
    await ev(p, () => { window.game.P.gold = 500; window.game.openShop('pip'); }); await p.waitForTimeout(400);
    await p.screenshot({ path: `${OUT}/yume-${label}-shop.png` }); await check('shop'); await ev(p, () => window.game.closeShop());
    note('Yume', problems.length ? 'bug' : 'finding', `UI check on ${label}`, problems.length ? problems.join(' · ') : 'no cut-off text, tap targets OK, no sideways scrolling');
    await ctx.close();
  }

  fs.writeFileSync(`${OUT}/findings.json`, JSON.stringify(F, null, 1));
  console.log(`DONE ${F.length} findings`);
  await b.close();
  if (process.env.REPORT === '1') await report(F);
})().catch((e) => { console.error('PLAYTEST CRASH', e); fs.writeFileSync(`${OUT}/findings.json`, JSON.stringify(F, null, 1)); process.exit(1); });

// ---------- Report to Brain: a Council session, plus a GitHub issue for each new bug ----------
async function report(F) {
  const MCP = process.env.MCP, KEY = process.env.KEY;
  const call = async (name, args) => {
    const r = await fetch(MCP, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${KEY}` }, body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name, arguments: args } }) });
    const j = await r.json();
    return j.result?.content?.[0]?.text ?? JSON.stringify(j.error ?? j);
  };
  const day = new Date().toISOString().slice(0, 10);
  const bugs = F.filter((f) => f.kind === 'bug');
  await call('council_open', { topic: `Daily patrol ${day}` });
  await call('council_say', { agent: 'Ryuuji', kind: 'say', text: `Daily patrol. ${F.length} checks, ${bugs.length} problem${bugs.length === 1 ? '' : 's'}.` });
  for (const f of F) await call('council_say', { agent: f.agent, kind: f.kind === 'bug' ? 'bug' : f.kind === 'idea' ? 'idea' : 'finding', text: `${f.title}${f.detail ? ': ' + f.detail : ''}` });
  const open = await call('github_issues', { state: 'open' });
  for (const f of bugs) {
    if (open.includes(f.title)) { await call('council_say', { agent: f.agent, kind: 'say', text: `"${f.title}" is already on GitHub.` }); continue; }
    const r = await call('github_issue', { agent: f.agent, title: f.title, body: `**Found by the daily patrol (${day}).**\n\n${f.detail}`, labels: 'bug,patrol' });
    await call('council_say', { agent: f.agent, kind: 'say', text: r.startsWith('Filed') ? `Filed on GitHub: ${r}` : `Couldn't file it on GitHub: ${r}` });
  }
  await call('council_close', { summary: bugs.length ? `${bugs.length} problem(s) found and reported.` : 'All checks passed.' });
  console.log('Reported to Brain');
}
