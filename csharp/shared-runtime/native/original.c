// H3Lib's native part, as a library of its own: in it the function is hidden, as it is linked into each mod.
#define h3lib_invoke_real hidden_invoke_real
#include "../../H3Lib/native/original.c"
#undef h3lib_invoke_real

Invoker h3lib_invoke_real(void) { return hidden_invoke_real(); }
