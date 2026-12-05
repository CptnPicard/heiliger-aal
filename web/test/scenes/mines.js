// index.html?play&scene=mines&skip=40 — a Goldmine on each of our gold deposits and one on plain grass
export default function (game) {
  const s = game.sim, me = game.me;
  s.gold[me] = 99999;
  for (const d of s.deposits) if (Math.sign(d.x) === (me === 0 ? -1 : 1)) s.build(me, 0, d.x, d.z);
  s.build(me, 0, me === 0 ? -30 : 30, -12);
  const d = s.deposits.find((d) => d.mine);
  if (d) console.log('MINE AT', d.x, d.z);
}
