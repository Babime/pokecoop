// Combat à deux de PokeCoop pour Pokémon Version Noire 2 et Version Noire (DS, Thumb). NOIR : défini pour Version Noire (compiler.ps1).
//
// Posé en mémoire par PokeCoop pendant que le jeu tourne (la cartouche n'est jamais modifiée). Il ne fait rien tant que
// PokeCoop ne lève pas « allow ». Principe : le jeu sait déjà faire un combat à deux joueurs en liaison contre deux
// dresseurs (Métro de Combat). On prépare ce combat-là à la place du combat de dresseur, et la liaison sans fil est
// remplacée par la boîte aux lettres que PokeCoop relaie. Chacun garde son équipe, son argent et son histoire.
//
// Les noms des fonctions du jeu sont ceux de la communauté ; leurs adresses sont dans jeux/*.ld.

typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef int s32;
#define NULL ((void *)0)

// ---- Le jeu --------------------------------------------------------------------------------------------

typedef struct { u8 b[0xDC]; } Mon;
typedef struct { u32 max, count; Mon mons[6]; u32 slots; } Party;
typedef struct { u32 id, class; u8 rest[0x20]; } Trainer;
typedef struct
{
    u32 type, style; u8 place[16]; u16 music, winMusic; void *net;                    // 0
    u8 mode, seat, multi, replay; Party *party[4]; void *who[4]; u32 x44; Trainer *trainer[4];   // 0x20
#ifdef NOIR                                                                           // même fiche, avec moins de pointeurs vers la partie et des drapeaux plus courts
    u8 a[0x80 - 0x58], badges, y; u16 flags, mask, x; u32 money, result, z;            // 0x80
    u8 b[0xC0 - 0x94], tail[2], grew[6], c[0xF0 - 0xC8];
#else
    u8 a[0x98 - 0x58], badges, y[3]; u32 flags; u16 mask, x; u32 money, result, z;     // 0x98
    u8 b[0xDC - 0xB0], tail[5], grew[6], c[0x140 - 0xE7];
#endif
} Setup;
typedef struct { void *gsys, *data; Setup *setup; u32 parked; void *duo; u32 scripted, quiet; u32 rest[4]; } Call;
typedef struct Event Event; typedef u32 (*EventFn)(Event *, u32 *, void *);
struct Event { Event *parent; EventFn run; u32 state; void *data, *gsys; };
typedef struct { void (*got)(u32 from, u32 size, void *data, void *net); void *(*room)(u32 from, void *net, u32 size); } NetEntry;

Event *GetNowEvent(void *gsys); void SetNowEvent(void *gsys, Event *); Event *EventCreate(void *gsys, Event *parent, EventFn, u32 size); void *EventData(Event *); void EventChain(Event *, Event *next);
void *GetGameData(void *gsys); void *GetField(void *gsys); u32 WipeDone(void);
Setup *SetupCreate(u32 heap); void SetupFree(Setup *); void SetupMultiAI(Setup *, void *data, void *net, u32 mode, u32 seat, u32 a, u32 b, u32 heap);
Party *GetParty(void *data); void PartyInit(Party *); void PartyAdd(Party *, Mon *); Mon *PartyGet(Party *, u32); void PartyCopy(Party *from, Party *to); u32 MonParam(Mon *, u32 what, void *);
void *GetCard(void *data); u32 GetCash(void *card); void *GetEventWork(void *data); u32 TrainerFlagGet(void *work, u32); void TrainerFlagSet(void *work, u32);
Event *TrainerEvent(void *gsys, void *field, u32 style, u32 ally, u32 a, u32 b, u32 flags);
u16 *PlayerState(void *gsys); void *FieldActors(void *field), *PlayerActor(void *player); u32 NextActor(void *actors, void **actor, u32 *at), ActorAway(void *actor); Event *ScriptTalk(void *gsys, u32 script, void *actor, u32 heap); u32 ScriptRun(Event *, u32 *, void *);
Event *MapChange(void *gsys, void *field, u32 zone, s32 *at, u32 facing);              // programme d'essai seulement
void *FieldPlayer(void *field); u32 PlayerMove(void *); void PlayerBrake(void *);
u32 NetRawMe(void *), NetRawCount(void); void NetIconSet(u32, u32), NetIconShow(u32, u32), NetIconTick(void);
extern u32 gNetErr[], gBattleProc[]; extern void *gBattleNet; extern const NetEntry gNetTable[9];
void DC_FlushRange(void *, u32), IC_InvalidateRange(void *, u32); extern u16 LevelNews[];
// Accroches : adresses seulement.
extern u8 Feed[], QueueProc[], NetMe[], NetCount[], NetSendAll[], NetSend[], NetSyncSend[], NetSyncDone[], NetError[], NetIcon[];

