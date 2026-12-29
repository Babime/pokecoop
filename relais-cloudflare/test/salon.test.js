import assert from "node:assert/strict";
import { test } from "node:test";
import { Joueur, RETOUR, Salon } from "../src/salon.js";

const joueur = () => new Joueur({ send() { }, close() { } });
function base() { const b = { texte: null, exec(_, code, donnees) { b.texte = donnees; } }; return b; }
/** Cloudflare met le relais en veille puis le réveille : il ne reste que ce qui était écrit. */
const reveil = b => Salon.relire("ABC234", b.texte, b);

test("un salon vide expire même si le relais s'endort sans arrêt", t => {
  t.mock.timers.enable({ apis: ["Date"], now: 1_000_000 }); const b = base(); let s = new Salon("ABC234", {}, b); const j = joueur(); assert.equal(s.entrer(j, { playerId: "joueur-hote-1" }), null); s.partir(j);
  for (let i = 0; i < 3; i++) { t.mock.timers.tick(RETOUR / 4); s = reveil(b); assert.equal(s.expirer(Date.now()), false); }
  t.mock.timers.tick(RETOUR / 4 + 1); assert.equal(reveil(b).expirer(Date.now()), true);
});
test("coupé en pleine partie, il attend ses joueurs une fois, et pas à chaque réveil", t => {
  t.mock.timers.enable({ apis: ["Date"], now: 1_000_000 }); const b = base(); const j = joueur(); new Salon("ABC234", {}, b).entrer(j, { playerId: "joueur-hote-1" });
  t.mock.timers.tick(RETOUR * 5); let s = reveil(b); assert.equal(s.expirer(Date.now()), false); const k = joueur(); assert.equal(s.entrer(k, { token: j.jeton }), null); assert.equal(k.id, j.id);
  const c = base(); new Salon("ABC234", {}, c).entrer(joueur(), { playerId: "joueur-hote-1" }); reveil(c); t.mock.timers.tick(RETOUR + 1); assert.equal(reveil(c).expirer(Date.now()), true);
});
test("un salon enregistré par la première version, sans date, est effacé", () => {
  assert.equal(Salon.relire("ABC234", JSON.stringify({ info: {}, hote: 0, ferme: false, places: [{ jeton: "x", playerId: "y", fin: 5 }] }), base()).expirer(Date.now()), true);
});
