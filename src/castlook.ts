// Makes the older, cuter villager and monster models sit in the grim rust look.
import * as THREE from 'three';

/** Runs once on each freshly loaded villager or humanoid monster model (rest pose). `name` is the model file name, e.g. 'pip', 'orc'. */
export function grimCast(inner: THREE.Object3D, name: string): void {
  void inner; void name; // filled in by the cast work
}
