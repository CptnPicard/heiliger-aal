// index.html?play&auto&skip=120&scene=place — as if the player is about to build:
// chessboard shown, a Hasenbau under the pointer in the middle of the screen
import { Buildings } from '../../src/content.js';
export default function (game) {
  game.input.beginPlace(Buildings[1]);
  game.input.mouse = [innerWidth * 0.45, innerHeight * 0.45];
  game.input.overUI = false;
}
