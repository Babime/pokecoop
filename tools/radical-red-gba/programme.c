// Radical Red, BPRE v0. Adapté du programme terrain d'Émeraude.
// Les réglages sont hors des secteurs de sauvegarde étendus de CFRU.
typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef signed char s8; typedef short s16;
typedef void (*Fn)(void);
#define NULL ((void *)0)

typedef struct { u8 b[100]; } Mon;
extern Mon gPlayerParty[6];
void CB1_Overworld(void);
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
SLOT(overworld); SLOT(repel);

void Terrain_Overworld(void)
{
    if (B.magic != MAGIC) { B.repel = 0; B.want = 0; B.step = WAITING; B.dir = 0; B.magic = MAGIC; }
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

__attribute__((section(".table"), used)) const struct { u32 magic, version, count, mailbox; Hook hooks[3]; } gTable =
{
    MAGIC, 1, 3, (u32)&B,
    {
        { 0, CB1_Overworld, Terrain_Overworld, (void *)slot_overworld },
        { 1, (void *)0x090C2E2C, CheckRepel, NULL },
        { 0, IsWildLevelAllowedByRepel, Terrain_Repel, (void *)slot_repel },
    }
};
