// The rust-knight hero's hands. The model was generated with flat, open hands and has no finger bones.
// closeFists() reshapes the hand geometry once, in the rest pose, and adds two grip sockets for held gear.
import * as THREE from 'three';

/** Reshape both hands of a freshly loaded hero (rest pose). Adds empty Object3Ds named 'gripR' and 'gripL' under the hand bones. */
export function closeFists(inner: THREE.Object3D): void {
  void inner; // filled in by the hands work
}
