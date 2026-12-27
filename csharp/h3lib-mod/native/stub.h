// How a mod's .so tells H3Lib about the DLL inside it. SharedHost.cs has the same struct. Mods that are out there keep the form they
// were built with, so a change needs a new number, and the old one must go on working.
#include <stdint.h>

#define STUB_FORM 1
#define STUBS "H3LIB_MODS"   // environment variable with the address of the last one that signed up

typedef struct Stub {
    uint32_t form;
    uint32_t taken;   // set by H3Lib
    const char* id;
    const void* dll;
    int64_t size;
    struct Stub* next;
} Stub;

// What the loader passes to setup().
typedef struct {
    const char* id;
    const char* version;
    uint64_t version_long;
} CModInfo;

#define EXPORT __attribute__((visibility("default")))
