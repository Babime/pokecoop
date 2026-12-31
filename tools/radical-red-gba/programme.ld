/* Au bout de la cartouche, dans la zone laissée vide par le jeu. */
SECTIONS
{
  . = 0x09FD0000;
  .text : { KEEP(*(.table)) KEEP(*(.slots)) *(.text*) *(.rodata*) }
  /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
  .data : { *(.data*) *(.bss*) *(COMMON) }
  ASSERT(SIZEOF(.data) == 0, "pas de variable en ROM : tout va dans la boîte aux lettres")
}

CB1_Overworld = 0x08056535;
IsWildLevelAllowedByRepel = 0x0808310D;
GetMonData3 = 0x0803FBE9;
gPlayerParty = 0x02024284;
VarGet = 0x0806E569;
CheckLevel = 0x090C2E45;
gMain = 0x030030F0;
gFieldCallback = 0x03005020;
sWarpDestination = 0x02031DBC;
gSaveBlock1Ptr = 0x03005008;
sLockFieldControls = 0x03000F9C;
gPaletteFade = 0x02037AB8;
gPlayerAvatar = 0x02037078;
gObjectEvents = 0x02036E38;
gSprites = 0x0202063C;
CB2_Overworld = 0x080565B5;
ScriptContext_IsEnabled = 0x08069A65;
LockPlayerFieldControls = 0x08069941;
SetWarpDestination = 0x0805538D;
SetWarpDestinationToLastHealLocation = 0x080554A5;
Overworld_ResetStateAfterTeleport = 0x08054D09;
GetMapTypeByGroupAndId = 0x08056159;
IsMapTypeOutdoors = 0x080561D9;
FieldCB_DefaultWarpExit = 0x0807DF65;
DoWarp = 0x0807E439;
ObjectEventTurn = 0x0805F219;
UpdateObjectEventElevationAndPriority = 0x080681ED;
gBattleStruct = 0x02023FE8;
gExperienceTables = 0x0915514C;
gBaseStats = 0x097B98EC;
FlagGet = 0x0806E6D1;
GameDivide = 0x081E460D;
