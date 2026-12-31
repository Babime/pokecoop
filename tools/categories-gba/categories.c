/* Code de PokeCoop : physique ou spéciale selon l'attaque, comme depuis la génération 4, et non plus selon son type.
   Coupé, le jeu exécute ses propres routines. Les puissances, les talents et les objets restent ceux d'Émeraude. */
typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef signed char s8; typedef int s32;

enum { MOVES = 355, MYSTERY = 9, FIRE = 10, WATER = 11, GRASS = 12, ELECTRIC = 13, ICE = 15, BUG = 6 };
enum { ATK = 1, DEF = 2, SPATK = 4, SPDEF = 5 };
enum { DOUBLE = 1, FRONTIER = 0x3F0100, HIT_BOTH = 8, EXPLOSION = 7, SOLAR_BEAM = 76, ENIGMA = 175, BURN = 0x10 };
enum { FIELD = 14, MUD_SPORT = 0xFD, WATER_SPORT = 0xFE, FOES = 2, PASSIVE = 1 << 20, NO_EFFECT = 0x29 };

typedef struct
{
    u16 species, attack, defense, speed, spAttack, spDefense, moves[4]; u32 ivs; s8 stages[8]; u8 ability, types[2], x23, pp[4];
    u16 hp; u8 level, friendship; u16 maxHP, item; u8 names[0x1C]; u32 status1, status2, otId;
} Mon;
typedef struct { u8 effect, power, type, accuracy, pp, chance, target; s8 priority; u8 flags, pad[3]; } Move;
typedef struct { u32 flags; s32 shellBell, physical, special; u8 physicalBy, specialBy; } Hurt;
_Static_assert(sizeof(Mon) == 0x58 && sizeof(Move) == 12 && sizeof(Hurt) == 20, "structures du jeu");

#define ON 0x4C505331u                       /* écrit par PokeCoop : voir EmeraldSplit.cs */
extern volatile u32 setting;
extern const Move gBattleMoves[]; extern const u8 gStatStageRatios[][2], sHoldEffectToType[17][2];
extern u32 gBattleTypeFlags, gHitMarker; extern volatile u32 gBattleControllerExecFlags;
extern u16 gBattleMovePower, gCurrentMove, gBattleWeather; extern u8 gCritMultiplier, gMoveResultFlags, gActiveBattler, gEnigmaBerries[4][28];
extern u8 *gBattlescriptCurrInstr, *gBattleStruct, **gBattleResources; extern Hurt gSpecialStatuses[4];
u8 GetItemHoldEffect(u16); u8 GetItemHoldEffectParam(u16); u8 ShouldGetStatBadgeBoost(u16 flag, u8 battler); u8 CountAliveMonsInBattle(u8);
u8 AbilityBattleEffects(u8 what, u8 battler, u8 ability, u8 special, u16 move);
s32 CalculateBaseDamage(Mon *, Mon *, u32, u16, u16, u8, u8, u8);
void Cmd_accuracycheck(void); void Cmd_datahpupdate(void); void Cmd_get_move_type_from_result(void);

/* PokeCoop y recopie le début de la fonction détournée. */
__attribute__((section(".slots"), aligned(4), used)) static const u32 slot_damage[12] = { 0 };
#define NATIVE_DAMAGE ((s32 (*)(Mon *, Mon *, u32, u16, u16, u8, u8, u8))((u32)slot_damage | 1))

/* Attaques spéciales de la génération 4, un bit par numéro (table de Platine). Les autres sont physiques ou de statut. */
static const u8 sSpecial[45] =
{
    0x00, 0x20, 0x01, 0x00, 0x00, 0x00, 0xBA, 0xFF, 0x80, 0x11, 0xBD, 0x60, 0x20, 0x00, 0x00, 0x58, 0x02, 0x04, 0x22, 0x00, 0x02, 0x20, 0x22,
    0x70, 0x11, 0x04, 0x00, 0x00, 0x02, 0xA0, 0xC8, 0xA5, 0x02, 0x00, 0x00, 0x10, 0x80, 0x01, 0x99, 0x4C, 0x58, 0x06, 0x24, 0x82, 0x07
};
static u32 Physical(u32 move) { return move >= MOVES ? 1 : !(sSpecial[move >> 3] >> (move & 7) & 1); }
static u32 OnField(u32 ability, u32 sport) { return AbilityBattleEffects(FIELD, 0, ability, sport, 0); }

