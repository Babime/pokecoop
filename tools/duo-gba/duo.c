// Combat à deux de PokeCoop pour Pokémon Émeraude (GBA, Thumb).
//
// Ce programme est ajouté à une copie en mémoire de la ROM. Il ne fait rien tant que PokeCoop ne lève pas
// « allow » dans la boîte aux lettres. Principe : le jeu sait déjà faire un combat à quatre avec un allié
// (combat avec Pierre). Le meneur joue ce combat pour de vrai ; l'allié y est le partenaire, dont on attend les choix.
// Chez l'invité, le moteur de combat est arrêté : il exécute les ordres d'affichage du meneur et renvoie ses choix.
// Chacun joue chez lui son expérience, son argent et la fin du combat.
//
// Les noms des fonctions du jeu sont ceux de la communauté ; leurs adresses sont dans jeux/*.ld.

typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef signed char s8; typedef short s16; typedef int s32;
typedef void (*Fn)(void);
#define NULL ((void *)0)

// ---- Le jeu --------------------------------------------------------------------------------------------

typedef struct { u8 b[100]; } Mon;
typedef struct { u8 b[0x58]; } BMon;
typedef struct { u16 version, a; u32 tid; u8 name[8]; u8 c[3]; u8 gender; u32 type; u16 id, language; } LinkPlayer;

extern u32 gBattleTypeFlags, gBattleControllerExecFlags; extern s32 gBattleMoveDamage;
extern u8 gBattleBufferA[4][0x200], gBattleBufferB[4][0x200];
extern u8 gActiveBattler, gBattlerAttacker, gBattlerTarget, gBattlerFainted, gEffectBattler, gAbsentBattlerFlags, gBattleOutcome, gCurrentActionFuncId;
extern u8 gSentPokesToOpponent[2]; extern u16 gBattlerPartyIndexes[4]; extern BMon gBattleMons[4]; extern u8 gBattleCommunication[8];
extern u8 *gBattleStruct; extern u8 gBattleScripting[]; extern const u8 *gBattlescriptCurrInstr;
extern Mon gPlayerParty[6], gEnemyParty[6]; extern u8 gPlayerPartyCount;
extern LinkPlayer gLinkPlayers[5]; extern u16 gTrainerBattleOpponent_A, gTrainerBattleOpponent_B, gPartnerTrainerId, sTrainerBattleMode;
extern const u8 *sTrainerADefeatSpeech, *sTrainerBDefeatSpeech, *sTrainerBattleEndScript; extern u16 gSpecialVar_LastTalked;
extern u8 sLockFieldControls, gPaletteFade[12], gPlayerAvatar[0x24]; extern u8 *gSaveBlock1Ptr, *gSaveBlock2Ptr;
extern struct { Fn cb1, cb2, saved, vblank; u8 pad[0x1C]; u16 held, pressed; } gMain;
extern Fn gBattleMainFunc, gBattlerControllerFuncs[4], gFieldCallback; extern u8 gBattlerSpriteIds[4]; extern u8 gSprites[][0x44];
extern u8 gHealthboxSpriteIds[4], gSideTimers[2][12];
extern const u8 gTrainers[][0x28]; extern const u8 BattleScript_GiveExp[];
extern const u8 sText_InGamePartnerSentOutZGoN[], sText_LinkPartnerSentOutPkmnGoPkmn[], sText_TwoTrainersWantToBattle[], sText_Trainer1WantsToBattle[], sText_TwoTrainersSentPkmn[], sText_Trainer1SentOutTwoPkmn[];

u32 HandleLinkConnection(void); void CallCallbacks(void); void SetMainCallback2(Fn); u32 GetMonData3(Mon *, u32 field, u8 *);
void CreateBattleStartTask(u8 transition, u16 song); u8 GetTrainerBattleTransition(void); void IncrementGameStat(u8); void TryUpdateGymLeaderRematchFromTrainer(void);
void CB2_InitBattleInternal(void); void CB2_Overworld(void); void CB1_Overworld(void); void CB2_EndWildBattle(void); void CB2_WhiteOut(void); void CB2_ReturnToFieldContinueScriptPlayMapMusic(void);
void LockPlayerFieldControls(void); void UnlockPlayerFieldControls(void); u8 ScriptContext_IsEnabled(void); void ScriptContext_SetupScript(const u8 *); void ScriptContext_Stop(void);
void FreezeObjectEvents(void); void StopPlayerAvatar(void); void SetBattledTrainersFlags(void); void RegisterTrainerInMatchCall(void); s32 GetTrainerMatchCallId(s32);
u8 FlagGet(u16); u32 GetSafariZoneFlag(void); u8 IsPlayerDefeated(u32);
void SetControllerToLinkPartner(void); void SetControllerToPlayer(void); void PlayerPartnerBufferRunCommand(void); void BattleMainCB2(void);
void BattleStartClearSetData(void); void BattleScriptExecute(const u8 *); void HandleEndTurn_BattleWon(void); void HandleEndTurn_BattleLost(void); void HandleEndTurn_FinishBattle(void);
void Cmd_getexp(void); void Cmd_checkteamslost(void); void Cmd_getmoneyreward(void); void OpponentHandleDrawTrainerPic(void);
void UpdateHealthboxAttribute(u8 sprite, Mon *, u8 what); u8 ExecuteTableBasedItemEffect(Mon *, u16 item, u8 place, u8 move);
u16 SpeciesToNationalPokedexNum(u16); void HandleSetPokedexFlag(u16 num, u8 what, u32 pid);

enum { DOUBLE = 1, LINK = 2, TRAINER = 8, MULTI = 0x40, TWO = 0x8000, ALLY = 0x400000 };
enum { ALLY_ID = 0xC03, TRAINERS = 855, LEADER = 0x20, ELITE = 0x1F, CHAMPION = 0x26, NORMAN = 269 };
enum { C_SWITCHIN = 5, C_ACTION = 0x12, C_YESNO = 0x13, C_MOVE = 0x14, C_BAG = 0x15, C_MON = 0x16, CMDS = 0x39 };
enum { WON = 1, LOST = 2, DREW = 3, TELEPORTED = 5 };
enum { D_SPECIES = 11 };
#define NEWKEYS gMain.pressed
#define EXPSTATE gBattleScripting[0x1C]
#define EXPMON gBattleStruct[0x10]
#define EXPBATTLER gBattleStruct[0x8F]
#define SENTIN gBattleStruct[0x53]
#define MONEYMULT gBattleStruct[0x4A]

