/* Au bout de la cartouche, dans la zone laissée vide par le jeu. */
SECTIONS
{
  settings = 0x0203FFEC;
  . = 0x08FF8000;
  .text : { KEEP(*(.table)) KEEP(*(.slots)) *(.text*) *(.rodata*) }
  /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
  .data : { *(.data*) *(.bss*) *(COMMON) }
  ASSERT(SIZEOF(.data) == 0, "pas de variable en ROM : les réglages sont les seules données en RAM")
}
