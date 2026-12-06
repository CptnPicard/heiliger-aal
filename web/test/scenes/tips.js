// index.html?play&scene=tips&skip=1 — shows the tooltip of a build-menu slot and the
// info panel of a building at once (to check long texts fit)
export default function (game) {
  const s = game.sim;
  s.gold[0] = 99999;
  s.build(0, 1, -36, 12);              // a Hasenbau
  for (let i = 0; i < 30 * 40; i++) s.step(1 / 30);
  const q = new URLSearchParams(location.search);
  game.hud.hoverSlot = +(q.get('slot') || 4);
  game.input.focus = s.buildings[s.buildings.length - 1];
}