static s32 Stage(s32 stat, const Mon *m, u32 i) { const u8 *r = gStatStageRatios[m->stages[i]]; return stat * r[0] / r[1]; }
static void Held(const Mon *m, u32 battler, u32 *effect, u32 *param)
{
    if (m->item == ENIGMA) { *effect = gEnigmaBerries[battler][7]; *param = gEnigmaBerries[battler][0x1A]; }
    else { *effect = GetItemHoldEffect(m->item); *param = GetItemHoldEffectParam(m->item); }
}
#define HALF(x) ((x) = 150 * (x) / 100)

/* CalculateBaseDamage, avec une seule différence : « physical » vient de l'attaque. */
__attribute__((used)) s32 Damage(Mon *a, Mon *d, u32 move, u16 side, u16 power, u8 typeOverride, u8 atk, u8 def)
{
    if (setting != ON) return NATIVE_DAMAGE(a, d, move, side, power, typeOverride, atk, def);

    u32 physical = Physical(move), type = typeOverride ? typeOverride & 0x3F : gBattleMoves[move].type, crit = gCritMultiplier;
    u32 held, param, foeHeld, foeParam; u16 strength, guard, bp = power ? power : gBattleMoves[move].power;
    Held(a, atk, &held, &param); Held(d, def, &foeHeld, &foeParam);
    u32 latis = !(gBattleTypeFlags & FRONTIER);

    strength = physical ? a->attack : a->spAttack; guard = physical ? d->defense : d->spDefense;
    if (physical && (a->ability == 37 || a->ability == 74)) strength *= 2;                                 /* Coloforce, Force Pure */
    if (ShouldGetStatBadgeBoost(physical ? 0x867 : 0x86D, atk)) strength = 110 * strength / 100;
    if (ShouldGetStatBadgeBoost(physical ? 0x86B : 0x86D, def)) guard = 110 * guard / 100;
    for (u32 i = 0; i < 17; i++) if (held == sHoldEffectToType[i][0] && type == sHoldEffectToType[i][1]) { strength = strength * (param + 100) / 100; break; }
    if (physical)
    {
        if (held == 29) HALF(strength);                                                                    /* Bandeau Choix */
        if (foeHeld == 64 && d->species == 132) guard *= 2;                                                /* Poudre Métal */
        if (held == 65 && (a->species == 104 || a->species == 105)) strength *= 2;                         /* Masse Os */
    }
    else
    {
        if (held == 34 && latis && (a->species == 407 || a->species == 408)) HALF(strength);               /* Rosée Âme */
        if (foeHeld == 34 && latis && (d->species == 407 || d->species == 408)) HALF(guard);
        if (held == 35 && a->species == 373) strength *= 2;                                                /* Dent Océan */
        if (foeHeld == 36 && d->species == 373) guard *= 2;                                                /* Écaille Océan */
        if (held == 45 && a->species == 25) strength *= 2;                                                 /* Balle Lumière */
    }
    if (d->ability == 47 && (type == FIRE || type == ICE)) strength /= 2;                                  /* Isograisse */
    if (physical)
    {
        if (a->ability == 55) HALF(strength);                                                              /* Agitation */
        if (a->ability == 62 && a->status1) HALF(strength);                                                /* Cran */
        if (d->ability == 63 && d->status1) HALF(guard);                                                   /* Écaille Spéciale */
    }
    else if ((a->ability == 57 && OnField(58, 0)) || (a->ability == 58 && OnField(57, 0))) HALF(strength); /* Plus, Minus */
    if (type == ELECTRIC && OnField(0, MUD_SPORT)) bp /= 2;
    if (type == FIRE && OnField(0, WATER_SPORT)) bp /= 2;
    if (a->hp <= a->maxHP / 3 && ((type == GRASS && a->ability == 65) || (type == FIRE && a->ability == 66) || (type == WATER && a->ability == 67) || (type == BUG && a->ability == 68)))
        HALF(bp);
    if (physical && gBattleMoves[gCurrentMove].effect == EXPLOSION) guard /= 2;
    gBattleMovePower = bp;
    if (type == MYSTERY) return 2;

    /* Un coup critique ignore les baisses de l'attaquant et les hausses du défenseur. */
    u32 up = physical ? ATK : SPATK, down = physical ? DEF : SPDEF;
    s32 damage = crit == 2 && a->stages[up] <= 6 ? strength : Stage(strength, a, up);
    damage = damage * bp * (2 * a->level / 5 + 2);
    s32 wall = crit == 2 && d->stages[down] >= 6 ? guard : Stage(guard, d, down);
    damage = wall ? damage / wall / 50 : 0;                                                                /* comme la division du jeu */
    if (physical && (a->status1 & BURN) && a->ability != 62) damage /= 2;
    u32 two = (gBattleTypeFlags & DOUBLE) && CountAliveMonsInBattle(FOES) == 2;
    if ((side & (physical ? 1 : 2)) && crit == 1) damage = two ? 2 * (damage / 3) : damage / 2;            /* Protection, Mur Lumière */
    if (two && gBattleMoves[move].target == HIT_BOTH) damage /= 2;
    if (physical && !damage) damage = 1;

    u32 weather = gBattleWeather;
    if (weather && !OnField(13, 0) && !OnField(77, 0))                                                     /* Ciel Gris, Air Lock */
    {
        if (weather & 1) { if (type == FIRE) damage /= 2; else if (type == WATER) damage = 15 * damage / 10; }
        if ((weather & 0x9F) && gCurrentMove == SOLAR_BEAM) damage /= 2;
        if (weather & 0x60) { if (type == FIRE) damage = 15 * damage / 10; else if (type == WATER) damage /= 2; }
    }
    if (type == FIRE && (((u32 *)gBattleResources[1])[atk] & 1)) damage = 15 * damage / 10;                /* Torche */
    return damage + 2;
}
/* Le détour passe par r3, qui porte ici un paramètre : il attend dans r12. */
__asm__(".syntax unified\n.text\n.thumb\n.align 2\n.global DamageEntry\n.thumb_func\nDamageEntry:\n mov r3, r12\n b Damage\n");
extern s32 DamageEntry(void);

