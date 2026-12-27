// The .so around a C# mod's DLL, for the mod loader. H3Lib finds it through the environment, as mods can't see each other's symbols,
// and in setup(), which every mod's comes before the first load(), so it doesn't matter which of them is first.
// The build gives MOD_ID, MOD_VERSION, MOD_NAME and MOD_DLL.
#include <android/log.h>
#include <stdio.h>
#include <stdlib.h>
#include "stub.h"

__asm__(".section .rodata\n.balign 16\nmod_dll:\n.incbin \"" MOD_DLL "\"\nmod_dll_end:\n.previous\n");
extern const char mod_dll[] __attribute__((visibility("hidden"))), mod_dll_end[] __attribute__((visibility("hidden")));

static Stub stub = { STUB_FORM, 0, MOD_ID, mod_dll, 0, NULL };

EXPORT void setup(CModInfo* info) {
    info->id = MOD_ID;
    info->version = MOD_VERSION;
    info->version_long = 0;
    char address[32];
    const char* before = getenv(STUBS);
    stub.size = mod_dll_end - mod_dll;
    stub.next = before ? (Stub*)strtoull(before, NULL, 16) : NULL;
    snprintf(address, sizeof address, "%llx", (unsigned long long)(uintptr_t)&stub);
    setenv(STUBS, address, 1);
}

EXPORT void load(void) { }

EXPORT void late_load(void) {
    if (!stub.taken) __android_log_print(ANDROID_LOG_ERROR, MOD_ID, "%s", MOD_NAME " needs the mod H3Lib, which isn't installed, is switched off or didn't start");
}
