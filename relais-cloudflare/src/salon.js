// Même protocole que src/PokeCoop.Core/Net/RelayServer.cs : il transmet les messages entre joueurs, sans les lire ni les garder.
export const ELAN = 8e6, RETOUR = 120_000;
const JOUEURS = 8, TOUS = 0xffff, RETOUR_FERME = 3_600_000;
/** Les touches d'une partie partagée partent groupées, une fois toutes les 33 ms. */
const RYTHME = 33;
const ALPHABET = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

// Les graines sont des entiers de 64 bits, trop grands pour un nombre JavaScript : on garde leur écriture d'origine.
export const lire = t => { try { return JSON.parse(t, (_, v, c) => typeof v === "number" && !Number.isSafeInteger(v) && /^-?\d+$/.test(c?.source ?? "") ? JSON.rawJSON(c.source) : v); } catch { return null; } };
const nom = (s, max = 16, defaut = "Joueur") => (typeof s === "string" ? s : "").replace(/[\u0000-\u001f\u007f-\u009f\ud800-\udfff]/g, "").trim().slice(0, max) || defaut;
const hex = n => [...crypto.getRandomValues(new Uint8Array(n))].map(b => b.toString(16).padStart(2, "0")).join("").toUpperCase();
export const propre = i => ({ ...i, name: nom(i.name, 40, "Salon"), gameTitle: nom(i.gameTitle, 60, "Jeu inconnu") });
export function nouveauCode() {
  let c = ""; while (c.length < 6) { const b = crypto.getRandomValues(new Uint8Array(1))[0]; if (b < 248) c += ALPHABET[b % 31]; } return c;
}

export class Joueur {
  salon = null; id = -1; jetons = ELAN; vu = Date.now();
  constructor(ws) { this.ws = ws; }
  get membre() { return { id: this.id, playerId: this.playerId, name: this.nom }; }
  dire(m) { this.envoyer(JSON.stringify(m)); }
  envoyer(d) { try { this.ws.send(d); } catch { /* la fermeture suit */ } }
  finir(erreur) { if (erreur) this.dire({ t: "error", error: erreur }); try { this.ws.close(1000); } catch { } }
}

export class Salon {
  places = Array(JOUEURS).fill(null); gardees = Array(JOUEURS).fill(null); hote = 0; ferme = false; videDepuis = Date.now();
  constructor(code, info, sql) { this.code = code; this.info = info; this.sql = sql; }

  static relire(code, texte, sql) {
    const d = lire(texte), s = new Salon(code, d.info, sql), coupes = d.places.some(p => p?.fin === 0); s.hote = d.hote; s.ferme = d.ferme;
    s.gardees = d.places.map(p => p && { ...p, fin: p.fin || Date.now() + RETOUR });
    // Déjà vide avant la mise en veille : son délai continue. Sinon chaque réveil le prolongerait, et le relais finirait plein.
    s.videDepuis = coupes ? Date.now() : d.vide ?? 0; if (coupes) s.garder(); return s;
  }
  garder() {
    const places = this.places.map((j, i) => j ? { jeton: j.jeton, playerId: j.playerId, fin: 0 } : this.gardees[i]);
    this.sql.exec("INSERT OR REPLACE INTO salons (code, donnees) VALUES (?, ?)", this.code, JSON.stringify({ info: this.info, hote: this.hote, ferme: this.ferme, vide: this.videDepuis, places }));
  }
  get presents() { return this.places.filter(Boolean); }
  /** Tout le nécessaire pour préparer sa ROM avant d'entrer. Il faut connaître le code du salon. */
  get complet() { return { code: this.code, info: this.info, players: this.presents.length, maxPlayers: JOUEURS }; }
  get resume() { return { ...this.complet, info: { ...this.info, randomizer: { ...this.info.randomizer, settingsJson: "" } } }; }
  annoncer(m, sauf = -1) { const t = JSON.stringify(m); for (const j of this.presents) if (j.id !== sauf) j.envoyer(t); }

  /** Renvoie le motif du refus, ou null. */
  entrer(j, m) {
    const jeton = typeof m.token === "string" ? m.token : null; let id = -1, ancien = null;
    if (jeton) for (let i = 0; i < JOUEURS && id < 0; i++) if (this.gardees[i]?.jeton === jeton || this.places[i]?.jeton === jeton) { id = i; ancien = this.places[i]; }
    if (id < 0 && m.playerId?.length > 8) id = this.places.findIndex((p, i) => !p && this.gardees[i]?.playerId === m.playerId); // parti puis revenu
    if (id < 0) {
      if (this.ferme) return "La partie a commencé : ce salon n'accepte plus de nouveaux joueurs.";
      id = this.places.findIndex((p, i) => !p && !this.gardees[i]); if (id < 0) return `Ce salon est complet (${JOUEURS} joueurs).`;
    }
    if (ancien) { ancien.salon = null; ancien.finir("Tu as rejoint ce salon depuis une autre fenêtre."); this.places[id] = null; this.annoncer({ t: "leave", member: ancien.membre, host: this.hote }); }
    j.salon = this; j.id = id; j.playerId = nom(m.playerId, 40, hex(16)); j.nom = nom(m.name); j.jeton = jeton?.length >= 32 && jeton.length <= 64 ? jeton : hex(16);
    if (this.presents.length === 0) this.hote = id;
    // L'accueil part avant que la place soit visible : sinon un message d'un autre joueur pourrait arriver en premier.
    j.dire({ t: "welcome", room: this.code, you: id, host: this.hote, token: j.jeton, info: this.info, members: [...this.presents.map(p => p.membre), j.membre], locked: this.ferme, pace: RYTHME });
    this.places[id] = j; this.gardees[id] = null; this.annoncer({ t: "join", member: j.membre, host: this.hote }, id); this.garder(); return null;
  }
  partir(j) {
    if (this.places[j.id] !== j) return;
    this.places[j.id] = null; this.gardees[j.id] = { jeton: j.jeton, playerId: j.playerId, fin: Date.now() + RETOUR };
    if (this.presents.length === 0) this.videDepuis = Date.now(); else if (this.hote === j.id) this.hote = this.places.findIndex(Boolean);
    this.annoncer({ t: "leave", member: j.membre, host: this.hote }); this.garder();
  }
  /** Vrai si le salon n'a plus lieu d'être. */
  expirer(t) {
    if (!this.ferme) this.gardees = this.gardees.map(g => g && g.fin < t ? null : g);
    return this.presents.length === 0 && t - this.videDepuis > (this.ferme ? RETOUR_FERME : RETOUR);
  }
  ordre(j, m) {
    const chef = j.id === this.hote;
    if (m.t === "ping") j.dire({ t: "pong", time: m.time });
    else if (m.t === "info" && chef && m.info) { this.info = propre(m.info); this.annoncer({ t: "info", info: this.info }); this.garder(); }
    else if (m.t === "lock" && chef) { this.ferme = m.locked === true; this.annoncer({ t: "lock", locked: this.ferme }); this.garder(); }
    else if (m.t === "kick" && chef && m.target !== j.id && this.places[m.target]) {
      const k = this.places[m.target]; k.salon = null; k.finir("L'hôte t'a retiré du salon."); this.places[k.id] = this.gardees[k.id] = null;
      this.annoncer({ t: "leave", member: k.membre, host: this.hote }); this.garder();
    }
  }
  transmettre(j, d) {
    const v = new DataView(d), cible = v.getUint16(0, true); v.setUint16(0, j.id, true);
    if (cible === TOUS) { for (const p of this.presents) if (p !== j) p.envoyer(d); } else this.places[cible]?.envoyer(d);
  }
}