// ---- Boîte aux lettres (partagée avec PokeCoop : voir DuoMailbox.cs) -------------------------------------

#define MAGIC 0x314F5544 // « DUO1 »
#define RING 4096
enum { FREE, ASKING, JOINING, BATTLE, ENDING };
enum { NONE, LEAD, GUEST };
enum { M_ORDER = 1, M_EXP, M_END, M_CHOICE, M_EXPDONE, M_ASK, M_ACCEPT, M_REFUSE, M_START, M_CANCEL, M_FIGHT, M_ITEM };
enum { ALLOW_TRAINERS = 1, ALLOW_LEADERS = 2, PARTNER_NEAR = 8 };

typedef struct { u8 type, battle, battler, busy; u16 size; u8 idle, attacker, target, absent, effect, seq; } Head; // 12 octets
typedef struct { u32 head, tail; u8 d[RING]; } Ring;                                                             // un octet reste libre
typedef struct { u16 a, b; u8 two, single, mode, env, transition, leader, map[2]; u16 talked; const u8 *story; u32 storySum; LinkPlayer who; Mon ally[3], foes[6]; u8 textA[256], textB[256]; } Start;
typedef struct { u16 a, b; u8 two, leader, map[2]; } Ask;
typedef struct { LinkPlayer who; Mon mons[3]; } Accept;
typedef struct { u8 fainted, sent[2], pad; BMon mons[4]; } Exp;
typedef struct { Mon mons[3]; BMon active; } ExpDone;
typedef struct { u8 outcome, money; } End;
typedef struct { BMon mons[4]; u32 mist; } Fight;                 // l'état du combat, avant d'ouvrir le sac
typedef struct { u8 place, mist, pad[2]; Mon mon; BMon active; } Item; // le Pokémon soigné et celui qui combat, après un objet

typedef struct
{
    u32 magic;
    u8 state, role, ready, party;       // 4  : écrits par le jeu. party : 0 normale, 1 mêlée, 2 en cours de remise en place
    u8 life, allow; u16 wait;           // 8  : écrits par PokeCoop. life : images restantes avant de croire la liaison coupée
    u8 own, lost, battle, outcome;      // 12
    u8 slots[3], count;                 // 16 : place d'origine des Pokémon engagés
    u8 single, local, pending, askSeq;  // 20
    u8 choiceOk, expWait, expOk, running;
    u16 timer, idle; u32 lastExec; u8 seq, itemOk, pad, env;
    u8 choice[8]; Fn saved; u16 oppB; u8 ask, used; u32 calls; // ask : question posée à l'invité ; used : place du Pokémon soigné, plus 1
    Mon backup[6];
    ExpDone exp; Start start;
    Ring tx, rx;
    Mon tmp[6]; Accept acc; Exp fight; // la pile du jeu est trop petite pour les garder dans les fonctions
} Duo;
#define D (*(Duo *)0x0203D000)
#define ITEM (*(Item *)D.tmp) // ne sert qu'au départ d'un combat
_Static_assert(sizeof(Head) == 12, "en-tête"); _Static_assert(sizeof(Duo) <= 0x2F40, "trop grand : les déplacements et le MultiXP écrivent juste après"); _Static_assert(sizeof(Item) <= sizeof(Mon) * 6, "objet"); _Static_assert(sizeof(LinkPlayer) == 0x1C, "joueur");
_Static_assert(__builtin_offsetof(Duo, backup) == 60 && __builtin_offsetof(Duo, tx) == 2512 && __builtin_offsetof(Duo, rx) == 6616 && sizeof(Start) == 1464, "à reporter dans DuoMailbox.cs");

// ---- Accroches --------------------------------------------------------------------------------------------

// Lue par PokeCoop, qui pose les détours. Genre 0 : détour avec retour possible ; 1 : remplacement ; 2 : pointeur dans une table ; 3 : pareil, en gardant la fonction déjà en place.
typedef struct { u32 kind; const void *at; const void *to; void *back; } Hook;
#define SLOT(n) __attribute__((section(".slots"), aligned(4), used)) static const u32 slot_##n[10] = { 0 }
#define ORIG(n, t) ((t)((u32)slot_##n | 1))
SLOT(party); SLOT(controllers); SLOT(partner); SLOT(transfer); SLOT(item); SLOT(text); SLOT(name); SLOT(env); SLOT(preinit); SLOT(id); SLOT(standby);
// Suite de l'expérience : la commande du jeu, ou le MultiXP de PokeCoop (tools/experience-gba) s'il est déjà posé.
__attribute__((section(".slots"), aligned(4), used)) static const volatile Fn next_getexp = Cmd_getexp;

static void Copy(void *to, const void *from, u32 n) { u8 *a = to; const u8 *b = from; if (!(((u32)a | (u32)b | n) & 3)) { u32 *x = to; const u32 *y = from; for (n >>= 2; n; n--) *x++ = *y++; } else while (n--) { *a++ = *b++; __asm__(""); } }
static void Zero(void *to, u32 n) { u8 *a = to; while (n--) { *a++ = 0; __asm__(""); } }
static u32 Sum(const u8 *p, u32 n) { u32 s = 5381; while (n--) s = s * 33 + *p++; return s; }

static u32 Room(Ring *r) { return (r->tail - r->head - 1) & (RING - 1); }
static u32 Used(Ring *r) { return (r->head - r->tail) & (RING - 1); }
static void Put(Ring *r, u32 *at, const void *p, u32 n) { const u8 *b = p; while (n--) { r->d[*at] = *b++; *at = (*at + 1) & (RING - 1); } }
static void Get(Ring *r, u32 at, void *p, u32 n) { u8 *b = p; at &= RING - 1; while (n--) { *b++ = r->d[at]; at = (at + 1) & (RING - 1); } }

