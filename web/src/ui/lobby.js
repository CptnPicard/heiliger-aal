// The lobby on the title screen: one's name, "Spiel eröffnen" (wait for
// someone to join), "Gegen Bots", and the open games of other players.

import { NetClient, Match } from '../net/net.js';

const $ = (id) => document.getElementById(id);

export class Lobby {
  constructor(game) {
    this.game = game;
    const net = this.net = new NetClient();
    const name = $('playerName');
    name.value = net.name;
    name.addEventListener('change', () => { net.name = name.value; });
    name.addEventListener('keydown', (e) => { if (e.key === 'Enter') name.blur(); });
    $('hostBtn').onclick = () => {
      game.sfx.unlock();
      if (net.state !== 'open') return;
      net.name = name.value;
      if (net.hosting) net.unhost(); else net.host();
    };
    $('botBtn').onclick = () => {
      game.sfx.unlock();
      if (net.hosting) net.unhost();
      game.newBattle(Math.random() < 0.5 ? 0 : 1);
    };
    // index.html?net=host / ?net=join&name=X: open or join a game by itself (for testing with two windows)
    const q = new URLSearchParams(location.search), auto = q.get('net');
    if (q.get('name')) { name.value = q.get('name'); }
    net.onLobby = () => {
      this.render();
      if (auto === 'host' && net.state === 'open' && !net.hosting && game.state === 'title') { net.name = name.value; net.host(); }
      if (auto === 'join' && net.games.length && game.state === 'title') { net.name = name.value; net.join(net.games[0].id); }
    };
    net.onStart = (role, side, foe) => {
      game.sfx.unlock();
      game.newBattle(side, new Match(net, role, side, net.name || 'Du', foe));
    };
    net.onGone = (lost) => {
      if (!game.online) return;
      game.online = null;
      game.toTitle();
      $('lobbyStatus').textContent = lost ? 'Die Verbindung ist abgerissen.' : 'Der Gegner hat das Spiel verlassen.';
    };
    setInterval(() => net.update(0.5, game.state === 'title'), 500);
    net.connect();
    this.render();
  }

  render() {
    const net = this.net;
    $('hostBtn').textContent = net.hosting ? 'Zurückziehen' : 'Spiel eröffnen';
    $('hostBtn').style.opacity = net.state === 'open' ? 1 : 0.5;
    $('lobbyStatus').textContent = net.error ? net.error
      : net.state === 'connecting' ? 'Verbinde mit dem Server …'
        : net.state === 'closed' ? 'Kein Server: nur gegen Bots'
          : net.hosting ? 'Warte auf einen Gegner …' : '';
    const list = $('games');
    list.innerHTML = '';
    const games = net.games.filter((g) => g.id !== net.myId).slice(0, 4);
    for (const g of games) {
      const b = document.createElement('button');
      b.className = 'btn tint-enemy';
      b.textContent = `Gegen ${g.name} antreten`;
      b.onclick = () => { this.game.sfx.unlock(); net.name = $('playerName').value; net.join(g.id); };
      list.appendChild(b);
    }
    $('noGames').classList.toggle('hidden', games.length > 0);
  }
}
