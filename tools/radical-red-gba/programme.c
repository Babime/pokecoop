// Radical Red, BPRE v0. Adapté du programme terrain d'Émeraude.
// Les réglages sont hors des secteurs de sauvegarde étendus de CFRU.
typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef signed char s8; typedef short s16;
typedef void (*Fn)(void);
#define NULL ((void *)0)

typedef struct { s8 group, num, warp, pad; s16 x, y; } Warp;
typedef struct { u8 b[100]; } Mon;

extern struct { Fn cb1, cb2; } gMain; extern Fn gFieldCallback; extern Warp sWarpDestination; extern u8 *gSaveBlock1Ptr;
extern u8 sLockFieldControls, gPaletteFade[12], gPlayerAvatar[0x24], gObjectEvents[16][0x24], gSprites[][0x44]; extern Mon gPlayerParty[6];

void CB1_Overworld(void); void CB2_Overworld(void); u8 ScriptContext_IsEnabled(void); void LockPlayerFieldControls(void); void HideMapNamePopUpWindow(void);
void SetWarpDestination(s8 group, s8 num, s8 warp, s8 x, s8 y); void SetWarpDestinationToLastHealLocation(void); void Overworld_ResetStateAfterTeleport(void);
u8 GetMapTypeByGroupAndId(s8 group, s8 num); u8 IsMapTypeOutdoors(u8 type);
void DoWarp(void); void FieldCB_DefaultWarpExit(void);
void ObjectEventTurn(u8 *object, u8 direction); void UpdateObjectEventElevationAndPriority(u8 *object, u8 *sprite);
u8 IsWildLevelAllowedByRepel(u8 level); u32 GetMonData3(Mon *, u32 field, u8 *);

enum { SE_WARP_IN = 45, D_EGG = 45, D_LEVEL = 56, D_HP = 57 };

// ---- Boîte aux lettres (partagée avec PokeCoop : voir RadicalRed.cs) ------------------------------------

#define MAGIC 0x31525250 // PRR1
enum { RALLY = 1, HOME = 2 };                       // want
enum { WAITING, STARTED, LANDED, ARRIVED };         // step
typedef struct
{
    u32 magic, calls;
    u8 repel, want, step, pad;                      // 8  : repel et want sont écrits par PokeCoop
    s8 group, num; u8 dir, elevation; s16 x, y;     // 12 : case d'arrivée
} Box;
#define B (*(volatile Box *)0x0203FF40)
_Static_assert(sizeof(Box) == 20, "à reporter dans RadicalRed.cs");

// ---- Accroches (même table que tools/duo-gba) ------------------------------------------------------------

typedef struct { u32 kind; const void *at; const void *to; void *back; } Hook;
#define SLOT(n) __attribute__((section(".slots"), aligned(4), used)) static const u32 slot_##n[10] = { 0 }
#define ORIG(n, t) ((t)((u32)slot_##n | 1))
SLOT(overworld); SLOT(repel); SLOT(item);

static u32 Free(void)
{
    if (gMain.cb2 != CB2_Overworld || sLockFieldControls || ScriptContext_IsEnabled() || (gPaletteFade[7] & 0x80)) return 0;
    if (gPlayerAvatar[6] || gPlayerAvatar[3] == 1) return 0;                        // finir le pas en cours
    return 1;
}

/// Appelée par le jeu quand la nouvelle carte est prête.
static void Land(void)
{
    FieldCB_DefaultWarpExit(); if (B.step != STARTED) return; B.step = LANDED;
    if (B.dir)
    {
        u8 *me = gObjectEvents[gPlayerAvatar[5]];
        if (B.elevation) me[0x0B] = B.elevation;                                    // sur ou sous un pont
        UpdateObjectEventElevationAndPriority(me, gSprites[me[4]]); ObjectEventTurn(me, B.dir);
    }
}

static void Leave(u32 want)
{
    B.want = 0; B.step = STARTED; LockPlayerFieldControls();
    if (want == RALLY)
    {
        s8 group = B.group, num = B.num;
        SetWarpDestination(group, num, -1, 0, 0); sWarpDestination.x = B.x; sWarpDestination.y = B.y;       // les cartes dépassent 127 cases
        // Tunnel et la Corde Sortie ramènent en ville : l'entrée d'une grotte jamais visitée à pied n'est pas connue.
        if (!IsMapTypeOutdoors(GetMapTypeByGroupAndId(group, num))) { u32 *block = (u32 *)gSaveBlock1Ptr; block[9] = block[7]; block[10] = block[8]; }
    }
    else { B.dir = 0; SetWarpDestinationToLastHealLocation(); }
    Overworld_ResetStateAfterTeleport();
    DoWarp();
    gFieldCallback = Land;
}

void Terrain_Overworld(void)
{
    u32 want;
    if (B.magic != MAGIC) { B.repel = 0; B.want = 0; B.step = WAITING; B.dir = 0; B.magic = MAGIC; }
    want = B.want;
    if (B.step == LANDED && gMain.cb2 == CB2_Overworld && !sLockFieldControls) B.step = ARRIVED;
    if ((want == RALLY || want == HOME) && Free()) Leave(want);
    ORIG(overworld, Fn)();
}