static u32 Gone(void) { return D.lost || !D.life; }

static u32 Send2(u32 type, u32 battler, const void *p, u32 n, const void *q, u32 m)
{
    Head h; u32 at = D.tx.head;
    if (Gone()) return 0;
    if (Room(&D.tx) < sizeof h + n + m) { D.lost = 1; return 0; }
    h.type = type; h.battle = D.battle; h.battler = battler; h.busy = gBattleControllerExecFlags & 15; h.size = n + m; h.idle = D.idle > 90 ? 90 : D.idle;
    h.attacker = gBattlerAttacker; h.target = gBattlerTarget; h.absent = gAbsentBattlerFlags; h.effect = gEffectBattler; h.seq = ++D.seq;
    Put(&D.tx, &at, &h, sizeof h); Put(&D.tx, &at, p, n); if (m) Put(&D.tx, &at, q, m); D.tx.head = at; D.idle = 0; return h.seq;
}
static u32 Send(u32 type, u32 battler, const void *p, u32 n) { return Send2(type, battler, p, n, NULL, 0); }

/// Prochain message entier, sans le retirer.
static u32 Peek(Head *h) { u32 n = Used(&D.rx); if (n < sizeof *h) return 0; Get(&D.rx, D.rx.tail, h, sizeof *h); if (h->size > RING / 2) { D.lost = 1; D.rx.tail = D.rx.head; return 0; } return n >= sizeof *h + h->size; }
static void Body(void *p, u32 max, Head *h) { Get(&D.rx, D.rx.tail + sizeof *h, p, h->size < max ? h->size : max); }
static void Drop(Head *h) { D.rx.tail = (D.rx.tail + sizeof *h + h->size) & (RING - 1); }

// ---- Équipes -----------------------------------------------------------------------------------------------

/// En état de se battre : lu dans la partie non chiffrée (existe, ni œuf ni abîmé, PV), pour ne jamais ouvrir un Pokémon hors du combat.
static u32 Valid(Mon *m) { return (m->b[0x13] & 7) == 2 && *(u16 *)&m->b[0x56]; }

/// Les trois premiers Pokémon en état de se battre ; note leur place.
static u32 Pick(Mon *to)
{
    u32 i, n = 0; Zero(to, sizeof(Mon) * 3); for (i = 0; i < 3; i++) D.slots[i] = 0xFF;
    for (i = 0; i < 6 && n < 3; i++) if (Valid(&gPlayerParty[i])) { D.slots[n] = i; Copy(&to[n++], &gPlayerParty[i], sizeof(Mon)); }
    return n;
}

static void Mix(u32 own, Mon *ally)
{
    Mon *mine = D.tmp; u32 i; Pick(mine);
    Copy(D.backup, gPlayerParty, sizeof D.backup); D.count = gPlayerPartyCount; D.own = own; D.party = 1;
    for (i = 0; i < 3; i++) { Copy(&gPlayerParty[own + i], &mine[i], sizeof(Mon)); Copy(&gPlayerParty[(own ^ 3) % 6 + i], &ally[i], sizeof(Mon)); }
    gPlayerPartyCount = 6;
}

static void Restore(u32 keep)
{
    u32 i; if (!D.party) return;
    if (keep && D.party == 1) for (i = 0; i < 3; i++) if (D.slots[i] < 6 && GetMonData3(&gPlayerParty[D.own + i], D_SPECIES, NULL)) Copy(&D.backup[D.slots[i]], &gPlayerParty[D.own + i], sizeof(Mon));
    D.party = 2; Copy(gPlayerParty, D.backup, sizeof D.backup); gPlayerPartyCount = D.count; D.party = 0;
}

static void Me(LinkPlayer *p, u32 id) { Zero(p, sizeof *p); p->version = 3; p->tid = *(u16 *)(gSaveBlock2Ptr + 10); Copy(p->name, gSaveBlock2Ptr, 7); p->name[7] = 0xFF; p->gender = gSaveBlock2Ptr[8]; p->id = id; p->language = 2; }

/// 0 : moi, 1 : l'ami, 2 et 3 : les places adverses. Le jeu s'en sert pour les noms et les silhouettes de dos.
static void Players(LinkPlayer *friend, u32 mine)
{
    Me(&gLinkPlayers[0], mine); Copy(&gLinkPlayers[1], friend, sizeof *friend); gLinkPlayers[1].name[7] = 0xFF; gLinkPlayers[1].gender &= 1; gLinkPlayers[1].version = 3; gLinkPlayers[1].id = mine ^ 2;
    Zero(&gLinkPlayers[2], sizeof(LinkPlayer) * 2); gLinkPlayers[2].id = 1; gLinkPlayers[3].id = 3; gLinkPlayers[2].name[0] = gLinkPlayers[3].name[0] = 0xFF;
}

// ---- Départ ------------------------------------------------------------------------------------------------

static void SoloBattle(void) { D.state = FREE; D.role = NONE; D.lost = 0; CreateBattleStartTask(GetTrainerBattleTransition(), 0); IncrementGameStat(7); IncrementGameStat(9); TryUpdateGymLeaderRematchFromTrainer(); }

static u32 IsLeader(u32 t) { u32 c = gTrainers[t][1]; return c == LEADER || c == ELITE || c == CHAMPION; }

static u32 Eligible(void)
{
    u32 a = gTrainerBattleOpponent_A, b = gTrainerBattleOpponent_B, two = gBattleTypeFlags & TWO;
    if (D.state != FREE || D.party || Gone() || !(D.allow & PARTNER_NEAR) || (gBattleTypeFlags & ~(TRAINER | DOUBLE | TWO)) || !a || a >= TRAINERS || (two && (!b || b >= TRAINERS))) return 0;
    if (sTrainerBattleMode > 8 || !(D.allow & (IsLeader(a) ? ALLOW_LEADERS : ALLOW_TRAINERS))) return 0;
    if (!two && *(u32 *)&gTrainers[a][0x20] < 2) return 0;
    return Pick(D.tmp);
}

