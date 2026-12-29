// Compteur du jour. L'unité est le vingtième de requête, car Cloudflare compte 20 messages reçus pour une requête.
// Une connexion ou une question HTTP compte deux requêtes : une pour le Worker, une pour l'objet durable. Cloudflare a un quota
// séparé pour chacun ; additionner les deux compte donc toujours un peu trop, jamais trop peu.
export const PLAFOND_MAX = 100_000;
export const MESSAGE = 1, REQUETE = 40;
const JOUR = 86_400_000;

export class Quota {
  #memoire; #jour = -1; #utilise = 0; #reserve = 0; #averti = false;

  /** @param memoire { lire(): {jour, reserve} | null, ecrire(jour, reserve) } */
  constructor(memoire, plafond, maintenant) {
    // Un réglage illisible ou trop grand ne peut pas dépasser le maximum.
    const p = Math.floor(Number(plafond)); this.plafond = p > 0 ? Math.min(p, PLAFOND_MAX) : PLAFOND_MAX;
    this.#memoire = memoire; const m = memoire.lire();
    // Après un redémarrage, tout ce qui était réservé est tenu pour consommé.
    if (m) { this.#jour = m.jour; this.#utilise = this.#reserve = m.reserve; }
    this.#passerLeJour(maintenant);
  }

  /** Vrai s'il reste de quoi continuer. */
  depenser(unites, maintenant) {
    this.#passerLeJour(maintenant); this.#utilise += unites;
    if (this.#utilise > this.#reserve) {
      // Noté d'avance et par blocs : un arrêt brutal ne fait rien oublier, et on n'écrit que quelques centaines de fois par jour.
      this.#reserve = this.#utilise + Math.ceil(this.plafond / 250) * 20; this.#memoire.ecrire(this.#jour, this.#reserve);
    }
    return !this.ferme;
  }

  get requetes() { return Math.ceil(this.#utilise / 20); }
  /** Arrêt avant le plafond : la marge couvre les messages déjà en route et les refus. */
  get ferme() { return this.requetes >= this.plafond * 0.96; }
  /** Plus de nouveau salon : ce qui reste sert à finir les parties en cours. */
  get presque() { return this.requetes >= this.plafond * 0.9; }
  /** Vrai une seule fois par jour, à 80 %. */
  avertir() { if (this.#averti || this.requetes < this.plafond * 0.8) return false; return this.#averti = true; }

  #passerLeJour(maintenant) {
    const j = Math.floor(maintenant / JOUR);
    if (j > this.#jour) { this.#jour = j; this.#utilise = this.#reserve = 0; this.#averti = false; }
  }
}

/** Prochaine remise à zéro chez Cloudflare : minuit UTC. */
export const prochainJour = maintenant => (Math.floor(maintenant / JOUR) + 1) * JOUR;
