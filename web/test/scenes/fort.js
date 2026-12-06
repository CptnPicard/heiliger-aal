// index.html?play&scene=fort&skip=60&at=-33,12,26 — a whole fortification: a ring of
// wall with gates in the east-west and the north-south sides, towers at the corners and in the walls
export default function (game) {
  const s = game.sim;
  s.gold[0] = 1e6;
  const B = (d, x, z) => { const r = s.build(0, d, x, z); if (typeof r === 'string') console.log('build', d, x, z, r); };
  const x0 = -39, x1 = -21, z0 = 4.5, z1 = 19.5;
  for (let x = x0; x <= x1; x += 3) { B(8, x, z0); B(8, x, z1); }
  for (let z = z0 + 3; z <= z1 - 3; z += 3) { B(8, x0, z); B(8, x1, z); }
  for (let i = 0; i < 30 * 40; i++) s.step(1 / 30);
  B(9, -30, z0); B(9, x1, 13.5);              // gates: south side, east side
  B(7, x0, z0); B(7, x1, z1);                 // towers at two corners
  B(7, -33, z1); B(7, x0, 10.5);              // towers in the north and west walls
}