void Duo_TrainerBattle(void)
{
    Ask q;
    if (D.magic == MAGIC && D.state == FREE) D.lost = 0;
    if (D.magic != MAGIC || !Eligible()) { SoloBattle(); return; }
    q.a = gTrainerBattleOpponent_A; q.b = gTrainerBattleOpponent_B; q.two = (gBattleTypeFlags & TWO) != 0; q.leader = IsLeader(q.a); q.map[0] = gSaveBlock1Ptr[4]; q.map[1] = gSaveBlock1Ptr[5];
    D.battle++; D.role = LEAD; D.seq = 0; D.timer = 0; D.rx.tail = D.rx.head;
    if (!Send(M_ASK, 0, &q, sizeof q)) { SoloBattle(); return; }
    D.state = ASKING;
}

static void Setup(u32 role)
{
    gBattleTypeFlags = TRAINER | DOUBLE | MULTI | ALLY | TWO; gPartnerTrainerId = ALLY_ID;
    D.role = role; D.state = BATTLE; D.local = D.pending = D.choiceOk = D.expWait = D.expOk = D.running = D.outcome = D.used = D.itemOk = 0; D.idle = 0; D.lastExec = 0; gBattleOutcome = 0; gBattleControllerExecFlags = 0;
}

static void CopyText(u8 *to, const u8 *from) { u32 i = 0; if (from) for (; i < 255 && from[i] != 0xFF; i++) to[i] = from[i]; to[i] = 0xFF; }

typedef u8 (*MakeParty)(Mon *, u16, u8);
static void EndLead(void);

static void StartLead(void)
{
    Start *s = &D.start; u32 i, n, two = (gBattleTypeFlags & TWO) != 0;
    Zero(s, sizeof *s); s->a = gTrainerBattleOpponent_A; s->b = two ? gTrainerBattleOpponent_B : s->a; s->two = two; s->single = !two; s->mode = sTrainerBattleMode; s->leader = IsLeader(s->a);
    s->map[0] = gSaveBlock1Ptr[4]; s->map[1] = gSaveBlock1Ptr[5]; s->talked = gSpecialVar_LastTalked; s->story = sTrainerBattleEndScript; if (s->story) s->storySum = Sum(s->story, 64);
    CopyText(s->textA, sTrainerADefeatSpeech); CopyText(s->textB, two ? sTrainerBDefeatSpeech : NULL); s->env = ORIG(env, u8 (*)(void))();
    n = ORIG(party, MakeParty)(gEnemyParty, s->a, 1);
    if (two) ORIG(party, MakeParty)(&gEnemyParty[3], s->b, 0);
    else { Copy(D.tmp, gEnemyParty, sizeof D.tmp); Zero(gEnemyParty, sizeof D.tmp); for (i = 0; i < n && i < 6; i++) Copy(&gEnemyParty[(i & 1) * 3 + (i >> 1)], &D.tmp[i], sizeof(Mon)); } // un seul dresseur : une place sur deux
    Copy(s->foes, gEnemyParty, sizeof s->foes); Me(&s->who, 0); D.oppB = gTrainerBattleOpponent_B;
    s->transition = GetTrainerBattleTransition(); D.single = s->single; Mix(0, D.acc.mons); Copy(s->ally, gPlayerParty, sizeof s->ally);
    if (!Send(M_START, 0, s, sizeof *s)) { Restore(0); SoloBattle(); return; }
    gTrainerBattleOpponent_B = s->b; Players(&D.acc.who, 0); Setup(LEAD); D.saved = gMain.saved; gMain.saved = EndLead;
    CreateBattleStartTask(s->transition, 0); IncrementGameStat(7); IncrementGameStat(9); TryUpdateGymLeaderRematchFromTrainer();
}

static void EndGuest(void);
static void StartGuest(void)
{
    Start *s = &D.start; D.single = s->single; D.env = s->env;
    gTrainerBattleOpponent_A = s->a; gTrainerBattleOpponent_B = s->b; sTrainerADefeatSpeech = s->textA; sTrainerBDefeatSpeech = s->textB;
    Mix(3, s->ally); Copy(gEnemyParty, s->foes, sizeof s->foes); Players(&s->who, 2); Setup(GUEST); gMain.saved = EndGuest;
    FreezeObjectEvents(); StopPlayerAvatar(); CreateBattleStartTask(s->transition, 0); IncrementGameStat(7); IncrementGameStat(9);
}

// ---- Fin ---------------------------------------------------------------------------------------------------

static void Leave(u32 keep) { D.outcome = gBattleOutcome; Restore(keep); D.role = NONE; D.state = FREE; D.pending = 0; gBattleTypeFlags = TRAINER; gPartnerTrainerId = 0; }

static void EndLead(void) { Fn f = D.saved; gTrainerBattleOpponent_B = D.oppB; Leave(1); SetMainCallback2(f); }

/// L'invité est crédité du dresseur. Un champion raconte la suite de son histoire seulement si l'invité est dans la même salle
/// et ne l'a pas encore battu. Les autres combats qui font avancer un scénario restent à refaire chez lui.
static void EndGuest(void)
{
    Start *s = &D.start; u32 lost = D.lost, mode = s->mode, won = gBattleOutcome == WON && !lost, here = s->map[0] == gSaveBlock1Ptr[4] && s->map[1] == gSaveBlock1Ptr[5];
    Leave(!lost); if (lost) gBattleOutcome = TELEPORTED; D.rx.tail = D.rx.head;
    if (won && !FlagGet(0x500 + s->a) && mode != 5 && mode != 7)
    {
        if (s->single) gTrainerBattleOpponent_B = 0;
        if (s->leader)
        {
            if (here && s->story && gTrainers[s->a][1] != CHAMPION && (s->a != NORMAN || (FlagGet(0x867) && FlagGet(0x868) && FlagGet(0x869) && FlagGet(0x86A))) && Sum(s->story, 64) == s->storySum)
            {
                RegisterTrainerInMatchCall(); SetBattledTrainersFlags(); gSpecialVar_LastTalked = s->talked;
                ScriptContext_SetupScript(s->story); ScriptContext_Stop(); SetMainCallback2(CB2_ReturnToFieldContinueScriptPlayMapMusic); return;
            }
        }
        else if (mode == 0 || mode == 4 || (mode != 3 && GetTrainerMatchCallId(s->a) >= 0)) { RegisterTrainerInMatchCall(); SetBattledTrainersFlags(); }
    }
    SetMainCallback2(CB2_EndWildBattle);
}

