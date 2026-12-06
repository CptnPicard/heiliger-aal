# Heiliger Aal — Browser-Version

Ein Lane-Defense-Echtzeitspiel im Papier-Scherenschnitt-Stil (Engländer gegen Franzosen,
Monty-Python-Humor). Früher ein Unity-Projekt (`~/Projekte/LaneDefense`), jetzt reines
HTML + JavaScript (ES-Module) mit Three.js. **Kein Build-Schritt, kein Node nötig.**

Mit dem Nutzer auf Deutsch sprechen. Code-Kommentare auf Englisch, Spieltexte auf Deutsch.

## Starten

```
python3 server/server.py --port 8080      # dann http://localhost:8080
```

server.py liefert `web/` aus und betreibt die Lobby fürs Online-Spiel (`/ws`) plus `/healthz`.
Einfach im Browser neu laden reicht nach jeder Änderung (no-cache für .js/.json/.css/.html).
Deploy: render.yaml (Render.com, nur Python).

### Dev-URL-Parameter (index.html)
- `?play` sofort ins Spiel gegen Bots (als Engländer), `?play=1` als Franzosen
- `&auto` ein Bot spielt auch meine Seite · `&skip=150` 150 s vorspulen
- `&at=x,z,dist` Kamera hinsetzen
- `&scene=walls` vorher `web/test/scenes/walls.js` ausführen (auch `select`: RTS-Steuerung) (baut etwas zum Anschauen hin; eigene Szenen dort ablegen)
- Wehranlage = ein Baukasten aus einem Guss: `src/art/fort.js` malt Mauerstrecke, Mauereck (Ecken/Enden), Torhaus, Wehrturm
  mit gleichen Maßen (Steine, Gesims 158 cm, Zinnen), 1 cu = 1 cm; actors.js `shapeBoard`/`fortKit` setzt sie, `thicken` (paper.js)
  gibt allen dieselbe Pappdicke. Neu malen: `web/test/bake.html?only=Torhaus` (gibt base64-PNGs aus). `&mauer=alt`: alte Mauern
- Mauer ziehen: Vorschau `input.js updatePlan` + `sim.planWall` (prüft die Reihe der Reihe nach), gebaut beim Loslassen;
  Test: `?play&scene=wallplan&skip=1&at=-30,8,26` (`&build` lässt los)
- Ganze Wehranlage ansehen: `?play&scene=fort&skip=60&at=-30,12,28` (Ring mit Toren und Türmen)
- Teststart mit Heer: `?play&scene=army` — 10 Einheiten und 5 fertige Gebäude (`&n=16`, `&foe=10`, `&foeb`)
- Bot-Verteidigung: `?play&scene=raid&skip=60` — Ritter überfallen die Bot-Basis, Log zeigt, ob er zu Hilfe kommt (bot.js `guard`)
- Siegbildschirm ansehen: `?play&scene=win&skip=1` (`&lose` für die Niederlage)
- Heilige Handgranate: `?play&scene=grenade&at=-30,0,30` Mönch gegen Gegnerhaufen (`&again` immer wieder, `&fast` Hasen/Reiter greifen ihn an, `&no` nur der Effekt; headless `&drive`). Wer im Radius steht, stirbt sofort und fliegt (sim `areaDamage` oneHit → `die` mit `fling` → actors `flingAway`); Ritter-Hieb: `?play&scene=blow&k=0.7&at=-22,0,7`
- `?net=host&name=A` / `?net=join&name=B` eröffnet bzw. betritt automatisch ein Online-Spiel
- `window.game` in der Konsole: das Game-Objekt (`game.sim`, `game.command({...})`)

### Tests
- `web/test/simtest.html` — Bot gegen Bot ohne Grafik, gibt Statistik aus (Balance-Check).
  `?n=12&s=900` spielt 12 Partien à max. 15 min und listet die Spieldauern (Ziel: im Mittel ~8 min);
  `&p0=12,0,12` lässt Blau mit anderen Wellengrößen angreifen. `web/test/deaths.html`: wo Einheiten sterben.
- `web/test/duo.html` — Online in einem Fenster: links Host, rechts Gast; der Gast baut etwas.
- `web/art.html` — Malwerkstatt; vergleicht jedes Rezept pixelgenau mit den PNGs im Spiel.
- Headless (ohne Bildschirm), z.B.:
  `"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless=new --use-angle=swiftshader --enable-unsafe-swiftshader --window-size=1600,900 --virtual-time-budget=1500 --screenshot=out.png "http://127.0.0.1:8080/?play&auto&skip=150"`
  Konsole lesen: `--enable-logging=stderr --v=0` und nach `CONSOLE` greppen.

## Aufbau