enum { P_EGG = 0x4C, P_LEVEL = 0x9E, P_HP = 0xA0 };
enum { TRAINER = 1, SINGLE = 0, DOUBLE = 1 };
enum { WON = 1, CUT = 6 };
#ifdef NOIR
enum { BATTLE_OVL = 0x5D, HEAP = 4 };
#else
enum { BATTLE_OVL = 0xA7, HEAP = 4 };
#endif

// ---- Boîte aux lettres (partagée avec PokeCoop : voir DuoRam.cs) -----------------------------------------

#define MAGIC 0x354F5544 // « DUO5 »
#define RING 8192
enum { FREE, ASKING, JOINING, BATTLE, ENDING };
enum { NONE, LEAD, GUEST };
enum { M_ASK = 1, M_ACCEPT, M_REFUSE, M_CANCEL, M_NET, M_SYNC, M_RESULT };
enum { ALLOW_TRAINERS = 1, ALLOW_LEADERS = 2, PARTNER_NEAR = 8 };

typedef struct { u8 type, battle; u16 size; u8 cmd, seq; u16 zero; } Head;         // 8 octets
typedef struct { u32 head, tail; u8 d[RING]; } Ring;                               // un octet reste libre
typedef struct { u16 a, b; u8 style, leader; u16 zone, script, zero; } Ask;          // script : celui du personnage qui a lancé le combat

typedef struct
{
    u32 magic;
    u8 state, role, ready, lost;        // 4  : écrits par le jeu
    u8 life, allow; u16 wait;           // 8  : écrits par PokeCoop. life : images restantes avant de croire la liaison coupée
    u8 battle, askSeq, count, outcome;  // 12
    u8 slots[4];                        // 16 : place d'origine des Pokémon engagés
    u8 net, pending, seq, answer;       // 20
    u16 timer, unused; void *gsys;      // 24
    u32 ticks;                          // 32
    u8 syncMine[16], syncHis[16];       // 36
    Ask ask;                            // 68
    u16 test[4];                        // 80 : dresseurs et genre d'un combat lancé par l'outil d'essai (programme d'essai seulement)
    Setup *setup;                       // 88 : le combat à deux en cours, pour le suivi de PokeCoop
    u16 won, wonScript, telling, pad;   // 92 : champion battu à deux, dont la scène reste à jouer chez l'invité
    Ring tx, rx;                        // 100
    u8 tmp[4096];
} Duo;
#ifdef TOUS
#define D (*(Duo *)0x023D8800)                  // Noir 2 avec tous les Pokémon : voir DuoRam.cs
#else
#define D (*(Duo *)0x023D2000)
#endif
#define AT(field, n) (__builtin_offsetof(Setup, field) == (n))
#ifdef NOIR
_Static_assert(sizeof(Setup) == 0xF0 && AT(badges, 0x80) && AT(mask, 0x84) && AT(money, 0x88) && AT(result, 0x8C) && AT(tail, 0xC0) && AT(grew, 0xC2), "fiche du combat");
#else
_Static_assert(sizeof(Setup) == 0x140 && AT(badges, 0x98) && AT(mask, 0xA0) && AT(money, 0xA4) && AT(result, 0xA8) && AT(tail, 0xDC) && AT(grew, 0xE1), "fiche du combat");
#endif
_Static_assert(sizeof(Party) == 0x534 && AT(trainer, 0x48), "structures du jeu");
_Static_assert(sizeof(Head) == 8 && sizeof(Ask) == 12 && __builtin_offsetof(Duo, setup) == 88 && __builtin_offsetof(Duo, tx) == 100 && sizeof(Duo) <= 0x6000, "à reporter dans DuoRam.cs");

// ---- Accroches --------------------------------------------------------------------------------------------

