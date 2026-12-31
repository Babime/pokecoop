// Déplacement du joueur dans Pokémon Version Noire et Version Noire 2 (DS, Thumb) : Rassemblement et Unstuck.
//
// PokeCoop pose ce programme en mémoire (la cartouche n'est jamais modifiée) et, le temps d'un voyage, le fait appeler à la
// place de la fonction qui propose un évènement au jeu quand rien ne se passe. Le voyage est un évènement ordinaire : le jeu
// ferme la carte, charge l'autre et relance ses scripts d'entrée, comme pour l'attaque Téléport ou après un K.O.
//
// Noms des fonctions du jeu : projets publics swan et pokebw2 ; leurs adresses sont dans le dossier « jeux ».

typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef int s32; typedef short s16;
#define NULL ((void *)0)

typedef struct { u32 type; s16 zone, warp, facing; u16 weight; u32 rail; u32 at[3]; } Spawn;       // ZoneSpawnInfo
typedef struct Event Event; typedef u32 (*EventFn)(Event *, u32 *, void *);
struct Event { Event *parent; EventFn run; u32 state; void *data, *gsys; };
typedef Event *(*Provider)(void *gsys, void *work);
typedef struct { u32 a[4]; Provider provider; void *providerWork; } System;                         // GameSystem
typedef struct { void *gsys, *data, *field; u16 zone, x; Spawn spawn; u32 b[7]; u16 was, season; } Change;   // début d'EventMapChange, le même dans les deux jeux ; la fin est plus courte dans Noire

_Static_assert(sizeof(Spawn) == 28 && __builtin_offsetof(System, provider) == 0x10 && __builtin_offsetof(Change, spawn) == 0x10 && __builtin_offsetof(Change, season) == 0x4A, "structures du jeu");

void EventChain(Event *, Event *next); void *EventData(Event *); void *GetGameData(void *gsys), *GetField(void *gsys); u32 WipeDone(void);
void *FieldPlayer(void *field); u32 PlayerMove(void *); void PlayerBrake(void *);
Event *TeleportCreate(void *gsys), *CoreCreate(Change *, u32 mode), *PrepareActors(void *gsys, void *field);
Event *FadeOut(void *gsys, void *field, u32 type, u32 skip), *FadeIn(void *gsys, void *field, u32 type, u32 skip, u32 lcd, u32 a, u32 b);
void *PlayerState(void *data), *FieldSound(void *data), *PlaceName(void *field); void SetForm(void *state, u32 form);
void SetMusic(void *sound, void *data, u32 zone, u32 season), StartMusic(void *sound, void *data), ShowPlace(void *name, s32 zone), PlaySound(u32);
u32 ReturnPlace(void *data), MainZone(u32 place); void CenterSpawn(u32 place, Spawn *), FlySpawn(Spawn *, u32 zone), SetEscape(void *data, Spawn *);

enum { NOTHING, RALLY, UNSTUCK };
enum { WAITING, STARTED, ARRIVED };
enum { FADE_BLACK = 0, MODE_TELEPORT = 3, SOUND_TELEPORT = 0x6E7 };

// Partagé avec PokeCoop : voir VoyageGen5.cs.
typedef struct
{
    u32 magic; Provider entry;          // 0
    Provider original;                  // 8  : celui du jeu, remis dès le départ
    u8 want, step, form, unused;        // 12 : ce qui est demandé, où on en est, à pied ou en surf
    Spawn spawn;                        // 16 : arrivée
} Box;
static Event *Provide(void *gsys, void *work);
__attribute__((section(".box"), used)) volatile Box box = { 0x31594F56, Provide, NULL, 0, 0, 0, 0, { 0 } };      // « VOY1 »
_Static_assert(__builtin_offsetof(Box, want) == 12 && __builtin_offsetof(Box, spawn) == 16 && sizeof(Box) == 44, "à reporter dans VoyageGen5.cs");

/// Mêmes étapes que l'attaque Téléport, avec un simple fondu : son mouvement de caméra n'est prévu que dehors.
static u32 Travel(Event *e, u32 *state, void *work)
{
    Change *c = work; Event *next;
    switch ((*state)++)
    {
    case 0: next = PrepareActors(c->gsys, c->field); break;
    case 1: PlaySound(SOUND_TELEPORT); next = FadeOut(c->gsys, c->field, FADE_BLACK, 0); break;
    case 2:
    {
        void *sound = FieldSound(c->data); u32 place = ReturnPlace(c->data); Spawn escape;
        SetForm(PlayerState(c->data), box.form);
        // Tunnel et la Corde Sortie ramènent à la ville du dernier Centre, comme après un K.O. : ce joueur n'est pas entré ici à pied.
        if (place) { FlySpawn(&escape, MainZone(place)); SetEscape(c->data, &escape); }
        SetMusic(sound, c->data, (u16)c->spawn.zone, (u8)c->season); StartMusic(sound, c->data);
        next = CoreCreate(c, MODE_TELEPORT); break;
    }
    case 3: next = FadeIn(c->gsys, c->field, FADE_BLACK, 0, 1, 0, 0); break;
    default: ShowPlace(PlaceName(c->field), c->spawn.zone); box.step = ARRIVED; return 1;
    }
    EventChain(e, next); return 0;
}

static Event *Provide(void *gsys, void *work)
{
    Event *e = box.original(gsys, work); void *field, *player; Change *c; u32 move, want = box.want;
    if (e || !want || !WipeDone()) return e;                                          // le jeu a mieux à faire : dialogue, combat, porte…
    field = GetField(gsys); player = field ? FieldPlayer(field) : NULL; if (!player) return NULL;
    move = PlayerMove(player); if (move != 0 && move != 3) return NULL;               // au milieu d'un pas
    PlayerBrake(player);
    e = TeleportCreate(gsys); e->run = Travel; c = EventData(e);
    if (want == UNSTUCK) { box.form = 0; CenterSpawn(ReturnPlace(c->data), &c->spawn); }
    else { u32 i; for (i = 0; i < sizeof(Spawn) / 4; i++) ((u32 *)&c->spawn)[i] = ((volatile u32 *)&box.spawn)[i]; }
    box.want = NOTHING; box.step = STARTED; ((System *)gsys)->provider = box.original;
    return e;
}
