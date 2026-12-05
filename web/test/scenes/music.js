// index.html?play&scene=music — starts the sound and switches reise → kampf → reise (for testing)
export default function (game) {
  game.sfx.unlock();
  const log = (w) => console.log('MUSIC', w, game.sfx.mood, game.sfx.music && game.sfx.music.aktuell, game.sfx.ctx.state);
  log('start');
  game.sfx.setMood('attack'); log('angriff');
  game.sfx.setMood('calm'); log('sammeln');
}