// Lue par PokeCoop. Genre 1 : remplacement en 8 octets (r3 libre) ; 2 : en 12 octets ; 0 : 12 octets, avec retour possible.
// Fonction du jeu compilée en ARM : 3, remplacement en 8 octets ; 4, avec retour possible. La liaison sans fil de Version Noire l'est toute.
#ifdef NOIR
enum { SHORT = 3, LONG = 3, BACK = 4 };
#else
enum { SHORT = 1, LONG = 2, BACK = 0 };
#endif
typedef struct { u32 kind; const void *at; const void *to; void *back; } Hook;
#define SLOT(n) __attribute__((section(".slots"), aligned(4), used)) static const u32 slot_##n[8] = { 0 }
#define ORIG(n, t) ((t)((u32)slot_##n | 1))
SLOT(queue); SLOT(sendall); SLOT(send);
typedef void (*QueueFn)(Event *, u32 ovl, void *proc, void *work);
typedef u32 (*SendAllFn)(void *net, u32 cmd, u32 size, const void *data);
typedef u32 (*SendFn)(void *net, u32 to, u32 cmd, u32 size, const void *data, u32 a, u32 b, u32 c);

static void Copy(void *to, const void *from, u32 n) { u8 *a = to; const u8 *b = from; if (!(((u32)a | (u32)b | n) & 3)) { u32 *x = to; const u32 *y = from; for (n >>= 2; n; n--) *x++ = *y++; } else while (n--) { *a++ = *b++; __asm__(""); } }
static void Zero(void *to, u32 n) { u8 *a = to; while (n--) { *a++ = 0; __asm__(""); } }

static u32 Room(Ring *r) { return (r->tail - r->head - 1) & (RING - 1); }
static u32 Used(Ring *r) { return (r->head - r->tail) & (RING - 1); }
static void Put(Ring *r, u32 *at, const void *p, u32 n) { const u8 *b = p; while (n--) { r->d[*at] = *b++; *at = (*at + 1) & (RING - 1); } }
static void Get(Ring *r, u32 at, void *p, u32 n) { u8 *b = p; at &= RING - 1; while (n--) { *b++ = r->d[at]; at = (at + 1) & (RING - 1); } }

static u32 Gone(void) { return D.lost || !D.life; }

static u32 Send(u32 type, u32 cmd, const void *p, u32 n)
{
    Head h; u32 at = D.tx.head;
    if (Gone()) return 0;
    if (Room(&D.tx) < sizeof h + n) return 0;
    h.type = type; h.battle = D.battle; h.size = n; h.cmd = cmd; h.seq = ++D.seq; h.zero = 0;
    Put(&D.tx, &at, &h, sizeof h); Put(&D.tx, &at, p, n); D.tx.head = at; return 1;
}

/// Prochain message entier, sans le retirer.
static u32 Peek(Head *h) { u32 n = Used(&D.rx); if (n < sizeof *h) return 0; Get(&D.rx, D.rx.tail, h, sizeof *h); if (h->size > sizeof D.tmp) { D.lost = 1; D.rx.tail = D.rx.head; return 0; } return n >= sizeof *h + h->size; }
static void Drop(Head *h) { D.rx.tail = (D.rx.tail + sizeof *h + h->size) & (RING - 1); }

// ---- Liaison du combat ---------------------------------------------------------------------------------------

static void Deliver(u32 from, u32 cmd, u32 size, const void *data)
{
    const NetEntry *e = &gNetTable[cmd]; void *to = NULL;
    if (e->room) { to = e->room(from, NULL, size); if (!to) return; Copy(to, data, size); }
    e->got(from, size, to ? to : (void *)data, NULL);
}

u32 Duo_NetMe(void *net) { return D.net ? D.role == GUEST : (u8)NetRawMe(net); }
u32 Duo_NetCount(void) { return D.net ? 2 : NetRawCount(); }
static u32 Relay(u32 to, u32 cmd, u32 size, const void *data)
{
    u32 me = D.role == GUEST;
    if (cmd - 0x100 > 8 || size > sizeof D.tmp) return 0;
    if (to != me && !Send(M_NET, cmd - 0x100, data, size) && !Gone()) return 0;      // plus de place : le jeu réessaie
    if (to == me || to >= 0xFF) Deliver(me, cmd - 0x100, size, data);
    return 1;
}
u32 Duo_NetSendAll(void *net, u32 cmd, u32 size, const void *data) { return D.net ? Relay(0xFF, cmd, size, data) : ORIG(sendall, SendAllFn)(net, cmd, size, data); }
u32 Duo_NetSend(void *net, u32 to, u32 cmd, u32 size, const void *data, u32 a, u32 b, u32 c) { return D.net ? Relay(to, cmd, size, data) : ORIG(send, SendFn)(net, to, cmd, size, data, a, b, c); }

