import { DurableObject } from "cloudflare:workers";
import { MESSAGE, Quota, REQUETE } from "./quota.js";
import { ELAN, Joueur, lire, nouveauCode, propre, Salon } from "./salon.js";

const SALONS = 50, VERSION = 2, MESSAGE_MAX = 4 * 1024 * 1024, TEXTE_MAX = 256 * 1024, DEBIT = 3000, SILENCE = 30_000;
const LIMITE = "Le relais a atteint sa limite du jour. Il revient à minuit UTC (1 h du matin en France l'hiver, 2 h l'été). D'ici là, choisis l'accès Internet ou Même réseau.";
const json = v => new Response(JSON.stringify(v), { headers: { "content-type": "application/json", "cache-control": "no-store" } });

export class Relais extends DurableObject {
  salons = new Map(); joueurs = new Set(); menage = null;

  constructor(ctx, env) {
    super(ctx, env); const sql = this.sql = ctx.storage.sql;
    sql.exec("CREATE TABLE IF NOT EXISTS quota (id INTEGER PRIMARY KEY, jour INTEGER, reserve INTEGER)"); sql.exec("CREATE TABLE IF NOT EXISTS salons (code TEXT PRIMARY KEY, donnees TEXT)");
    this.quota = new Quota({
      lire: () => sql.exec("SELECT jour, reserve FROM quota WHERE id = 1").toArray()[0] ?? null,
      ecrire: (jour, reserve) => sql.exec("INSERT OR REPLACE INTO quota (id, jour, reserve) VALUES (1, ?, ?)", jour, reserve),
    }, env.PLAFOND, Date.now());
    // Cloudflare peut relancer l'objet à tout moment : les joueurs se reconnectent et retrouvent leur place.
    for (const { code, donnees } of sql.exec("SELECT code, donnees FROM salons").toArray()) this.salons.set(code, Salon.relire(code, donnees, sql));
  }

  async fetch(requete) {
    if (!this.compter(REQUETE)) return new Response(null, { status: 429 });
    this.ranger(); const chemin = new URL(requete.url).pathname;
    if (chemin === "/ws") { const [client, ws] = Object.values(new WebSocketPair()); this.accueillir(ws); return new Response(null, { status: 101, webSocket: client }); }
    if (chemin === "/health") return json({ ok: true, app: "pokecoop", used: this.quota.requetes, limit: this.quota.plafond });
    if (chemin === "/rooms") return json([...this.salons.values()].filter(s => s.info.access === "Public" && !s.ferme && s.presents.length > 0).map(s => s.resume));
    const s = this.salons.get(chemin.slice(6).toUpperCase()); return s ? json(s.complet) : new Response(null, { status: 404 });
  }

  /** Compte une dépense. À la limite, tout le monde est déconnecté : c'est le seul moyen d'arrêter le compteur. */
  compter(unites) {
    if (!this.quota.depenser(unites, Date.now())) { for (const j of [...this.joueurs]) this.retirer(j, LIMITE); return false; }
    if (this.quota.avertir()) for (const s of this.salons.values()) s.annoncer({ t: "notice", text: "Le relais a utilisé 80 % de sa limite du jour. Le salon fermera si elle est atteinte." });
    return true;
  }

  accueillir(ws) {
    ws.binaryType = "arraybuffer"; ws.accept(); const j = new Joueur(ws); this.joueurs.add(j);
    ws.addEventListener("message", e => { if (this.joueurs.has(j) && this.compter(MESSAGE)) this.recevoir(j, e.data); else if (!this.joueurs.has(j)) this.quota.depenser(MESSAGE, Date.now()); });
    ws.addEventListener("close", () => this.retirer(j)); ws.addEventListener("error", () => this.retirer(j));
    this.menage ??= setInterval(() => this.ranger(), 5000);
  }

  recevoir(j, d) {
    const t = Date.now(), texte = typeof d === "string", taille = texte ? d.length : d.byteLength; j.jetons = Math.min(ELAN, j.jetons + (t - j.vu) * DEBIT) - taille - 64; j.vu = t;
    if (j.jetons < 0) return this.retirer(j, "Trop de données envoyées.");
    if (taille > (texte ? TEXTE_MAX : MESSAGE_MAX)) return this.retirer(j, "Message trop grand.");
    if (!texte) { if (j.salon && taille >= 3) j.salon.transmettre(j, d); else if (!j.salon) this.retirer(j); return; }
    const m = lire(d); if (m === null || typeof m !== "object") { if (!j.salon) this.retirer(j); return; }
    if (j.salon) return j.salon.ordre(j, m);
    const refus = this.placer(j, m); if (refus !== null) this.retirer(j, refus);
  }

  placer(j, m) {
    if (m.t !== "create" && m.t !== "join") return "";
    if (!(m.v >= VERSION)) return "Ce relais demande une version plus récente de PokeCoop. Mets le programme à jour.";
    if (m.t === "join") { const s = typeof m.room === "string" && this.salons.get(m.room.toUpperCase()); return s ? s.entrer(j, m) : "Ce salon n'existe pas ou a été fermé."; }
    // Sans clé réglée sur le relais, personne ne crée de salon : l'adresse seule ne doit pas suffire à consommer le quota.
    if (!this.env.CLE || m.key !== this.env.CLE) return "La clé du relais n'est pas la bonne. Vérifie l'adresse dans Réglages, partie Multijoueur.";
    if (!m.info || typeof m.info !== "object") return "";
    if (this.quota.presque) return "Le relais approche de sa limite du jour et n'ouvre plus de nouveau salon. Choisis l'accès Internet ou Même réseau.";
    if (this.salons.size >= SALONS) return "Le relais est plein, réessaie plus tard.";
    let code; do code = nouveauCode(); while (this.salons.has(code));
    const s = new Salon(code, propre(m.info), this.sql); this.salons.set(code, s); return s.entrer(j, m);
  }

  retirer(j, motif) {
    if (!this.joueurs.delete(j)) return;
    const s = j.salon; j.salon = null; s?.partir(j); j.finir(motif);
    if (this.joueurs.size === 0) { clearInterval(this.menage); this.menage = null; }
  }

  ranger() {
    const t = Date.now();
    // Un joueur connecté donne signe de vie toutes les deux secondes : au-delà, sa connexion est morte.
    for (const j of [...this.joueurs]) if (t - j.vu > (j.salon ? SILENCE : 10_000)) this.retirer(j);
    for (const [code, s] of this.salons) if (s.expirer(t)) { this.salons.delete(code); this.sql.exec("DELETE FROM salons WHERE code = ?", code); }
  }
}
