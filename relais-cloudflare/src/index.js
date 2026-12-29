import { prochainJour } from "./quota.js";
export { Relais } from "./relais.js";

// Quand le plafond du jour est atteint, le Worker répond seul : l'objet durable n'est plus dérangé.
let fermeJusque = 0;

export default {
  async fetch(requete, env) {
    const chemin = new URL(requete.url).pathname, ws = requete.headers.get("upgrade")?.toLowerCase() === "websocket";
    const connu = requete.method === "GET" && (chemin === "/ws" ? ws : chemin === "/health" || chemin === "/rooms" || /^\/room\/[A-Za-z0-9]{6}$/.test(chemin));
    if (!connu) return new Response(null, { status: 404 });
    if (Date.now() < fermeJusque) return new Response(null, { status: 429 });
    // Un seul objet pour tout le relais : un seul compteur, donc un seul plafond.
    const r = await env.RELAIS.get(env.RELAIS.idFromName("relais"), { locationHint: "weur" }).fetch(requete);
    if (r.status === 429) fermeJusque = prochainJour(Date.now());
    return r;
  },
};
