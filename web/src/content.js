// Everything a designer tunes: the units, the buildings, their prices, hit
// points, damage and speeds, the economy, the map. The pictures belong to
// `template` (a node tree in data/scene.json, made of the PNGs in assets/paper).
// To add a unit or building: add an entry here, a template (see CLAUDE.md:
// "Neue Einheit / neues Gebäude"), and if it fights differently a behaviour
// in sim/units.js.

export const Economy = {
  startGold: 300,
  maxUnitsPerTeam: 20,   // a side's units on the field at once; production waits while full
  incomeInterval: 2,     // seconds between pay-outs
  castleIncome: 4,       // gold the Haupthaus brings per pay-out
  mineIncome: 5,         // per finished Goldmine (only on gold veins): twice this until the vein runs dry
};

// Units are sent out for free by their production building, every trainTime s.
//   hp, damage, structMult (damage factor against buildings: small for all but the
//   catapult, so that walls hold until catapults come), interval (s between
//   attacks), range, aggro (how far it notices enemies), speed (m/s),
//   radius (body, m), scale (picture size).
export const Units = [
  { id: 'rabbit', name: 'Weißer Hase', blurb: 'Flink, flauschig und gemeingefährlich. Beißt in alles.',
    template: 'Rabbit', icon: 'Unit_Rabbit', trainTime: 27, kind: 'Rabbit', rank: 2,
    hp: 54, damage: 7, structMult: 0.15, interval: 0.65, range: 0.9, aggro: 7, speed: 5.2, radius: 0.32, scale: 1.15,
    attackLines: ['knabber', 'knabber knabber'] },
  { id: 'rider', name: 'Steckenpferd-Reiter', blurb: 'Reiter ohne Pferd. Schnell, und man hört sie von Weitem.',
    template: 'HobbyRider', icon: 'Unit_HobbyRider', trainTime: 40, kind: 'Rider', rank: 1,
    hp: 120, damage: 9, structMult: 0.25, interval: 0.8, range: 1.2, aggro: 7, speed: 6.5, radius: 0.36, scale: 1.25,
    rideLines: ['klapp klapp', 'klapp klapp klapp'] },
  { id: 'knight', name: 'Schwarzer Ritter', blurb: 'Sehr zäh. Gibt nie auf, auch nicht ohne Arme.',
    template: 'BlackKnight', icon: 'Unit_BlackKnight', trainTime: 60, kind: 'BlackKnight', rank: 0,
    hp: 340, damage: 24, structMult: 0.4, interval: 1.1, range: 1.3, aggro: 6.5, speed: 3.2, radius: 0.4, scale: 1.3,
    woundLines: ['Nur ein Kratzer!', 'Nur eine Fleischwunde!'], tauntLines: ['Komm zurück, du Feigling!'] },
  { id: 'monk', name: 'Granatenmönch', blurb: 'Zählt bis drei (ungefähr). Wen die Heilige Handgranate trifft, der fliegt. Braucht lange zum Werfen und fällt leicht um.',
    template: 'GrenadeMonk', icon: 'Unit_GrenadeMonk', trainTime: 80, kind: 'Monk', rank: 4,
    hp: 45, damage: 160, structMult: 0.8, interval: 5, range: 7, aggro: 9, speed: 3, radius: 0.38, scale: 1.25,
    blastRadius: 5, flightTime: 1.1 },
  { id: 'catapult', name: 'Katapult', blurb: 'Einzige echte Waffe gegen Türme und Mauern. Manchmal fliegt eine Kuh.',
    template: 'Catapult', icon: 'Unit_Catapult', trainTime: 80, kind: 'Catapult', rank: 5,
    hp: 208, damage: 42, structMult: 6, interval: 5.5, range: 10, aggro: 11, speed: 2.3, radius: 0.75, scale: 1.1,
    blastRadius: 2.2, cowChance: 0.12 },
  { id: 'prophet', name: 'Prophet', blurb: 'Predigt feindliche Truppen auf deine Seite, am liebsten die teuersten.',
    template: 'Prophet', icon: 'Unit_Prophet', trainTime: 60, kind: 'Prophet', rank: 3,
    hp: 112, damage: 11, structMult: 0.2, interval: 9, range: 6, aggro: 8, speed: 3, radius: 0.36, scale: 1.25,
    prayerSeconds: 1.6, sermonLines: ['Gesegnet seien die Käsemacher!'] },
];

// Rock, paper, scissors: who beats whom (attacker id: { victim id: factor }).
// Against a unit that counters it, a unit does only `Weak` of its damage.
//   Hase > Ritter > Reiter > Hase (the killer rabbit goes for the throat, the
//   knight unhorses riders, riders ride down hares); Mönche blow up hare packs,
//   Reiter overrun the slow ones at the back, the catapult crushes knights.
export const Counters = {
  rabbit: { knight: 2.5 },
  knight: { rider: 2.5, prophet: 2 },
  rider: { rabbit: 2.5, monk: 2.5, catapult: 3 },
  monk: { rabbit: 2.5 },
  catapult: { knight: 2.5 },
  prophet: {},
};
const Weak = 0.5;
export function counter(attacker, victim) {
  return (Counters[attacker.id]?.[victim.id] ?? 1) * (Counters[victim.id]?.[attacker.id] ? Weak : 1);
}
function counterText(u) {
  const names = (ids) => ids.map((id) => Units.find((x) => x.id === id).name).join(', ');
  const strong = Object.keys(Counters[u.id] || {});
  const weak = Object.keys(Counters).filter((id) => Counters[id][u.id]);
  return (strong.length ? `Stark gegen: ${names(strong)}. ` : '') + (weak.length ? `Schwach gegen: ${names(weak)}.` : '');
}