// Dans GenerateWildMon de Radical Red le niveau est dans r6 lors de
// l'appel à 090C2E2C. La routine d'origine n'accepte que VAR_REPEL == 0.
// On conserve son refus et le jeu applique ensuite sa propre option de niveau.
u16 VarGet(u16 var);
u8 CheckLevel(u8 level);
u8 Encounter(u8 level)
{
    if (VarGet(0x4020)) return 0;
    return B.magic != MAGIC || !B.repel || CheckLevel(level);
}
__attribute__((naked)) void CheckRepel(void)
{
    __asm__("movs r0, r6\n b Encounter");
}

/// Même règle que le Repousse du jeu : seuls passent les Pokémon au moins aussi forts que le premier de l'équipe encore debout.
u8 Terrain_Repel(u8 level)
{
    u32 i; if (B.magic != MAGIC || !B.repel) return ORIG(repel, u8 (*)(u8))(level);
    for (i = 0; i < 6; i++) if (GetMonData3(&gPlayerParty[i], D_HP, NULL) && !GetMonData3(&gPlayerParty[i], D_EGG, NULL)) return level >= GetMonData3(&gPlayerParty[i], D_LEVEL, NULL);
    return 0;
}

// Expérience. Le moteur de Radical Red fait deux tours de l'équipe :
// +0x50 == 0 pour les participants, 1 pour la réserve. Conserver les deux
// tours natifs évite de donner deux gains ou deux fois les EV.
extern u8 *gBattleStruct;
extern const u32 gExperienceTables[][256];
extern const u8 gBaseStats[][28];
extern u8 FlagGet(u16);
extern u32 GameDivide(u32, u32);
#define OPTIONS (*(volatile u32 *)0x0203FF54)
static u32 Options(void) { u32 v = OPTIONS; return v >> 16 == 0x5850 ? v : 0; }
static u32 Share(void) { return Options() & 255; }
static u32 Cap(void) { return (Options() >> 8) & 255; }

u8 ShareOn(u16 flag) { return Share() || FlagGet(flag); }

// Seule la première division du calcul a pour dénominateur 50 ou 100.
// Demander le gain entier avant d'appliquer la part, bonus natifs compris.
u32 Divide(u32 value, u32 divisor)
{
    if (divisor == 100 && Share()) divisor = 50;
    return GameDivide(value, divisor);
}

u32 Award(u32 amount)
{
    u32 share = Share(), cap = Cap();
    if (share && gBattleStruct[0x50] == 1) {
        amount = GameDivide(amount * share, 100);
        if (!amount) amount = 1;
    }
    if (cap && gBattleStruct[16] < 6) {
        Mon *mon = gPlayerParty + gBattleStruct[16];
        u32 species = GetMonData3(mon, 11, NULL), exp = GetMonData3(mon, 25, NULL);
        if (mon->b[84] >= cap) return 0;
        if (species && species <= 1375) {
            u32 curve = gBaseStats[species][19];
            if (curve >= 6) return 0;
            u32 max = gExperienceTables[curve][cap];
            if (exp >= max) return 0;
            if (amount > max - exp) return max - exp;
        }
    }
    return amount;
}

// Juste avant gBattleMoveDamage et le message. En cas de refus, reprendre
// le chemin du jeu qui décale le masque des participants puis saute le slot.
__attribute__((naked)) void Adjust(void)
{
    __asm__("bl Award\n"
            "cmp r0, #0\n"
            "beq 1f\n"
            "movs r4, r0\n"
            "ldr r3, =0x02023D50\n"
            "str r0, [r3]\n"
            "ldr r2, =0x02023FC4\n"
            "ldrb r3, [r2, #28]\n"
            "ldr r1, =0x09094A99\n"
            "bx r1\n"
            "1: ldr r3, =0x02023FE8\n"
            "ldr r3, [r3]\n"
            "movs r2, #0\n"
            "ldr r1, =0x09094D37\n"
            "bx r1\n.ltorg\n");
}

typedef u8 (*ItemFn)(Mon *, u16, u8, u8);
u8 Item(Mon *mon, u16 item, u8 slot, u8 move)
{
    if (item == 68 && Cap() && mon->b[84] >= Cap()) return 1;
    return ORIG(item, ItemFn)(mon, item, slot, move);
}

__attribute__((section(".table"), used)) const struct { u32 magic, version, count, mailbox; Hook hooks[8]; } gTable =
{
    MAGIC, 1, 8, (u32)&B,
    {
        { 0, CB1_Overworld, Terrain_Overworld, (void *)slot_overworld },
        { 1, (void *)0x090C2E2C, CheckRepel, NULL },
        { 0, IsWildLevelAllowedByRepel, Terrain_Repel, (void *)slot_repel },
        { 2, (void *)0x09095084, ShareOn, (void *)0x0806E6D1 },
        { 2, (void *)0x09094BD0, Divide, (void *)0x081E460D },
        { 2, (void *)0x09094A90, (void *)0x47184B00, (void *)0x4A534B52 },
        { 2, (void *)0x09094A94, Adjust, (void *)0x7F136018 },
        { 0, (void *)0x08042414, Item, (void *)slot_item },
    }
};
