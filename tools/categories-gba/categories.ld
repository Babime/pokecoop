/* Au bout de la cartouche, après tools/terrain-gba, dans la zone laissée vide par le jeu. */
SECTIONS
{
  setting = 0x0203FFF0;
  . = 0x08FFC000;
  .text : { KEEP(*(.table)) KEEP(*(.slots)) *(.text*) *(.rodata*) }
  /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
  .data : { *(.data*) *(.bss*) *(COMMON) }
  ASSERT(SIZEOF(.data) == 0, "pas de variable en ROM : le réglage est la seule donnée en RAM")
}
