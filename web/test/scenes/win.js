// index.html?play&scene=win&skip=1 — the enemy Haupthaus falls at once (to see the victory screen);
// &lose: ours falls instead
export default function (game) {
  const lose = new URLSearchParams(location.search).has('lose');
  const c = game.sim.castles[lose ? game.me : 1 - game.me];
  game.sim.hurt(c, c.hp + 1, { siege: true });
}
