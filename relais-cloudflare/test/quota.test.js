import assert from "node:assert/strict";
import { test } from "node:test";
import { MESSAGE, PLAFOND_MAX, prochainJour, Quota, REQUETE } from "../src/quota.js";

const J = 86_400_000, T = 20_000 * J + 5000;
const memoire = () => ({ v: null, n: 0, lire() { return this.v; }, ecrire(jour, reserve) { this.v = { jour, reserve }; this.n++; } });

test("une journée de messages s'arrête avant 100 000 requêtes, avec peu d'écritures", () => {
  const m = memoire(), q = new Quota(m, undefined, T); let n = 0; while (q.depenser(MESSAGE, T)) n++;
  assert.equal(q.requetes, 96_000); assert.ok(n / 20 < PLAFOND_MAX); assert.ok(m.n < 300, `${m.n} écritures`);
});
test("le réglage ne peut pas dépasser le maximum", () => {
  for (const p of [190_000, "1e9", -5, "abc", Infinity, NaN, 0]) assert.equal(new Quota(memoire(), p, T).plafond, PLAFOND_MAX); assert.equal(new Quota(memoire(), "1000", T).plafond, 1000);
});
test("des redémarrages répétés ne font jamais oublier une dépense", () => {
  const m = memoire(); let reel = 0, q = new Quota(m, undefined, T);
  for (let i = 1; ; i++) { if (!q.depenser(i % 50 ? MESSAGE : REQUETE, T)) break; reel += i % 50 ? MESSAGE : REQUETE; if (i % 997 === 0) q = new Quota(m, undefined, T); assert.ok(q.requetes * 20 >= reel); }
  assert.ok(reel / 20 < PLAFOND_MAX); assert.equal(new Quota(m, undefined, T).ferme, true);
});
test("le compteur repart à minuit UTC, et jamais si l'horloge recule", () => {
  const m = memoire(), q = new Quota(m, 100, T); while (q.depenser(MESSAGE, T)); assert.equal(q.depenser(MESSAGE, T - J), false);
  assert.equal(prochainJour(T), 20_001 * J); assert.equal(q.depenser(MESSAGE, prochainJour(T) - 1), false); assert.equal(q.depenser(MESSAGE, prochainJour(T)), true); assert.equal(q.requetes, 1);
});
test("l'avertissement vient une fois, puis les nouveaux salons s'arrêtent, puis tout", () => {
  const q = new Quota(memoire(), 1000, T); const suite = [];
  while (q.depenser(MESSAGE, T)) { if (q.avertir()) suite.push(["averti", q.requetes]); if (q.presque && suite.length === 1) suite.push(["presque", q.requetes]); }
  suite.push(["ferme", q.requetes]); assert.deepEqual(suite, [["averti", 800], ["presque", 900], ["ferme", 960]]);
});
