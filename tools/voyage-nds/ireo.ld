/* Version Noire 2 (IREO v0). Noms et adresses : https://github.com/fuddlesworth/pokebw2 (config/b2_us), comparés avec le jeu. */
EventChain = 0x02016D69;       /* GameEvent_ChainNext */
EventData = 0x02016EDD;        /* GameEvent_GetData */
GetGameData = 0x02016AD9;      /* GSYS_GetGameData */
GetField = 0x02016AF1;         /* GSYS_GetField */
WipeDone = 0x02027ACD;         /* GFL_WipeIsFinished */
FieldPlayer = 0x021804F1;      /* Field_GetPlayer */
PlayerMove = 0x0219A6AD;       /* FieldPlayer_GetMoveStatus */
PlayerBrake = 0x0219A599;      /* FieldPlayer_ForceBrake */
TeleportCreate = 0x0217DD55;   /* EventMapChangeTeleport_Create */
CoreCreate = 0x0217D2B1;       /* EventMapChangeCore_Create */
PrepareActors = 0x0215C6B1;    /* CallEventPrepareResidentActorsForZoneChange */
FadeOut = 0x021B870D;          /* CallFieldMapEntranceOutTransitionDefault */
FadeIn = 0x021B878D;           /* CallFieldMapEntranceInTransition */
PlayerState = 0x020171F5;      /* GameData_GetPlayerState */
FieldSound = 0x0201749D;       /* GameData_GetFieldSoundSystem */
PlaceName = 0x0218055D;        /* Field_GetPlaceName */
SetForm = 0x020175A9;          /* SetPlayerSpecialState */
SetMusic = 0x0202FFC9;         /* FieldSound_SetZoneBGM */
StartMusic = 0x02030001;       /* FieldSound_FadeInImmediate */
ShowPlace = 0x021B50C9;        /* PlaceName_OnZoneChange */
PlaySound = 0x02006255;        /* GFL_SoundSEPlay */
ReturnPlace = 0x02017311;      /* GetReturnLocationIdx */
MainZone = 0x02154EB1;         /* GetRespawnZoneMainZone */
CenterSpawn = 0x02154EC5;      /* SetupTeleportZoneChange */
FlySpawn = 0x020190C9;         /* LoadZoneSpawnInfoCheckRail */
SetEscape = 0x020172BD;        /* GameData_SetEscapeRopeZone */

/* Juste après le programme d'expérience (tools/experience-nds), dans la mémoire que le jeu n'utilise pas. */
SECTIONS
{
    . = 0x023D8400;
    .text : { KEEP(*(.box)) *(.text*) *(.rodata*) }
    /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
    .data : { *(.data*) *(.bss*) *(COMMON) }
    ASSERT(SIZEOF(.data) == 0, "Tout ce qui change est dans la boîte.")
    ASSERT(SIZEOF(.text) <= 0x400, "Programme trop grand.")
}
