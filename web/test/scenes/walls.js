// index.html?play&scene=walls&skip=60&at=-31,17,30 — wall lines with a corner,
// a gate and a tower in the wall, to look at how walls join up.
export default function (game) {
  const s = game.sim;
  s.gold[0] = 99999;
  const B = (d, x, z) => { const r = s.build(0, d, x, z); if (typeof r === 'string') console.log('build', d, x, z, r); };
  for (let x = -39; x <= -21; x += 3) B(8, x, 7.5);
  for (let z = 10.5; z <= 19.5; z += 3) B(8, -21, z);
  for (let z = 13.5; z <= 19.5; z += 3) B(8, -45, z);
  B(8, -36, 16.5); B(8, -30, 13.5);                      // lone squares
  for (let i = 0; i < 30 * 40; i++) s.step(1 / 30);
  B(9, -33, 7.5);
  B(7, -27, 7.5);
}