void Duo_NetSyncSend(u8 *net, u32 id, u32 group, u32 x)
{
    if (D.net) { id &= 15; D.syncMine[id]++; Send(M_SYNC, id, NULL, 0); return; }
    if (!net) return;
    *(u16 *)(net + 0x46) = id + (group << 8); net[0x48] = x; net[0x49] = NetRawMe(net) != 0xFF;
}
u32 Duo_NetSyncDone(u8 *net, u32 id, u32 group)
{
    if (D.net) { id &= 15; return (u8)(D.syncHis[id] - D.syncMine[id]) < 128; }
    return !net || *(u16 *)(net + 0x44) == (u16)(id + (group << 8));
}
u32 Duo_NetError(void) { return D.net ? Gone() : gNetErr[11] ? gNetErr[23] : 0; }
void Duo_NetIcon(u32 x, u32 y) { if (D.net) return; NetIconSet(0xF0, 0); NetIconShow(x, y); NetIconTick(); }

// ---- Équipes -----------------------------------------------------------------------------------------------

static u32 Able(Mon *m) { return !MonParam(m, P_EGG, NULL) && MonParam(m, P_HP, NULL); }

/// Les trois premiers Pokémon en état de se battre ; note leur place.
static u32 Pick(Party *from, Party *to)
{
    u32 i, n = 0; if (to) PartyInit(to);
    for (i = 0; i < from->count && n < 3; i++) if (Able(PartyGet(from, i))) { if (to) { D.slots[n] = i; PartyAdd(to, PartyGet(from, i)); } n++; }
    return n;
}

/// Une seule équipe adverse pour deux places : la seconde moitié passe à l'autre.
static void Split(Party *a, Party *b)
{
    u32 n = a->count, half = (n + 1) / 2, i; Mon keep[3];
    for (i = 0; i < half; i++) Copy(&keep[i], PartyGet(a, i), sizeof(Mon));
    PartyInit(b); for (i = half; i < n; i++) PartyAdd(b, PartyGet(a, i));
    PartyInit(a); for (i = 0; i < half; i++) PartyAdd(a, &keep[i]);
}

// ---- Le combat ----------------------------------------------------------------------------------------------

typedef struct { u32 ovl; void *proc; Setup *solo, *duo; } Wait;

/// Champions d’arène, Conseil 4 et Maître.
#ifdef NOIR
// Goyah, et aussi N et Ghetis au Palais : leur défaite est la fin de l'histoire. Le partenaire aide, rien n'est noté chez lui.
static u32 Final(u32 class) { return class == 89 || class == 101 || class == 82; }
static u32 Leader(u32 class) { return class - 10 < 3 || class - 19 < 5 || class - 54 < 3 || class - 78 < 4 || Final(class); }
#else
static u32 Final(u32 class) { return class == 193; }
static u32 Leader(u32 class) { return class - 112 < 8 || class - 78 < 4 || Final(class); }
#endif

/// Script du personnage à l'origine de cet évènement, ou 0.
static u32 ScriptOf(Event *e) { for (; e; e = e->parent) if (((u32)e->run | 1) == ((u32)ScriptRun | 1)) return *(u16 *)(*(u8 **)e->data + 4); return 0; }

static u32 Eligible(Setup *s)
{
    u32 a;
    if (s->type != TRAINER || s->style > DOUBLE || (s->multi && s->multi != 4) || !s->trainer[1] || !s->party[1] || !s->party[0]) return 0;
    a = s->trainer[1]->id; if (!a) return 0;
    if (s->multi != 4 && s->party[1]->count < 2) return 0;
    return (D.allow & (Leader(s->trainer[1]->class) ? ALLOW_LEADERS : ALLOW_TRAINERS)) && Pick(s->party[0], NULL);
}

static Setup *Build(void *data, Setup *solo)
{
    u32 b = D.ask.b ? D.ask.b : D.ask.a; Setup *s = SetupCreate(HEAP);
    SetupMultiAI(s, data, &D, 1, D.role == GUEST ? 2 : 0, D.ask.a, b, HEAP);
    Copy(s->place, solo->place, sizeof s->place); s->music = solo->music; s->winMusic = solo->winMusic;
    D.count = Pick(GetParty(data), s->party[0]);
    D.setup = s;
    if (!D.ask.b) { Split(s->party[1], s->party[3]); s->trainer[3]->id = 0; }            // un seul dresseur : une seule prime, une seule réplique
    return s;
}

