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
