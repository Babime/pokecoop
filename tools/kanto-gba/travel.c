// Déplacements de PokeCoop pour Rouge Feu et Vert Feuille en français (d'après tools/terrain-gba).
//
// C'est le jeu qui change de carte, avec ses propres fonctions, comme pour l'attaque Téléport.
// Le programme ne fait rien tant que PokeCoop ne demande rien dans la boîte aux lettres.
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;
typedef signed char s8;
typedef short s16;
typedef void (*Callback)(void);

typedef struct { s8 group, map, warp, padding; s16 x, y; } Warp;

extern struct { Callback input, field; } gMain;
extern Callback gFieldCallback;
extern Warp sWarpDestination;
extern u8 *gSaveBlock1Ptr;
extern u8 sLockFieldControls, sInHelpSystem, gQuestLogState;
extern u8 gPaletteFade[], gPlayerAvatar[], gObjectEvents[16][0x24], gSprites[][0x44];

void CB1_Overworld(void);
void CB2_Overworld(void);
u8 ScriptContext_IsEnabled(void);
void LockPlayerFieldControls(void);
void DismissMapNamePopup(void);
void SetWarpDestinationToLastHealLocation(void);
void Overworld_ResetStateAfterTeleport(void);
u8 GetMapTypeByGroupAndId(s8 group, s8 map);
u8 IsMapTypeOutdoors(u8 type);
void TryFadeOutOldMapMusic(void);
void WarpFadeOutScreen(void);
void PlayRainStoppingSoundEffect(void);
void PlaySE(u16 sound);
void FieldCB_DefaultWarpExit(void);
u8 CreateTask(void (*task)(u8), u8 priority);
void Task_Teleport2Warp(u8 task);
void ObjectEventTurn(u8 *object, u8 direction);
void UpdateObjectEventElevationAndPriority(u8 *object, u8 *sprite);

// Boîte aux lettres : mêmes positions que KantoTravel.cs.
enum { MAGIC = 0x3254564B, SE_WARP_IN = 39, QUEST_LOG_PLAYBACK = 2 };
enum { RALLY = 1, HOME = 2 };                       // want
enum { WAITING, STARTED, LANDED, ARRIVED };         // step
typedef struct
{
    u32 magic;
    u8 want, step, direction, elevation;            // want est écrit par PokeCoop
    s8 group, map, duo, padding;                    // duo : un combat à deux occupe le jeu
    s16 x, y;
} Box;
#define BOX (*(volatile Box *)0x0203FF50)
_Static_assert(sizeof(Box) == 16, "à reporter dans KantoTravel.cs");

__attribute__((section(".slots"), aligned(4), used))
static const u32 original[10] = { 0 };

static int Free(void)
{
    if (gMain.field != CB2_Overworld || sLockFieldControls || sInHelpSystem || ScriptContext_IsEnabled()
        || (gPaletteFade[7] & 0x80) || gQuestLogState == QUEST_LOG_PLAYBACK)
        return 0;
    // Finir le pas en cours.
    return !gPlayerAvatar[6] && gPlayerAvatar[3] != 1 && !BOX.duo;
}

// Appelée par le jeu quand la nouvelle carte est prête.
static void Land(void)
{
    FieldCB_DefaultWarpExit();
    if (BOX.step != STARTED)
        return;
    BOX.step = LANDED;
    if (BOX.direction)
    {
        u8 *me = gObjectEvents[gPlayerAvatar[5]];
        if (BOX.elevation)
            me[0x0B] = BOX.elevation;               // sur ou sous un pont
        UpdateObjectEventElevationAndPriority(me, gSprites[me[4]]);
        ObjectEventTurn(me, BOX.direction);
    }
}

static void Leave(u32 want)
{
    BOX.want = 0;
    BOX.step = STARTED;
    LockPlayerFieldControls();
    DismissMapNamePopup();
    if (want == RALLY)
    {
        s8 group = BOX.group, map = BOX.map;
        sWarpDestination.group = group;
        sWarpDestination.map = map;
        sWarpDestination.warp = -1;
        sWarpDestination.x = BOX.x;
        sWarpDestination.y = BOX.y;
        // Tunnel et Corde Sortie ramènent en ville : l'entrée d'une grotte jamais visitée à pied n'est pas connue.
        if (!IsMapTypeOutdoors(GetMapTypeByGroupAndId(group, map)))
        {
            u32 *save = (u32 *)gSaveBlock1Ptr;
            save[9] = save[7];
            save[10] = save[8];
        }
    }
    else
    {
        BOX.direction = 0;
        SetWarpDestinationToLastHealLocation();
    }
    Overworld_ResetStateAfterTeleport();
    TryFadeOutOldMapMusic();
    WarpFadeOutScreen();
    PlayRainStoppingSoundEffect();
    PlaySE(SE_WARP_IN);
    gFieldCallback = Land;
    CreateTask(Task_Teleport2Warp, 10);
}

static void Travel(void)
{
    if (BOX.magic != MAGIC)
    {
        BOX.want = 0;
        BOX.step = WAITING;
        BOX.direction = 0;
        BOX.duo = 0;
        BOX.magic = MAGIC;
    }
    if (BOX.step == LANDED && gMain.field == CB2_Overworld && !sLockFieldControls)
        BOX.step = ARRIVED;
    u32 want = BOX.want;
    if ((want == RALLY || want == HOME) && Free())
        Leave(want);
    ((Callback)((u32)original | 1))();
}

__attribute__((section(".table"), used))
const struct
{
    u32 magic, version, count, mailbox;
    struct { u32 kind; const void *at, *to, *back; } hook;
} table = { MAGIC, 2, 1, (u32)&BOX, { 0, CB1_Overworld, Travel, original } };
