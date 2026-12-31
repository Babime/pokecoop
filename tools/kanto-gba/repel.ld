SECTIONS
{
  . = 0x08FFC000;
  .text : { KEEP(*(.table)) KEEP(*(.slots)) *(.text*) *(.rodata*) }
  /DISCARD/ : { *(.comment) *(.ARM.attributes) *(.note*) }
  .data : { *(.data*) *(.bss*) *(COMMON) }
  ASSERT(SIZEOF(.data) == 0, "pas de variable en ROM")
}
