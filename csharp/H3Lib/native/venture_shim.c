// (cpu_set_t is written as void*: C symbols carry no types.)
// libc functions the .NET NativeAOT runtime uses but Venture's emulated libc doesn't implement.
// Defined here (hidden) so the runtime binds to these at link time and never asks Venture for them.
//
// __sched_cpualloc/__sched_cpufree/__sched_cpucount back the CPU_ALLOC/CPU_COUNT_S macros; the
// runtime uses them to count CPUs at startup. Without them Venture kills the game with SIGSYS in setup().
//
// fallocate only reserves room for a file, which .NET asks for before it writes a text of more than 8192 characters.
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#define HIDDEN __attribute__((visibility("hidden")))

HIDDEN void* __sched_cpualloc(size_t count) {
    size_t bytes = ((count + 63) / 64) * 8;  // CPU_ALLOC_SIZE on LP64
    void* set = malloc(bytes);
    if (set) memset(set, 0, bytes);
    return set;
}

HIDDEN void __sched_cpufree(void* set) { free(set); }

HIDDEN int __sched_cpucount(size_t setsize, const void* set) {
    const unsigned long* words = (const unsigned long*)set;
    int n = 0;
    for (size_t i = 0; i < setsize / sizeof(unsigned long); i++) n += __builtin_popcountl(words[i]);
    return n;
}

HIDDEN int fallocate(int file, int mode, int64_t from, int64_t length) {
    (void)file; (void)mode; (void)from; (void)length;
    return 0;
}