void Duo_EndTurn(void)
{
    if (D.role == LEAD) { End e; e.outcome = gBattleOutcome; e.money = MONEYMULT; Send(M_END, 0, &e, sizeof e); D.local = 1; D.state = ENDING; if (D.single) gBattleTypeFlags &= ~TWO; }
    if ((gBattleOutcome & 0x7F) == WON) HandleEndTurn_BattleWon(); else HandleEndTurn_BattleLost();
}

// ---- Sac ----------------------------------------------------------------------------------------------------------
// Le jeu applique l'objet dès le choix, chez celui qui l'utilise : on envoie le Pokémon soigné et celui qui combat.

/// Vrai si l'objet ne fait rien. Il ne sert qu'à ses propres Pokémon : l'ami soigne les siens.
u8 Duo_Item(Mon *m, u16 item, u8 place, u8 move)
{
    u32 r, absent = gAbsentBattlerFlags; if (!D.role || D.state != BATTLE) return ORIG(item, u8 (*)(Mon *, u16, u8, u8))(m, item, place, move);
    if (place < D.own || place >= D.own + 3) return 1;
    r = ORIG(item, u8 (*)(Mon *, u16, u8, u8))(m, item, place, move); gAbsentBattlerFlags = absent; // un Rappel ne remet pas l'ami debout
    if (!r) D.used = place + 1;
    return r;
}

static void SendItem(void)
{
    Item *t = &ITEM; u32 b = D.own ? 2 : 0; t->place = D.used - 1; t->mist = gSideTimers[0][4]; Copy(&t->mon, &gPlayerParty[t->place], sizeof(Mon)); Copy(&t->active, &gBattleMons[b], sizeof(BMon));
    D.used = 0; Send(M_ITEM, b, t, sizeof *t);
}

/// L'ami, à la place b, vient d'utiliser un objet.
static void TakeItem(u32 b)
{
    Item *t = &ITEM; u32 i = t->place; if (i >= 6 || (i >= 3) != (b == 2) || *(u32 *)&t->mon != *(u32 *)&gPlayerParty[i] || *(u16 *)&t->active != *(u16 *)&gBattleMons[b]) return;
    Copy(&gPlayerParty[i], &t->mon, sizeof(Mon)); Copy(&gBattleMons[b], &t->active, sizeof(BMon)); gSideTimers[0][4] = t->mist;
    if (gBattlerPartyIndexes[b] == i && !(gAbsentBattlerFlags & (1u << b))) UpdateHealthboxAttribute(gHealthboxSpriteIds[b], &gPlayerParty[i], 0);
}

// ---- Invité : exécute les ordres du meneur ---------------------------------------------------------------------

static u32 IsChoice(u32 c) { return c == C_ACTION || c == C_YESNO || c == C_MOVE || c == C_BAG || c == C_MON; }

static void GuestMain(void)
{
    Head h; u32 b, c;
    if (Gone())
    {
        if (gMain.cb2 != BattleMainCB2 || (gPaletteFade[7] & 0x80)) return;
        D.lost = 1; D.state = ENDING; gBattleOutcome = TELEPORTED; gCurrentActionFuncId = 12; gBattleMainFunc = HandleEndTurn_FinishBattle; return;
    }
    if (D.running) { D.running = 0; Copy(D.exp.mons, &gPlayerParty[3], sizeof D.exp.mons); Copy(&D.exp.active, &gBattleMons[2], sizeof(BMon)); Send(M_EXPDONE, 2, &D.exp, sizeof D.exp); }
    if (D.pending && !(gBattleControllerExecFlags & 4))
    {
        u8 *r = gBattleBufferB[2]; c = D.ask; // l'ordre reçu a pu être recouvert par l'objet utilisé
        if (c == C_ACTION && r[1] == 3) gBattleControllerExecFlags |= 4; // fuite : le menu reste ouvert
        else { D.pending = 0; if (c == C_BAG && D.used && (r[1] | r[2])) SendItem(); D.used = 0; { u8 m[12]; m[0] = D.askSeq; m[1] = c; m[2] = m[3] = 0; Copy(m + 4, r, 8); Send(M_CHOICE, 2, m, 12); } }
    }
    while (Peek(&h))
    {
        if (h.battle != D.battle) { Drop(&h); continue; }
        if (gMain.cb2 != BattleMainCB2 || (gBattleControllerExecFlags & 15 & ~h.busy)) return;  // attendre ce que le meneur avait fini d'attendre
        if (D.idle < h.idle && Used(&D.rx) < RING / 2) return;                                    // garder ses pauses
        gBattlerAttacker = h.attacker & 3; gBattlerTarget = h.target & 3; gAbsentBattlerFlags = h.absent & 15; gEffectBattler = h.effect & 3;
        if (h.type == M_ORDER)
        {
            b = h.battler & 3; if (gBattleControllerExecFlags & (1u << b) && !(h.busy & (1u << b))) return;
            Body(gBattleBufferA[b], 0x200, &h); Drop(&h); D.idle = 0; c = gBattleBufferA[b][0]; gActiveBattler = b;
            if (IsChoice(c)) { if (b != 2) continue; D.pending = 1; D.askSeq = h.seq; D.ask = c; }
            if (c == C_SWITCHIN && (b & 1)) { Mon *m = &gEnemyParty[gBattleBufferA[b][1] % 6]; HandleSetPokedexFlag(SpeciesToNationalPokedexNum(GetMonData3(m, D_SPECIES, NULL)), 2, *(u32 *)m); }
            gBattleControllerExecFlags |= 1u << b;
        }
        else if (h.type == M_EXP)
        {
            Exp *e = &D.fight; Body(e, sizeof *e, &h); Drop(&h); Copy(gBattleMons, e->mons, sizeof e->mons); gSentPokesToOpponent[0] = e->sent[0]; gSentPokesToOpponent[1] = e->sent[1];
            gBattlerTarget = gBattlerFainted = e->fainted & 3; D.running = 1; D.idle = 0; BattleScriptExecute(BattleScript_GiveExp); return;
        }
        else if (h.type == M_FIGHT) { Fight *e = (Fight *)&D.fight; Body(e, sizeof *e, &h); Drop(&h); Copy(gBattleMons, e->mons, sizeof e->mons); gSideTimers[0][4] = e->mist; }
        else if (h.type == M_ITEM) { Body(&ITEM, sizeof ITEM, &h); Drop(&h); TakeItem(0); }
        else if (h.type == M_END)
        {
            End e; Body(&e, sizeof e, &h); Drop(&h); gBattleOutcome = e.outcome; MONEYMULT = e.money; D.state = ENDING; if (D.single) gBattleTypeFlags &= ~TWO;
            gBattleMainFunc = e.outcome == WON ? HandleEndTurn_BattleWon : HandleEndTurn_BattleLost; return;
        }
        else Drop(&h);
    }
}