```
web/
  index.html, style.css     Seite, HUD (Papier-Panels, 9-slice), Titel/Pause/Ende
  art.html                  Malwerkstatt: Papierbilder malen und als PNG speichern
  src/content.js            ALLE Spielwerte: Einheiten, Gebäude, Burg, Karte, Wirtschaft, Sprüche
  src/templates.js          Bild-Aufbau neuer Einheiten/Gebäude (ohne Unity), Helfer card/joint/eye/unit
  src/sim/                  Spiel-Logik, ohne DOM/Three.js (könnte auf einem Server laufen)
    sim.js                  Sim: Zustand, step(dt), Bauen, Schaden, Gold, Türme, Tore, Events
    units.js                Einheiten-KI: Ziele, Laufen, Angriffe (je kind), Sprüche
    army.js                 Haltung (Sammeln/Angriff) und Formationen
    bot.js                  Computer-Gegner
    grid.js, nav.js         Schachbrett (Bauplätze) und Wegfindung
  src/view/                 Darstellung mit Three.js
    stage.js                Renderer, Licht, Schatten, Nachbearbeitung (warmer Filter, Körnung)
    paper.js                Papierkarten aus den Vorlagen bauen, Team-Farben, face()
    world.js                Boden, Straße, Wald, Burgen, Goldvorkommen, Wolken
    actors.js               Einheiten/Gebäude: Animationen (Hüpfen, Glupschaugen, Gliedmaßen, Mauerzacken)
    fx.js                   Partikel, Geschosse, Bildschirmwackeln
    camera.js               RTS-Kamera
  src/ui/                   hud.js (HUD, Lebensbalken, Sprechblasen, Minikarte), input.js (Maus/Tasten,
                            Bauen, Auswahl), lobby.js (Titelbildschirm-Lobby)
  src/audio/sfx.js          alle Geräusche, synthetisch mit WebAudio; dazu Sprachaufnahmen (speak/speakAt)
  src/audio/mittelalter.js  Musik (MittelalterMusik): Stücke 'reise' (Sammeln) und 'kampf' (Angriff!),
                            Noten als Text in TRACKS, live mit WebAudio gespielt; anhören: web/test/music.html
  src/net/net.js            Online: NetClient (Lobby) und Match (Host rechnet, Gast ist Marionette)
  src/art/painter.js        der Maler: Sheet.fill/ink/inkWhere/finish, Formen, Farben (1:1 aus Unity)
  src/art/recipes.js        Rezepte der Einheiten-Bilder (Gebäude-Rezepte noch nur in PaperArt.cs)
  data/scene.json           aus Unity exportierte Vorlagen (Knotenbäume), Karte, HUD-Sprites
  assets/paper/  icons/  ui/  fonts/   Bilder (PNG) und Schrift
  vendor/three/             Three.js r170 (über die Import-Map in index.html)
server/server.py            Webserver + Lobby/Relay (nur Python-Standardbibliothek)
tools/unity/ExportWeb.cs    hat scene.json aus Unity erzeugt (nur noch Referenz)
tools/voice/                Sprachaufnahmen mit Piper (lokal): lines.json + make.py → web/assets/voice/
```

Ablauf eines Frames (main.js `frame`): feste Sim-Schritte zu 1/30 s → `sim.events` werden an
actors/fx/sfx/hud verteilt (`handle`) → actors.sync, fx.update, Kamera, HUD → render.

## Stimmen (Piper)

Gesprochene Sätze liegen als `web/assets/voice/<datei>.m4a`; `tools/voice/lines.json` sagt, mit welcher
Stimme/Einstellung sie entstanden. `tools/voice/.venv/bin/python tools/voice/make.py` erzeugt fehlende
(Einrichtung: Docstring in make.py; `.venv/` und `models/` sind nicht im Repo). Anhören: `web/test/voices.html`.
**Piper spricht jeden Satz bei jedem Lauf etwas anders** — vom Nutzer ausgewählte Aufnahmen haben
`"keep": true` und werden nicht neu erzeugt (einige sind nachträglich geschnitten). Im Spiel:
- Sprechblase, deren Text in `index.json` steht (Feld `text` in lines.json), spricht mit (hud.js `say`)
- Event `{t:'voice', name, x, z}` spielt eine Aufnahme am Ort (z.B. der Mönch: `monk_count`, die
  Sprechblasen folgen den Wörtern der Aufnahme, units.js `ritual`); Eröffnung: `en_start`, `fr_start`
- Immer nur eine Stimme zugleich. Test: `web/test/speak.html`, `?play&scene=voices&skip=90` (loggt Mönch-Takt)

## Konventionen

- **Koordinaten:** Sim in Spielkoordinaten (x nach rechts, z nach „Norden“). Three.js-Position =
  `(x, y, -z)` (`toV3` in stage.js). Die Straße liegt bei z≈0, Blau (Engländer, Team 0) links
  (x<0), Rot (Franzosen, Team 1) rechts. Ein Schachbrettfeld = 3 m.