// Buildings go on the chessboard (cells x cells squares of 3 m) on one's own half.
//   kind: Production (sends out `trains`), Mine, Tower, Wall, Gate.
//   footprint: what units can't walk through (m, square); radius: for
//   attacks measured to its edge; siegeOnly: share of damage taken from
//   anything but catapults.
const every = (u) => `Schickt alle ${Units[u].trainTime} s: ${Units[u].name}. ${counterText(Units[u])}`;
export const Buildings = [
  { id: 'mine', name: 'Goldmine', blurb: 'Nur auf ein Goldvorkommen. Gräbt von selbst Gold, bis die Ader leer ist; danach nur noch wenig.',
    template: 'Goldmine', icon: 'Building_Goldmine', kind: 'Mine', gold: 100, buildTime: 18, hp: 700, radius: 2.6, cells: 2, footprint: 4.0 },
  { id: 'warren', name: 'Hasenbau', blurb: every(0), template: 'Hasenbau', icon: 'Building_Hasenbau',
    kind: 'Production', trains: 0, gold: 120, buildTime: 21, hp: 450, radius: 2.8, cells: 2, footprint: 4.4 },
  { id: 'stable', name: 'Stall', blurb: every(1), template: 'Stall', icon: 'Building_Stall',
    kind: 'Production', trains: 1, gold: 160, buildTime: 24, hp: 500, radius: 2.8, cells: 2, footprint: 4.4 },
  { id: 'hall', name: 'Ritterhalle', blurb: every(2), template: 'Ritterhalle', icon: 'Building_Ritterhalle',
    kind: 'Production', trains: 2, gold: 450, buildTime: 30, hp: 600, radius: 2.8, cells: 2, footprint: 4.4 },
  { id: 'chapel', name: 'Kapelle', blurb: every(3), template: 'Kapelle', icon: 'Building_Kapelle',
    kind: 'Production', trains: 3, gold: 900, buildTime: 27, hp: 500, radius: 2.8, cells: 2, footprint: 4.4 },
  { id: 'workshop', name: 'Werkstatt', blurb: every(4), template: 'Werkstatt', icon: 'Building_Werkstatt',
    kind: 'Production', trains: 4, gold: 650, buildTime: 33, hp: 500, radius: 2.8, cells: 2, footprint: 4.4 },
  { id: 'starstable', name: 'Sternenstall', blurb: every(5), template: 'Sternenstall', icon: 'Building_Sternenstall',
    kind: 'Production', trains: 5, gold: 350, buildTime: 33, hp: 450, radius: 2.8, cells: 2, footprint: 4.4 },
  { id: 'tower', name: 'Wachturm', blurb: 'Schießt auf Feinde in der Nähe. Frei oder in eine eigene Mauer gesetzt.',
    template: 'Wachturm', icon: 'Building_Wachturm', kind: 'Tower', gold: 320, buildTime: 18, hp: 900, radius: 1.9, cells: 1, footprint: 3.0,
    siegeOnly: 0.3, range: 11, interval: 1.5, damage: 22, vsCatapult: 0.3 },
  { id: 'wall', name: 'Mauer', blurb: 'Ein Feld Mauer. Ziehen baut eine ganze Reihe. Feinde müssen sie einreißen.',
    template: 'Mauer', icon: 'Building_Mauer', kind: 'Wall', gold: 10, buildTime: 2, hp: 380, radius: 1.6, cells: 1, footprint: 3.0, siegeOnly: 0.6 },
  { id: 'gate', name: 'Tor', blurb: 'In eine eigene Mauer setzen. Nur eigene Truppen kommen durch.',
    template: 'Tor', icon: 'Building_Tor', kind: 'Gate', gold: 40, buildTime: 5, hp: 550, radius: 1.6, cells: 1, footprint: 0, siegeOnly: 0.6,
    holdRadius: 2.1 },
];

// what a unit is worth: the price of the building that sends it (the prophet goes for the dearest)
export const unitWorth = (def) => Buildings.find((b) => b.kind === 'Production' && Units[b.trains] === def)?.gold ?? 0;

// The Haupthaus of each side: if it falls, that side has lost. Archers on its walls.
export const Castle = { hp: 2200, radius: 5.8, footprint: 9.4, guardRange: 9, guardInterval: 1.2, guardDamage: 9 };

// The French towers jeer at the English now and then.
export const TowerTaunts = [
  'Allez! Zurück nach England mit dir!',
  "Wir 'aben schon einen Aal, merci!",
  'Eure Kokosnüsse machen uns keine Angst!',
  'Isch zähle bis drei … oder fünf!',
  'Geh weg, sonst werfen wir die Kuh!',
];

export const Map = {
  halfX: 75, halfZ: 23, castleX: 60,
  // gold veins (point-symmetric: each also at -x, -z) and how much gold each holds
  veins: [[-9, 13.5, 2500], [-15, -10.5, 2500], [-3, -16.5, 2000]],
};

// the winding road between the castles (z of its middle at x)
export const roadZ = (x) => 2.6 * Math.sin(x * 0.05 + 0.4);

export const Teams = { Ally: 0, Enemy: 1 };
export const teamName = (t) => (t === 0 ? 'Engländer' : 'Franzosen');
export const opponent = (t) => 1 - t;