static void GuestIntro(void)
{
    u32 i; BattleStartClearSetData(); for (i = 0; i < 6; i += 3) { Mon *m = &gEnemyParty[i]; HandleSetPokedexFlag(SpeciesToNationalPokedexNum(GetMonData3(m, D_SPECIES, NULL)), 2, *(u32 *)m); }
    gBattleMainFunc = GuestMain;
}

// ---- Meneur : attend les choix de l'invité ----------------------------------------------------------------------

/// Un choix impossible bloquerait le combat : on le remplace par le plus proche possible.
static void Check(u32 c, u8 *r)
{
    u32 i, on = gBattlerPartyIndexes[2];
    if (c == C_ACTION) { if (r[1] > 2) r[1] = 0; }
    else if (c == C_BAG) { i = r[1] | r[2] << 8; if (i > 376 || i == 80 || i == 81) r[1] = r[2] = 0; } // ni Poképoupée ni Queue Skitty, qui font fuir
    else if (c == C_MOVE) { r[1] = 10; if (r[2] != 0xFF || r[3] != 0xFF) { r[2] &= 3; r[3] &= 3; } }
    else if (c == C_MON && !(r[1] >= 3 && r[1] < 6 && r[1] != on && Valid(&gPlayerParty[r[1]])))
    {
        r[1] = 6; if ((gBattleBufferA[2][1] & 15) == 1) for (i = 3; i < 6; i++) if (i != on && Valid(&gPlayerParty[i])) { r[1] = i; break; }
        for (i = 0; i < 3; i++) r[2 + i] = gBattleBufferA[2][4 + i];
    }
}

void Duo_PartnerCommand(void)
{
    if (D.role == LEAD && gActiveBattler == 2 && (gBattleControllerExecFlags & 4) && !D.local)
    {
        u32 c = gBattleBufferA[2][0];
        if (IsChoice(c))
        {
            if (Gone()) { D.lost = 1; gBattlerControllerFuncs[2] = PlayerPartnerBufferRunCommand; PlayerPartnerBufferRunCommand(); return; } // l'allié du jeu prend la suite
            if (!D.choiceOk) return;
            D.choiceOk = 0; Check(c, D.choice); if (c == C_BAG && D.itemOk && (D.choice[1] | D.choice[2])) TakeItem(2);
            D.itemOk = 0; Copy(gBattleBufferB[2], D.choice, 8); gBattleControllerExecFlags &= ~4u; return;
        }
    }
    ORIG(partner, Fn)();
}

static void LeadPump(void)
{
    Head h;
    if (D.used && !D.itemOk && gMain.cb2 == BattleMainCB2) SendItem();
    while (Peek(&h))
    {
        if (h.battle == D.battle && h.type == M_CHOICE && h.size == 12) { u8 m[12]; Body(m, 12, &h); if (m[0] == D.askSeq) { Copy(D.choice, m + 4, 8); D.choiceOk = 1; } }
        else if (h.battle == D.battle && h.type == M_EXPDONE && h.size == sizeof(ExpDone)) { Body(&D.exp, sizeof D.exp, &h); D.expOk = 1; }
        else if (h.battle == D.battle && h.type == M_ITEM && h.size == sizeof(Item)) { Body(&ITEM, sizeof ITEM, &h); D.itemOk = 1; }
        Drop(&h);
    }
}

void Duo_Transfer(u8 to, u8 *data, u16 size)
{
    if (D.role == LEAD && D.state == BATTLE && !to && !D.local && !D.lost && size <= 0x200)
    {
        u32 s, ask = gActiveBattler == 2 && IsChoice(data[0]);
        if (ask && data[0] == C_BAG) { Fight *e = (Fight *)&D.fight; Copy(e->mons, gBattleMons, sizeof e->mons); e->mist = gSideTimers[0][4]; Send(M_FIGHT, 2, e, sizeof *e); }
        s = Send(M_ORDER, gActiveBattler, data, size); if (ask) { D.askSeq = s; D.choiceOk = 0; }
    }
    ORIG(transfer, void (*)(u8, u8 *, u16))(to, data, size);
}

// ---- Expérience : chacun joue la sienne, puis le meneur reprend les Pokémon de l'invité -----------------------------

static void TakeExp(void)
{
    u32 i; BMon *a = &gBattleMons[2], *b = &D.exp.active;
    for (i = 0; i < 3; i++) if (*(u32 *)&D.exp.mons[i] == *(u32 *)&gPlayerParty[3 + i]) Copy(&gPlayerParty[3 + i], &D.exp.mons[i], sizeof(Mon));
    if (*(u16 *)a != *(u16 *)b || (gAbsentBattlerFlags & 4)) return;
    Copy(a->b + 2, b->b + 2, 0x14 - 2); Copy(a->b + 0x24, b->b + 0x24, 0x2E - 0x24); a->b[0x3B] = b->b[0x3B]; // statistiques, capacités, PP, PV, niveau
}