- **Sim ↔ Darstellung nur über Events:** Die Sim ruft nie Three.js/DOM auf, sondern `sim.emit({t: ...})`.
  Event-Typen: `fx` (kind burst/blood/dust/splat/holy/impact/goldring/shake), `sfx` (name, x, z, vol), `voice` (name, x, z),
  `say`, `anim` (a: lunge/leap/raise/throw/rest/fling/pray/amen), `limb`, `hit`, `done`, `spawn`, `site`,
  `gone`, `die`, `team`, `float`, `notice`, `castleHit`, `castleFall`.
  Neue Effekte: Event in der Sim auslösen, in fx.js/sfx.js/actors.js `onEvent` behandeln.
- **Online:** Host schickt alle 0,1 s `'S'+JSON{s: snapshot, e: events}`; Gast schickt `'C'+JSON(cmd)`.
  Befehle: `{c:'build', d, x, z}`, `{c:'demolish', id}`, `{c:'stance', s}`, `{c:'formation', f}`,
  von Hand geführte Einheiten (RTS): `{c:'move', ids, x, z, f}`, `{c:'form', ids, f}`, `{c:'attack', ids, t}` —
  alles, was ein Spieler tut, muss als solcher Befehl über `game.command()` laufen.
  Neue Zustandsfelder, die der Gast sehen muss, in `snapshot()`/`restore()` (net.js) ergänzen.
- **Papier-Look:** Bildkarten (`mesh: 'PaperQuad'`) stehen 22° zur Kamera gekippt (`face`, Quaternion
  Facing in paper.js). Units spiegeln `Paper` per scale.x in Laufrichtung. Team-Bilder gibt es als
  `<Name>_Blue.png` / `<Name>_Red.png`; die Vorlage listet sie in `team`.
- `visible` in Three.js immer als echtes true/false setzen: nur `=== false` versteckt (`null`/`undefined` zeigt an!).
- HUD ist für 1920×1080 entworfen und wird mit `--s` skaliert.

## Neue Einheit hinzufügen (ohne Unity)

1. **Bild malen:** `http://localhost:8080/art.html` öffnen, Rezept schreiben (Vorlage: der Esel dort,
   oder ein Rezept aus `src/art/recipes.js`), „Speichern“ → PNGs nach `web/assets/paper/`.
   Das Rezept danach auch in `recipes.js` eintragen, damit es nicht verloren geht.
   Stil-Regeln: Formen mit `s.fill(form, farbe, schatten 0..1, schraffur-winkel, …)`, Augenweiß aufs Bild
   malen und die Pupille als eigene Karte (`eye()`), Teamfarbe als Gürtel/Band (`team`).
   Größen: Einheiten `Px.Unit` (150 px/m), Gebäude `Px.House` (92 px/m); w/h in cu (1/100 m).
2. **Vorlage:** in `src/templates.js` mit `unit([...karten], {scale, team})` zusammensetzen.
   Gelenke (`joint`) heißen wie in den vorhandenen Vorlagen (siehe scene.json), wenn actors.js sie
   animieren soll.
3. **Werte:** Eintrag in `Units` in `src/content.js` (`template:` = Name der Vorlage, `kind:` bestimmt
   das Verhalten). Ein neues `kind` kämpft automatisch mit einfachem Schlag und läuft hüpfend;
   Sonderverhalten in `units.js` (`attack`) und Animation in `actors.js` ergänzen.
4. **Gebäude, das sie ausbildet:** Eintrag in `Buildings` mit `kind: 'Production', trains: <Index in Units>`;
   Icon nach `assets/icons/` (z.B. Screenshot der Karte oder in der Malwerkstatt malen).
5. Testen mit `?play&auto&skip=120` und `web/test/simtest.html` (Balance).

Neues Gebäude: genauso, Vorlage aus Karten (Bildkarten flach/aufrecht) oder vorhandene Vorlage aus
scene.json kopieren; Werte in `Buildings`. Die Gebäude-Rezepte (Häuser, Burg, Bäume) stehen noch in
`~/Projekte/LaneDefense/Assets/Editor/PaperArt.cs` und lassen sich wie die Einheiten nach
`recipes.js` übertragen (C# `new Vector2(a,b)` → `[a,b]`, `p.x` → `p[0]`, `p => 0.3f` → `() => 0.3`).

## Git

Eigenes lokales Repo, noch ohne Remote. (Das alte Unity-Projekt liegt auf github.com:CptnPicard/heiliger-aal,
Zugriff nur über den Deploy-Key `~/.ssh/heiliger_aal_deploy`.) Committen/pushen nur, wenn der Nutzer es sagt.
