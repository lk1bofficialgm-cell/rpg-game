// Embervale online: accounts, cloud saves, presence and parties.
// Talks to the Brain server. Everything here is optional: offline play still works.

const apiParam = new URLSearchParams(location.search).get('api');
// Only local test servers may override the address.
export const API = apiParam && /^http:\/\/localhost:\d+\/api\/game$/.test(apiParam) ? apiParam : 'https://brain-xi-lilac.vercel.app/api/game';
const TOKEN_KEY = 'embervale-token';
const NAME_KEY = 'embervale-name';

export type Other = { name: string; x: number; z: number; face: number; hp: number; maxHp: number; anim: string; tier: number; level: number; isBot: boolean; mate: boolean };
export type Party = {
  code: string; dungeon: string; bossMax: number; bossDamage: number; status: 'open' | 'fighting' | 'won'; log: string[];
  members: { name: string; hp: number; maxHp: number; zone: string; online: boolean; isBot: boolean }[];
};

export const online = {
  token: '' as string,
  name: '' as string,
  party: null as Party | null,
  others: [] as Other[],
  error: '' as string,
  /** boss damage dealt since the last tick (sent to the party) */
  bossDmg: 0,
  bossBase: 0,
  lastOk: 0,
  get signedIn() { return !!this.token; },
};

try {
  online.token = localStorage.getItem(TOKEN_KEY) ?? '';
  online.name = localStorage.getItem(NAME_KEY) ?? '';
} catch { /* private mode */ }

/** Use a token given directly (bot runner) instead of a stored one. */
export function useToken(token: string, name = '') {
  online.token = token;
  online.name = name;
}

async function call<T = Record<string, unknown>>(action: string, body: Record<string, unknown> = {}): Promise<T> {
  const r = await fetch(API, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(online.token ? { Authorization: `Bearer ${online.token}` } : {}) },
    body: JSON.stringify({ action, ...body }),
  });
  const data = await r.json().catch(() => ({ error: 'Server unreachable' }));
  if (!r.ok || data.error) {
    if (r.status === 401 && action !== 'login' && action !== 'signup') signOut();
    throw new Error(data.error || `Error ${r.status}`);
  }
  return data as T;
}

function remember(token: string, name: string) {
  online.token = token; online.name = name;
  try { localStorage.setItem(TOKEN_KEY, token); localStorage.setItem(NAME_KEY, name); } catch { /* ignore */ }
}

export async function signUp(name: string, password: string) {
  const r = await call<{ token: string; player: { name: string } }>('signup', { name, password });
  remember(r.token, r.player.name);
}
export async function signIn(name: string, password: string) {
  const r = await call<{ token: string; player: { name: string } }>('login', { name, password });
  remember(r.token, r.player.name);
}
export function signOut() {
  online.token = ''; online.name = ''; online.party = null; online.others = [];
  try { localStorage.removeItem(TOKEN_KEY); localStorage.removeItem(NAME_KEY); } catch { /* ignore */ }
}

/** Account info + the cloud save. */
export async function fetchMe() {
  return call<{ player: { name: string; partyId: string | null }; save: Record<string, unknown> | null }>('me');
}

let saveTimer = 0;
let pendingSave: Record<string, unknown> | null = null;
/** Upload the save (at most every 15 s; `now` forces it). */
export function cloudSave(save: Record<string, unknown>, now = false) {
  if (!online.token) return;
  pendingSave = save;
  const t = Date.now();
  if (!now && t - saveTimer < 15000) return;
  saveTimer = t;
  const s = pendingSave;
  pendingSave = null;
  call('save', { save: s }).catch(() => { /* try again next time */ });
}

export async function createParty(dungeon = 'crypt') {
  const r = await call<{ party: Party }>('party_create', { dungeon });
  online.party = r.party;
  return r.party;
}
export async function joinParty(code: string) {
  const r = await call<{ party: Party }>('party_join', { code });
  online.party = r.party;
  return r.party;
}
export async function leaveParty() {
  await call('party_leave');
  online.party = null;
}

let ticking = false;
/** Send where I am; get back who's near me and my party. */
export async function tick(state: { zone: string; x: number; z: number; face: number; hp: number; maxHp: number; anim: string; tier: number; level: number }) {
  if (!online.token || ticking) return;
  ticking = true;
  const bossDmg = online.bossDmg;
  online.bossDmg = 0;
  try {
    const r = await call<{ others: Other[]; party: Party | null }>('tick', { ...state, bossDmg, bossBase: online.bossBase });
    online.others = r.others;
    online.party = r.party;
    online.error = '';
    online.lastOk = Date.now();
  } catch (e) {
    online.bossDmg += bossDmg; // don't lose the damage
    online.error = (e as Error).message;
  } finally {
    ticking = false;
  }
}