/// Rend au joueur son équipe entière, avec l'état de ceux qui se sont battus.
static void Merge(void *data, Setup *duo, Setup *solo)
{
    u32 i, j; Party *all = solo->party[0], *few = duo->party[0];
    PartyCopy(GetParty(data), all);
    Copy(&solo->money, &duo->money, sizeof(u32) * 3); Copy(solo->tail, duo->tail, sizeof(Setup) - __builtin_offsetof(Setup, tail)); Zero(solo->grew, 6);
    for (i = 0; i < few->count; i++) for (j = 0; j < D.count; j++)
        if (*(u32 *)PartyGet(few, i) == *(u32 *)PartyGet(all, D.slots[j])) { Copy(PartyGet(all, D.slots[j]), PartyGet(few, i), sizeof(Mon)); solo->grew[D.slots[j]] = duo->grew[i]; break; }
}

/// Ce que coûte une défaite, selon la règle du jeu : plus haut niveau engagé × badges.
static s32 Fee(void *data, Setup *s)
{
    static const u8 rate[9] = { 2, 4, 6, 9, 12, 16, 20, 25, 30 };
    u32 i, top = 1, cash = GetCash(GetCard(data)), badges = s->badges;
    for (i = 0; i < s->party[0]->count; i++) { u32 n = MonParam(PartyGet(s->party[0], i), P_LEVEL, NULL); if (n > top) top = n; }
    top *= 4 * rate[badges > 8 ? 8 : badges]; return top < cash ? top : cash;
}

static void Leave(void) { D.state = FREE; D.role = NONE; D.net = 0; D.lost = 0; D.pending = 0; D.setup = NULL; }

static u32 WaitRun(Event *e, u32 *state, void *work)
{
    Wait *w = work; void *data = GetGameData(e->gsys);
    switch (*state)
    {
    case 0: // le meneur attend la réponse
        if (D.answer == M_ACCEPT) { D.state = BATTLE; *state = 1; }
        else if (D.answer || Gone() || !D.timer--) { if (!D.answer) Send(M_CANCEL, 0, NULL, 0); Leave(); *state = 3; }
        return 0;
    case 1:
        w->duo = Build(data, w->solo); D.net = 1; *state = 2;
        ORIG(queue, QueueFn)(e, w->ovl, w->proc, w->duo); return 0;
    case 2:
        // Seul le jeu du meneur tranche ; celui de l'invité se croit vainqueur même après une défaite. Il attend donc sa réponse.
        if (D.state == BATTLE) { D.state = ENDING; D.timer = 600; if (D.role == LEAD && w->duo->result != CUT) Send(M_RESULT, w->duo->result, NULL, 0); }
        D.net = 0;
        if (D.role == GUEST && w->duo->result != CUT)
        {
            if (D.answer)
            {
                u32 r = D.answer - 1; if (r != WON && w->duo->result == WON) w->duo->money = -Fee(data, w->duo);   // sa prime était déjà comptée
                w->duo->result = r;
            }
            else if (!Gone() && D.timer--) return 0;
            else w->duo->result = CUT;
        }
        D.outcome = w->duo->result;
        if (w->duo->result == CUT) { u32 guest = D.role == GUEST; SetupFree(w->duo); Leave(); if (guest) { w->solo->result = WON; w->solo->money = 0; return 1; }  // retour sur la carte, sans gain ni perte
            *state = 3; return 0; }  // le meneur recommence seul
        Merge(data, w->duo, w->solo); SetupFree(w->duo);
        if (D.role == GUEST && D.outcome == WON)
        {
            void *f = GetEventWork(data);
            // Un champion n'est jamais noté battu d'ici : c'est sa propre scène, jouée ensuite, qui donne badge et suite.
            if (D.ask.leader) { if (D.ask.leader == 1 && D.ask.script && D.ask.zone == *PlayerState(e->gsys) && !TrainerFlagGet(f, D.ask.a)) { D.won = D.ask.a; D.wonScript = D.ask.script; D.telling = 0; } }
            else { TrainerFlagSet(f, D.ask.a); if (D.ask.b) TrainerFlagSet(f, D.ask.b); }
        }
        Leave(); return 1;
    case 3: *state = 4; ORIG(queue, QueueFn)(e, w->ovl, w->proc, w->solo); return 0;
    default: return 1;
    }
}

