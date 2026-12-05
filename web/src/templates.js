// Templates made here, without Unity: how the pictures of a unit or building
// are put together (which card where, which part turns on which joint).
// They join the ones exported from the old Unity scene (data/scene.json);
// a template here with the same name replaces that one.
//
// A template is a tree of nodes (the format of scene.json):
//   { n: name, p: [x, y, z], q: [x, y, z, w], s: [x, y, z], k: [children],
//     mesh: 'PaperQuad', tex: picture name (assets/paper/<tex>.png), shadow: 1,
//     face: 1 (the picture plane: faces the camera) or 2 (also flips toward
//     where a unit walks), off: 1 (hidden) }
//   on the root: team: [[path, blue picture, red picture], ...]
// Three.js coordinates: x right, y up, z toward the camera.
//
// For units the names matter: Paper (the picture plane), Paper/Body (bobs
// when walking), Pupil (googly eyes). The helpers below build these.

// A card: the picture `tex` (painted w x h cu, i.e. w/100 x h/100 m) whose
// point `pivot` (0..1, from bottom left) sits at `pos` in the picture plane.
export function card(tex, w, h, pos = [0, 0], pivot = [0.5, 0], { scale = 1, z = 0, name = tex, shadow = 1 } = {}) {
  const W = w / 100 * scale, H = h / 100 * scale;
  return { n: name, p: [pos[0] + (0.5 - pivot[0]) * W, pos[1] + (0.5 - pivot[1]) * H, z], s: [W, H, 1], mesh: 'PaperQuad', tex, shadow, k: [] };
}

// a joint the animation turns about z, holding a card whose pivot is the joint
export function joint(name, pos, cardNode, z = 0) {
  return { n: name, p: [pos[0], pos[1], z], k: [cardNode] };
}

// a googly eye: the white is painted on the body, the pupil rolls about
export function eye(center, size, { red = false, z = 0.01 } = {}) {
  return { n: 'GooglyEye', p: [center[0], center[1], z], s: [size, size, size],
    k: [{ n: 'Pupil', p: [0, -0.2, 0.4], s: [0.55, 0.55, 1], mesh: 'PaperQuad', tex: red ? 'PupilRed' : 'Pupil', shadow: 0, k: [] }] };
}

// the team-coloured ring on the ground round a unit
export const teamRing = (size = 0.8) => ({ n: 'TeamRing', p: [0, 0.04, 0], q: [-0.7071, 0, 0, 0.7071],
  k: [{ n: 'Teamring_Blue', s: [size, size, 1], mesh: 'PaperQuad', tex: 'Teamring_Blue', shadow: 0, k: [] }] });

// a unit: picture plane with a body and a team ring; `team` lists the
// team-coloured cards as [path, blue picture, red picture]
export function unit(body, { scale = 1, team = [], ring = 0.8 } = {}) {
  return { n: 'Unit', s: [scale, scale, scale], team: [...team, ['TeamRing/Teamring_Blue', 'Teamring_Blue', 'Teamring_Red']],
    k: [{ n: 'Paper', face: 2, q: [-0.1908, 0, 0, 0.9816], k: [{ n: 'Body', k: body }] }, teamRing(ring)] };
}

export const Templates = {
  // An example: a grey donkey, painted in the Malwerkstatt (art.html) as
  // Esel_Blue.png / Esel_Red.png. To use it: save the two pictures to
  // assets/paper/ and give a unit in content.js `template: 'Esel'`.
  Esel: unit([
    card('Esel_Blue', 110, 90, [0, 0], [0.5, 0], { name: 'Esel' }),
    eye([0.41, 0.62], 0.09),
  ], { scale: 1.2, team: [['Paper/Body/Esel', 'Esel_Blue', 'Esel_Red']] }),
};