void Duo_GetExp(void)
{
    const u8 *at = gBattlescriptCurrInstr; u32 st = EXPSTATE, mine, first = D.own, exec;
    if (D.role == NONE || D.state != BATTLE) { next_getexp(); return; }
    if (D.role == LEAD && !st && !D.local && !Gone())
    {
        Exp *e = &D.fight; u32 f = at[1] == 0 ? gBattlerTarget : at[1] == 1 ? gBattlerAttacker : gBattlerFainted;
        if (f & 1) { e->fainted = f; e->sent[0] = gSentPokesToOpponent[0]; e->sent[1] = gSentPokesToOpponent[1]; e->pad = 0; Copy(e->mons, gBattleMons, sizeof e->mons); D.expOk = 0; if (Send(M_EXP, 0, e, sizeof *e)) D.expWait = 1; D.local = 1; }
    }
    if (st == 6 && D.expWait) { if (D.expOk) TakeExp(); else if (!Gone()) return; D.expWait = 0; }
    mine = EXPMON; if (st == 2) { while (mine < 6 && (mine < first || mine >= first + 3)) { mine++; SENTIN >>= 1; } EXPMON = mine; if (mine >= 6) { EXPSTATE = 6; return; } }
    exec = gBattleControllerExecFlags; if (st == 1) gBattleControllerExecFlags |= 0x100; // le calcul seul, sans passer au premier Pokémon
    next_getexp();
    if (st == 1) gBattleControllerExecFlags = exec;
    if (st == 2) EXPBATTLER = first ? 2 : 0;
    if (D.role == LEAD && st == 6 && gBattlescriptCurrInstr != at) { D.local = 0; D.idle = 0; }
}

// ---- Petits détours --------------------------------------------------------------------------------------------

void Duo_TeamsLost(void) { u16 id = gPartnerTrainerId; if (D.role) gPartnerTrainerId = 0; Cmd_checkteamslost(); gPartnerTrainerId = id; } // compter les deux équipes
void Duo_Money(void) { u32 f = gBattleTypeFlags; if (D.role && D.single) gBattleTypeFlags &= ~DOUBLE; Cmd_getmoneyreward(); gBattleTypeFlags = f; }

u8 Duo_MakeParty(Mon *p, u16 id, u8 first) { if (D.role && D.state == BATTLE) return 3; return ORIG(party, MakeParty)(p, id, first); }
void Duo_PreInit(void) { if (D.role) CB2_InitBattleInternal(); else ORIG(preinit, Fn)(); }
u8 Duo_Env(void) { return D.role == GUEST ? D.env : ORIG(env, u8 (*)(void))(); }
u32 Duo_PlayerId(void) { return D.role ? 0 : ORIG(id, u32 (*)(void))(); }
const u8 *Duo_AllyName(void) { return D.role ? gLinkPlayers[1].name : ORIG(name, const u8 *(*)(void))(); }

/// « Connexion en cours… » quand l'un a choisi et que l'autre réfléchit encore, comme par câble.
void Duo_Standby(void) { u32 f = gBattleTypeFlags; if (D.role && !D.lost) gBattleTypeFlags = f | LINK; ORIG(standby, Fn)(); gBattleTypeFlags = f; }

/// Le jeu français travaille sur une copie de la phrase et y échange parfois la classe et le nom du dresseur : on compare le contenu.
static u32 Same(const u8 *s, const u8 *t) { for (;; s++, t++) { u32 x = *s, y = *t; if (x != y && !((x == 0x1C || x == 0x1D || x == 0x2E || x == 0x2F) && (x ^ 1) == y)) return 0; if (x == 0xFF) return 1; } }

u32 Duo_Text(const u8 *s, u8 *to)
{
    const u8 *t = NULL; u8 b[64]; u32 i, swap = 0;
    if (D.role && D.state != ENDING)
    {
        if (Same(s, sText_InGamePartnerSentOutZGoN)) t = sText_LinkPartnerSentOutPkmnGoPkmn;
        else if (D.single && Same(s, sText_TwoTrainersWantToBattle)) t = sText_Trainer1WantsToBattle;
        else if (D.single && Same(s, sText_TwoTrainersSentPkmn)) t = sText_Trainer1SentOutTwoPkmn;
        if (t)
        {
            for (i = 0; s[i] != 0xFF; i++) if (s[i] == 0xFD) { if (s[i + 1] == 0x1D) swap = 1; if (s[i + 1] == 0x1C || s[i + 1] == 0x1D) break; }
            for (i = 0; i < 63 && t[i] != 0xFF; i++) b[i] = swap && i && t[i - 1] == 0xFD && (t[i] == 0x1C || t[i] == 0x1D) ? t[i] ^ 1 : t[i];
            b[i] = 0xFF; s = b;
        }
    }
    return ORIG(text, u32 (*)(const u8 *, u8 *))(s, to);
}

void Duo_Controllers(void)
{
    ORIG(controllers, Fn)(); if (!D.role) return;
    if (D.role == LEAD) gBattlerControllerFuncs[2] = SetControllerToLinkPartner;
    else { gBattlerControllerFuncs[0] = SetControllerToLinkPartner; gBattlerControllerFuncs[2] = SetControllerToPlayer; gBattleMainFunc = GuestIntro; }
}

void Duo_TrainerPic(void)
{
    u8 b = gActiveBattler, *s; OpponentHandleDrawTrainerPic(); if (!D.role || !D.single) return;
    s = gSprites[gBattlerSpriteIds[b]]; if (b == 3) s[0x3E] |= 4; else *(s16 *)(s + 0x20) = 176; // un seul dresseur : une seule silhouette
}

// ---- À chaque image ---------------------------------------------------------------------------------------------