void Duo_QueueProc(Event *e, u32 ovl, void *proc, Setup *s)
{
    Event *n; Wait *w; u32 first = 1;
    if (ovl != BATTLE_OVL || proc != gBattleProc || D.magic != MAGIC) goto solo;
    if (D.telling && s->type == TRAINER && s->trainer[1] && s->trainer[1]->id == D.won) { D.won = D.telling = 0; s->result = WON; s->money = 0; first = 4; goto wait; }   // déjà gagné à deux
    if (D.state == JOINING && D.role == GUEST) { if (Gone()) { Leave(); goto solo; } D.state = BATTLE; }
    else if (D.state == FREE && !Gone() && (D.allow & PARTNER_NEAR) && Eligible(s))
    {
        Zero(&D.ask, sizeof D.ask); D.ask.a = s->trainer[1]->id; D.ask.b = s->multi == 4 && s->trainer[3] ? s->trainer[3]->id : 0; D.ask.style = s->style;
        D.ask.leader = Leader(s->trainer[1]->class) ? Final(s->trainer[1]->class) ? 2 : 1 : 0; D.ask.zone = *PlayerState(e->gsys); D.ask.script = ScriptOf(e);
        Zero(D.syncMine, 32); D.battle = D.battle + 1 ? D.battle + 1 : 1; D.answer = 0; D.rx.tail = D.rx.head;
        if (!Send(M_ASK, 0, &D.ask, sizeof D.ask)) goto solo;
        D.state = ASKING; D.role = LEAD; D.timer = D.wait; first = 0;
    }
    else goto solo;
wait:
    n = EventCreate(e->gsys, NULL, WaitRun, sizeof *w); w = EventData(n); w->ovl = ovl; w->proc = proc; w->solo = s; w->duo = NULL; n->state = first; EventChain(e, n);
    return;
solo: ORIG(queue, QueueFn)(e, ovl, proc, s);
}

// ---- À chaque image ------------------------------------------------------------------------------------------

/// Place du joueur : sur la carte, rien en cours, immobile.
static u32 Idle(void *gsys, void *provider) { void *f = provider ? GetField(gsys) : NULL, *p; u32 m; if (!f || GetNowEvent(gsys) || !WipeDone()) return 0; p = FieldPlayer(f); if (!p) return 0; m = PlayerMove(p); return m == 0 || m == 3; }

static void Read(void)
{
    Head h; u32 him = D.role != GUEST;
    while (Peek(&h))
    {
        if (h.type == M_NET && (!D.net || !gBattleNet)) { if (D.state == BATTLE || D.state == JOINING) return; Drop(&h); continue; }  // le combat n'est pas encore ouvert
        if (h.type == M_NET && h.cmd < 9) { Get(&D.rx, D.rx.tail + sizeof h, D.tmp, h.size); Drop(&h); Deliver(him, h.cmd, h.size, D.tmp); continue; }
        if (h.type == M_ASK && D.state == FREE && h.size == sizeof(Ask))
        {
            Get(&D.rx, D.rx.tail + sizeof h, &D.ask, sizeof D.ask); Drop(&h); D.battle = h.battle; D.role = GUEST; D.state = JOINING; D.pending = 1; D.answer = 0; D.timer = 600; D.lost = 0; Zero(D.syncMine, 32); continue;
        }
        Drop(&h); if (h.battle != D.battle) continue;
        if (h.type == M_SYNC) D.syncHis[h.cmd & 15]++;
        else if ((h.type == M_ACCEPT || h.type == M_REFUSE) && D.state == ASKING) D.answer = h.type;
        else if (h.type == M_RESULT && D.role == GUEST && h.cmd < CUT) D.answer = h.cmd + 1;
        else if (h.type == M_CANCEL && D.role == GUEST) { if (D.pending) Leave(); else D.lost = 1; }
    }
}

