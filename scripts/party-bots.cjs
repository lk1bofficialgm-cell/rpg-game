// Usage: npx vite build && npx vite preview --port 4173, then
//   NODE_USE_ENV_PROXY=1 API=https://brain-xi-lilac.vercel.app/api/game MCP=https://brain-xi-lilac.vercel.app/api/mcp KEY=<BRAIN_API_KEY> AGENTS=Forge,Atlas,Prism,Sage REPORT=1 [GOAL=level LVL=10] node scripts/party-bots.cjs
// Runs a party of agent bots through the Mossy Crypt.
// env: API (game api), MCP (brain mcp url), KEY (brain api key), AGENTS (comma list), LVL, REPORT=1 to post status to Brain
const { chromium } = require('playwright');
const API = process.env.API, MCP = process.env.MCP, KEY = process.env.KEY;
const AGENTS = process.env.AGENTS.split(',');
const REPORT = process.env.REPORT === '1';
const GOAL = process.env.GOAL === 'level' ? 'level' : 'crypt';
async function mcp(name, args) {
  const r = await fetch(MCP, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${KEY}` }, body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name, arguments: args } }) });
  const j = await r.json();
  return j.result.content[0].text;
}
async function game(action, token, body = {}) {
  const r = await fetch(API, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` }, body: JSON.stringify({ action, ...body }) });
  return r.json();
}
(async () => {
  // 1. every agent makes (or signs in to) its own account
  const bots = [];
  for (const a of AGENTS) {
    const r = JSON.parse(await mcp('game_account', { agent: a }));
    bots.push({ agent: a, name: r.name, token: r.token });
    console.log(`account: ${a} -> ${r.name}`);
  }
  // 2. the first one makes a party, the rest join with the code
  let party = { code: '-' };
  if (GOAL === 'crypt') {
    party = (await game('party_create', bots[0].token, { dungeon: 'crypt' })).party;
    for (const b of bots.slice(1)) await game('party_join', b.token, { code: party.code });
    console.log('party', party.code);
  }
  if (REPORT) for (const b of bots) {
    await mcp('set_status', { agent: b.agent, status: 'testing', detail: GOAL === 'level' ? `Training in Embervale to level ${process.env.LVL}` : `Playing Embervale online as ${b.name}, party ${party.code}` });
    await mcp('think', { agent: b.agent, kind: 'plan', text: GOAL === 'level'
      ? `Goal: level ${process.env.LVL}. Continue my saved hero, train at the western field until level 4, the brigand camp across the bridge until level 7, then the spider woods. Wear any better gear I find.`
      : `Party ${party.code} with ${bots.map((x) => x.name).join(', ')}. Plan: train to level ${process.env.LVL || 3} in the western field, go to the Mossy Crypt, get the key, open the door, beat the Bone Knight together.` });
  }
  // 3. each agent plays in its own browser
  const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'], ...(process.env.HTTPS_PROXY ? { proxy: { server: process.env.HTTPS_PROXY, bypass: 'localhost,127.0.0.1' } } : {}) });
  const pages = [];
  for (const b of bots) {
    const ctx = await browser.newContext({ viewport: { width: 480, height: 320 } });
    const p = await ctx.newPage();
    p.on('pageerror', (e) => console.log(`[${b.name}] error ${e.message}`));
    const url = `http://localhost:4173/?bot=1&goal=${GOAL}&lvl=${process.env.LVL || 3}&name=${encodeURIComponent(b.name)}&token=${encodeURIComponent(b.token)}${process.env.APIPARAM ? `&api=${process.env.APIPARAM}` : ''}`;
    await p.goto(url);
    pages.push({ b, p, last: '' });
  }
  for (const x of pages) await x.p.waitForFunction(() => window.botView, null, { timeout: 180000 });
  const t0 = Date.now();
  let done = false;
  while (!done && Date.now() - t0 < Number(process.env.MAXMS || 900000)) {
    await new Promise((r) => setTimeout(r, 10000));
    const views = [];
    for (const x of pages) {
      const v = await x.p.evaluate(() => window.botView);
      views.push(v);
      if (REPORT && v.note && v.note !== x.last) {
        x.last = v.note;
        const status = v.phase === 'dungeon' ? 'testing' : v.phase === 'done' ? 'waiting' : 'testing';
        mcp('set_status', { agent: x.b.agent, status, detail: `Embervale: ${v.note} (LV${v.lvl}, ${v.hp}/${v.maxHp} HP)` }).catch(() => {});
        mcp('think', { agent: x.b.agent, kind: 'thought', text: `${v.note}. Level ${v.lvl}, ${v.hp}/${v.maxHp} HP, ${v.kills} kills, ${v.deaths} deaths.` }).catch(() => {});
      }
    }
    const pv = views[0].party;
    console.log(Math.round((Date.now() - t0) / 1000) + 's', views.map((v, i) => `${pages[i].b.name}:${v.phase}/LV${v.lvl}/${v.hp}hp/k${v.kills}/d${v.deaths}${v.boss.length ? `/boss ${v.boss[0].hp}/${v.boss[0].max}` : ''}`).join(' | '), pv ? `| party ${pv.status} ${pv.bossDamage}/${pv.bossMax}` : '');
    done = GOAL === 'level' ? views.every((v) => v.phase === 'done') : !!pv && pv.status === 'won' && views.every((v) => v.phase === 'done' || v.won);
  }
  for (const x of pages) {
    const log = await x.p.evaluate(() => window.botState.log);
    console.log(`--- ${x.b.name}\n` + log.join('\n'));
  }
  const final = await game('tick', bots[0].token, { zone: '' });
  console.log('FINAL PARTY', JSON.stringify(final.party));
  const levels = [];
  for (const x of pages) levels.push((await x.p.evaluate(() => window.botView)).lvl);
  console.log('FINAL LEVELS', JSON.stringify(pages.map((x, i) => [x.b.name, levels[i]])));
  if (REPORT) for (const [i, b] of bots.entries()) await mcp('set_status', { agent: b.agent, status: 'idle', detail: GOAL === 'level' ? `Embervale hero ${b.name} is level ${levels[i]}` : final.party?.status === 'won' ? `Beat the Mossy Crypt with party ${party.code}` : `Party ${party.code} did not finish` });
  await browser.close();
})();