static u32 Ready(void)
{
    u32 i; if (D.state != FREE || D.party || gMain.cb2 != CB2_Overworld || gMain.cb1 != CB1_Overworld || sLockFieldControls || ScriptContext_IsEnabled() || (gPaletteFade[7] & 0x80) || GetSafariZoneFlag()) return 0;
    for (i = 0; i < 6; i++) if (Valid(&gPlayerParty[i])) return 1;
    return 0;
}

static void Tick(void)
{
    Head h;
    if (D.magic != MAGIC) { Zero(&D, sizeof D); D.magic = MAGIC; }
    if (D.life) D.life--;
    if (D.lastExec != gBattleControllerExecFlags) { D.lastExec = gBattleControllerExecFlags; D.idle = 0; } else if (D.idle < 0xFFFF) D.idle++;
    D.ready = Ready(); D.calls++;
    switch (D.state)
    {
    case FREE:
        D.lost = 0;
        while (Peek(&h))
        {
            if (h.type == M_ASK && !Gone())
            {
                Drop(&h); D.battle = h.battle; D.seq = 0; D.lost = 0; if (!Ready() || !Pick(D.acc.mons)) { Send(M_REFUSE, 0, NULL, 0); return; }
                Me(&D.acc.who, 2); if (!Send(M_ACCEPT, 0, &D.acc, sizeof D.acc)) return;
                LockPlayerFieldControls(); D.state = JOINING; D.role = NONE; D.timer = 0; return;
            }
            Drop(&h);
        }
        break;
    case ASKING:
        if (Gone() || (D.timer > 40 && (NEWKEYS & 2)) || ++D.timer > D.wait) { if (!Gone()) Send(M_CANCEL, 0, NULL, 0); SoloBattle(); return; }
        while (Peek(&h))
        {
            if (h.battle == D.battle && h.type == M_REFUSE) { Drop(&h); SoloBattle(); return; }
            if (h.battle == D.battle && h.type == M_ACCEPT && h.size == sizeof(Accept)) { Body(&D.acc, sizeof D.acc, &h); Drop(&h); if (Valid(&D.acc.mons[0])) StartLead(); else SoloBattle(); return; }
            Drop(&h);
        }
        break;
    case JOINING:
        if (Gone() || ++D.timer > 900) { D.state = FREE; UnlockPlayerFieldControls(); return; }
        while (Peek(&h))
        {
            if (h.battle != D.battle || (h.type != M_START && h.type != M_CANCEL)) { Drop(&h); continue; }
            if (h.type == M_CANCEL || h.size != sizeof(Start)) { Drop(&h); D.state = FREE; UnlockPlayerFieldControls(); return; }
            if (gPlayerAvatar[3] == 1) return; // finir le pas en cours
            Body(&D.start, sizeof D.start, &h); Drop(&h); StartGuest(); return;
        }
        break;
    default:
        if (D.role == LEAD) LeadPump(); else NEWKEYS &= ~4; // l'ordre des capacités ne se change pas pendant un combat à deux
        break;
    }
}

void Duo_Main(void) { Tick(); if (!(HandleLinkConnection() & 0xFF)) CallCallbacks(); }

// ---- Table ----------------------------------------------------------------------------------------------------

extern void UpdateLinkAndCallCallbacks(void), DoTrainerBattle(void), CreateNPCTrainerParty(void), InitBattleControllers(void), LinkPartnerBufferRunCommand(void), PrepareBufferDataTransfer(void),
    BattleStringExpandPlaceholders(void), GetTrainerPartnerName(void), BattleSetup_GetEnvironmentId(void), CB2_PreInitIngamePlayerPartnerBattle(void), GetMultiplayerId(void), PrintLinkStandbyMsg(void);
extern const u32 gBattleScriptingCommandsTable[], sEndTurnFuncsTable[], sOpponentBufferCommands[];

__attribute__((section(".table"), used)) const struct { u32 magic, version, count, mailbox; Hook hooks[20]; } gTable =
{
    0x314F5544, 1, 20, (u32)&D,
    {
        { 1, UpdateLinkAndCallCallbacks, Duo_Main, NULL },
        { 1, DoTrainerBattle, Duo_TrainerBattle, NULL },
        { 0, CreateNPCTrainerParty, Duo_MakeParty, (void *)slot_party },
        { 0, InitBattleControllers, Duo_Controllers, (void *)slot_controllers },
        { 0, LinkPartnerBufferRunCommand, Duo_PartnerCommand, (void *)slot_partner },
        { 0, PrepareBufferDataTransfer, Duo_Transfer, (void *)slot_transfer },
        { 0, ExecuteTableBasedItemEffect, Duo_Item, (void *)slot_item },
        { 0, BattleStringExpandPlaceholders, Duo_Text, (void *)slot_text },
        { 0, GetTrainerPartnerName, Duo_AllyName, (void *)slot_name },
        { 0, BattleSetup_GetEnvironmentId, Duo_Env, (void *)slot_env },
        { 0, CB2_PreInitIngamePlayerPartnerBattle, Duo_PreInit, (void *)slot_preinit },
        { 0, GetMultiplayerId, Duo_PlayerId, (void *)slot_id },
        { 0, PrintLinkStandbyMsg, Duo_Standby, (void *)slot_standby },
        { 3, &gBattleScriptingCommandsTable[0x23], Duo_GetExp, (void *)&next_getexp },
        { 2, &gBattleScriptingCommandsTable[0x24], Duo_TeamsLost, Cmd_checkteamslost },
        { 2, &gBattleScriptingCommandsTable[0x5D], Duo_Money, Cmd_getmoneyreward },
        { 2, &sEndTurnFuncsTable[WON], Duo_EndTurn, HandleEndTurn_BattleWon },
        { 2, &sEndTurnFuncsTable[LOST], Duo_EndTurn, HandleEndTurn_BattleLost },
        { 2, &sEndTurnFuncsTable[DREW], Duo_EndTurn, HandleEndTurn_BattleLost },
        { 2, &sOpponentBufferCommands[7], Duo_TrainerPic, OpponentHandleDrawTrainerPic },
    }
};
