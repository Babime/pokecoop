// Déplacements et Repousse permanent de PokeCoop pour Pokémon Émeraude (GBA, Thumb).
//
// Ce programme est ajouté à une copie en mémoire de la ROM et ne fait rien tant que PokeCoop ne demande rien
// dans la boîte aux lettres. C'est le jeu qui change de carte, avec ses propres fonctions, comme pour l'attaque Téléport.
//
// Les noms des fonctions du jeu sont ceux de la communauté ; leurs adresses sont dans jeux/*.ld.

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
void TryFadeOutOldMapMusic(void); void WarpFadeOutScreen(void); void PlayRainStoppingSoundEffect(void); void PlaySE(u16); void FieldCB_DefaultWarpExit(void);
u8 CreateTask(void (*)(u8), u8 priority); void Task_WarpAndLoadMap(u8);
void ObjectEventTurn(u8 *object, u8 direction); void UpdateObjectEventElevationAndPriority(u8 *object, u8 *sprite);
u8 IsWildLevelAllowedByRepel(u8 level); u32 GetMonData3(Mon *, u32 field, u8 *);

enum { SE_WARP_IN = 45, D_EGG = 45, D_LEVEL = 56, D_HP = 57 };

// ---- Boîte aux lettres (partagée avec PokeCoop : voir TerrainGen3.cs) ------------------------------------

#define MAGIC 0x31524554 // « TER1 »
enum { RALLY = 1, HOME = 2 };                       // want
enum { WAITING, STARTED, LANDED, ARRIVED };         // step
typedef struct
{
    u32 magic, calls;
    u8 repel, want, step, pad;                      // 8  : repel et want sont écrits par PokeCoop
    s8 group, num; u8 dir, elevation; s16 x, y;     // 12 : case d'arrivée
} Box;
#define B (*(volatile Box *)0x0203FF40)
#define DUO ((volatile u8 *)0x0203D000)             // combat à deux : son état est à +4
_Static_assert(sizeof(Box) == 20, "à reporter dans TerrainGen3.cs");

// ---- Accroches (même table que tools/duo-gba) ------------------------------------------------------------

typedef struct { u32 kind; const void *at; const void *to; void *back; } Hook;
#define SLOT(n) __attribute__((section(".slots"), aligned(4), used)) static const u32 slot_##n[10] = { 0 }
#define ORIG(n, t) ((t)((u32)slot_##n | 1))
SLOT(overworld); SLOT(repel);

// ---- Départ et arrivée -----------------------------------------------------------------------------------

static u32 Free(void)
{
    if (gMain.cb2 != CB2_Overworld || sLockFieldControls || ScriptContext_IsEnabled() || (gPaletteFade[7] & 0x80)) return 0;
    if (gPlayerAvatar[6] || gPlayerAvatar[3] == 1) return 0;                        // finir le pas en cours
    return *(volatile u32 *)DUO != 0x314F5544 || !DUO[4];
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
    B.want = 0; B.step = STARTED; LockPlayerFieldControls(); HideMapNamePopUpWindow();
    if (want == RALLY)
    {
        s8 group = B.group, num = B.num;
        SetWarpDestination(group, num, -1, 0, 0); sWarpDestination.x = B.x; sWarpDestination.y = B.y;       // les cartes dépassent 127 cases
        // Tunnel et la Corde Sortie ramènent en ville : l'entrée d'une grotte jamais visitée à pied n'est pas connue.
        if (!IsMapTypeOutdoors(GetMapTypeByGroupAndId(group, num))) { u32 *block = (u32 *)gSaveBlock1Ptr; block[9] = block[7]; block[10] = block[8]; }
    }
    else { B.dir = 0; SetWarpDestinationToLastHealLocation(); }
    Overworld_ResetStateAfterTeleport();
    TryFadeOutOldMapMusic(); WarpFadeOutScreen(); PlayRainStoppingSoundEffect(); PlaySE(SE_WARP_IN);
    gFieldCallback = Land; CreateTask(Task_WarpAndLoadMap, 10);
}

void Terrain_Overworld(void)
{
    u32 want;
    if (B.magic != MAGIC) { B.repel = 0; B.want = 0; B.step = WAITING; B.dir = 0; B.magic = MAGIC; }
    B.calls++; want = B.want;
    if (B.step == LANDED && gMain.cb2 == CB2_Overworld && !sLockFieldControls) B.step = ARRIVED;
    if ((want == RALLY || want == HOME) && Free()) Leave(want);
    ORIG(overworld, Fn)();
}

// ---- Repousse permanent ----------------------------------------------------------------------------------

/// Même règle que le Repousse du jeu : seuls passent les Pokémon au moins aussi forts que le premier de l'équipe encore debout.
u8 Terrain_Repel(u8 level)
{
    u32 i; if (B.magic != MAGIC || !B.repel) return ORIG(repel, u8 (*)(u8))(level);
    for (i = 0; i < 6; i++) if (GetMonData3(&gPlayerParty[i], D_HP, NULL) && !GetMonData3(&gPlayerParty[i], D_EGG, NULL)) return level >= GetMonData3(&gPlayerParty[i], D_LEVEL, NULL);
    return 0;
}

__attribute__((section(".table"), used)) const struct { u32 magic, version, count, mailbox; Hook hooks[2]; } gTable =
{
    MAGIC, 1, 2, (u32)&B,
    {
        { 0, CB1_Overworld, Terrain_Overworld, (void *)slot_overworld },
        { 0, IsWildLevelAllowedByRepel, Terrain_Repel, (void *)slot_repel },
    }
};
