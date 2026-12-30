/* Au bout de la cartouche, dans la zone laissée vide par le jeu. */
SECTIONS
{
  . = 0x08FFA000;
  .text : { KEEP(*(.table)) KEEP(*(.slots)) *(.text*) *(.rodata*) }
  /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
  .data : { *(.data*) *(.bss*) *(COMMON) }
  ASSERT(SIZEOF(.data) == 0, "pas de variable en ROM : tout va dans la boîte aux lettres")
}