/// À chaque montée de niveau, le jeu note la nouvelle à diffuser par le serveur du combat. L'invité n'en a pas (une liaison
/// ordinaire ne donne jamais d'expérience) : le jeu lirait à l'adresse 0. La fonction devient vide, dans son combat seulement :
/// ce code est relu depuis la cartouche au combat suivant.
static void Quiet(void)
{
    enum { PUSH = 0xB510, RETURN = 0x4770 };
    if (D.net && gBattleNet && D.role == GUEST && *LevelNews == PUSH) { *LevelNews = RETURN; DC_FlushRange(LevelNews, 4); IC_InvalidateRange(LevelNews, 4); }
}

static Event *Join(void *gsys)
{
    Event *e; Call *c; void *f = GetField(gsys);
    D.pending = 0; PlayerBrake(FieldPlayer(f)); Send(M_ACCEPT, 0, NULL, 0);
    e = TrainerEvent(gsys, f, 0, 0, D.ask.a, D.ask.b, 0); c = EventData(e); c->scripted = 0; return e;
}

/// Chez l'invité, dans la même salle : le champion vaincu à deux raconte la suite, comme si on venait de lui parler.
static Event *Talk(void *gsys, u32 script)
{
    void *f = GetField(gsys), *a = NULL; u32 at = 0;
    while (NextActor(FieldActors(f), &a, &at) == 1) if (!ActorAway(a) && *(u16 *)((u8 *)a + 0x14) == script) { PlayerBrake(FieldPlayer(f)); return ScriptTalk(gsys, script, a, HEAP); }
    return NULL;
}
static Event *Tell(void *gsys)
{
    Event *e = D.telling ? NULL : Talk(gsys, D.wonScript);                             // déjà racontée, sans combat : fini
    D.telling = e != NULL; if (!e) D.won = 0;
    return e;
}

u32 Duo_Feed(void *gsys, Event *(*provider)(void *, void *), void *work)
{
    Event *e; u32 idle;
    if (D.magic != MAGIC) { Zero(&D, sizeof D); D.magic = MAGIC; }
    D.gsys = gsys; D.ticks++; if (D.life) D.life--;
    if (D.state != FREE && Gone() && D.state != ENDING) { D.lost = 1; if (D.pending) Leave(); }
    Read(); Quiet();
    if (GetNowEvent(gsys)) { D.ready = 0; return 0; }
    if (!provider) { D.ready = 0; return 0; }
    e = provider(gsys, work);
    idle = !e && Idle(gsys, provider); D.ready = idle && D.state == FREE && Pick(GetParty(GetGameData(gsys)), NULL);
    if (idle && D.won && D.state == FREE) { e = Tell(gsys); if (e) D.ready = 0; }
    if (!e && D.pending) { if (idle) e = Join(gsys); else if (!D.timer--) { Send(M_REFUSE, 0, NULL, 0); Leave(); } }
#ifdef TEST
    if (idle && !e && D.test[2] == 98) { e = Talk(gsys, D.test[0]); D.test[2] = D.test[0] = 0; }
    if (idle && !e && D.test[2] == 99) { s32 at[3] = { D.test[1] >> 8 << 16, (signed char)D.test[3] * 65536, (D.test[1] & 255) << 16 }; e = MapChange(gsys, GetField(gsys), D.test[0], at, D.test[3] >> 8); D.test[2] = D.test[0] = 0; }
    if (idle && !e && D.test[0]) { e = TrainerEvent(gsys, GetField(gsys), D.test[2], 0, D.test[0], D.test[1], 0); ((Call *)EventData(e))->scripted = 0; D.test[0] = 0; }
#endif
    if (!e) return 0;
    SetNowEvent(gsys, e); return 1;
}

__attribute__((section(".table"), used)) static const struct { u32 magic, version, count, zero; Hook hooks[10]; } table =
{
    MAGIC, 1, 10, 0,
    {
        { 0, QueueProc, Duo_QueueProc, (void *)slot_queue },
        { BACK, NetSendAll, Duo_NetSendAll, (void *)slot_sendall },
        { BACK, NetSend, Duo_NetSend, (void *)slot_send },
        { LONG, NetSyncSend, Duo_NetSyncSend, NULL },
        { 1, Feed, Duo_Feed, NULL },
        { SHORT, NetMe, Duo_NetMe, NULL },
        { SHORT, NetCount, Duo_NetCount, NULL },
        { SHORT, NetSyncDone, Duo_NetSyncDone, NULL },
        { 1, NetError, Duo_NetError, NULL },
        { SHORT, NetIcon, Duo_NetIcon, NULL },
    }
};