/* Ces deux commandes ne lisent le type que pour savoir si l'attaque est physique : le jeu leur laisse un type provisoire, on s'en sert. */
#define DYNAMIC_TYPE gBattleStruct[0x13]
static void WithCategory(u32 move, void (*native)(void))
{
    u8 real = DYNAMIC_TYPE; DYNAMIC_TYPE = 0x80 | (Physical(move) ? 0 : FIRE); native(); DYNAMIC_TYPE = real;
}
/* Agitation ne rend moins précises que les attaques physiques. */
void AccuracyCheck(void)
{
    u32 move = gBattlescriptCurrInstr[5] | gBattlescriptCurrInstr[6] << 8; if (!move) move = gCurrentMove;
    if (setting != ON || move >= MOVES) Cmd_accuracycheck(); else WithCategory(move, Cmd_accuracycheck);
}
/* Riposte et Voile Miroir : quels dégâts ont été reçus. */
void UpdateHp(void)
{
    if (setting != ON || gBattleControllerExecFlags) { Cmd_datahpupdate(); return; }
    u32 move = gCurrentMove, hit = !(gHitMarker & PASSIVE) && !(gMoveResultFlags & NO_EFFECT); WithCategory(move, Cmd_datahpupdate);
    /* Le jeu ne dégèle la cible que sur des dégâts « spéciaux » : le feu physique (Poing-Feu, Roue de Feu…) doit encore le faire. */
    if (hit && move < MOVES && gBattleMoves[move].type == FIRE && Physical(move)) { Hurt *h = &gSpecialStatuses[gActiveBattler]; if (h->physical) h->special = h->physical; }
}
/* L'IA ne demande le type de la dernière attaque que pour choisir entre défense physique et spéciale. */
void AiMoveType(void)
{
    s32 *result = (s32 *)(gBattleResources[5] + 8); u32 move = *result; Cmd_get_move_type_from_result();
    if (setting == ON && move < MOVES) *result = Physical(move) ? 0 : FIRE;
}

/* Lue par PokeCoop, qui pose les détours. Même table que tools/duo-gba ; sorte 4 : la fonction reçoit un paramètre dans r3. */
typedef struct { u32 kind; const void *at, *to, *back; } Hook;
extern const u32 gBattleScriptingCommandsTable[], sBattleAICmdTable[];
__attribute__((section(".table"), used)) const struct { u32 magic, version, count; volatile u32 *mailbox; Hook hooks[4]; } gTable =
{
    ON, 1, 4, &setting,
    {
        { 4, CalculateBaseDamage, DamageEntry, slot_damage },
        { 2, &gBattleScriptingCommandsTable[0x01], AccuracyCheck, Cmd_accuracycheck },
        { 2, &gBattleScriptingCommandsTable[0x0C], UpdateHp, Cmd_datahpupdate },
        { 2, &sBattleAICmdTable[0x4E], AiMoveType, Cmd_get_move_type_from_result },
    }
};
