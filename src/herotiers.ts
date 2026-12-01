// Armour tiers for the rust-knight hero: one model, repainted per tier when it loads.
import * as THREE from 'three';

/** Names shown to the player for each armour tier (0 = starter). */
export const HERO_TIERS = [
  { name: 'Scavenger', note: 'Find better armor to rise in rank' },
  { name: 'Iron-Bound', note: 'Magic armor' },
  { name: 'Oathkeeper', note: 'Rare armor' },
  { name: 'Ember-Forged', note: 'Legendary armor' },
];

/** Repaint the armour of a freshly loaded hero for this tier (0..3). Tier 0 keeps the model as generated. */
export function paintTier(inner: THREE.Object3D, tier: number): void {
  void inner; void tier; // filled in by the tiers work
}
