// Runs the code behind a hook through il2cpp's own "invoke", which catches the game's exceptions.
//
// For that il2cpp is given a copy of the method whose code is what the hook replaced (Original.cs). The code
// would then be told that the copy is its method. Another mod's hook may look things up by that, so this
// passes the real one on. It ends in a jump and has no stack frame, so exceptions go past it like past nothing.
#include <stdint.h>

typedef void (*Code)(void);
typedef void (*Invoker)(Code code, const void* method, void* self, void** args, void* result);

// What Original.cs makes: il2cpp's MethodInfo (88 bytes in Unity 6), then ours.
typedef struct {
    uint8_t method_info[88];
    const void* real;
    Invoker invoke;
} Copy;

static void invoke_real(Code code, const void* method, void* self, void** args, void* result) {
    const Copy* copy = (const Copy*)method;
    copy->invoke(code, copy->real, self, args, result);
}

__attribute__((visibility("hidden"))) Invoker h3lib_invoke_real(void) { return invoke_real; }
