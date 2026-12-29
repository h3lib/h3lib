// The mod H3Lib: starts one .NET runtime in the game and gives it H3Lib.dll, which runs the mods made with it (SharedHost.cs).
//
// The runtime is Mono, the one Microsoft builds for Android. Its files and H3Lib.dll are inside this .so, as mod managers install
// nothing else, and are written out once: the runtime opens them by name.
#define _GNU_SOURCE
#include <android/log.h>
#include <dirent.h>
#include <dlfcn.h>
#include <elf.h>
#include <errno.h>
#include <fcntl.h>
#include <link.h>
#include <pthread.h>
#include <signal.h>
#include <stdbool.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>
#include "stub.h"

// The app csharp/questcheck has other ones.
#ifndef HOME
#define HOME "/data/data/com.rustltd.h3vr2/files"
#define ENTRY "H3Lib.dll"
#endif
#define FILES HOME "/h3lib"

#define say(...) __android_log_print(ANDROID_LOG_INFO, "H3Lib", __VA_ARGS__)
#define fail(...) (__android_log_print(ANDROID_LOG_ERROR, "H3Lib", __VA_ARGS__), false)

// Made by build.ps1: for each file its name and size in 64 bytes, then what is in it.
__asm__(".section .rodata\n.balign 16\npack:\n.incbin \"" PACK "\"\npack_end:\n.previous\n");
extern const char pack[] __attribute__((visibility("hidden"))), pack_end[] __attribute__((visibility("hidden")));

typedef struct {
    char name[56];
    int64_t size;
} Packed;

static double now(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return t.tv_sec * 1000.0 + t.tv_nsec / 1e6;
}

static bool ends(const char* name, const char* with) {
    size_t n = strlen(name), w = strlen(with);
    return n > w && strcmp(name + n - w, with) == 0;
}

static bool write_file(const char* name, const char* data, int64_t size) {
    char path[256];
    snprintf(path, sizeof path, FILES "/%s", name);
    int out = open(path, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0700);
    if (out < 0) return fail("%s can't be written: %s", path, strerror(errno));
    while (size > 0) {
        ssize_t n = write(out, data, size > 1 << 20 ? 1 << 20 : size);
        if (n <= 0) break;
        data += n;
        size -= n;
    }
    bool ok = close(out) == 0 && size == 0;
    return ok || fail("%s can't be written: %s", path, strerror(errno));
}

// BUILD is a hash of what is packed. It is written last, so files of a start that was cut off are written again.
static bool there_already(void) {
    char found[80] = "";
    int in = open(FILES "/build", O_RDONLY | O_CLOEXEC);
    if (in < 0) return false;
    ssize_t n = read(in, found, sizeof found - 1);
    close(in);
    return n == (ssize_t)strlen(BUILD) && strcmp(found, BUILD) == 0;
}

// Writes the files, if they aren't there, and lists the DLLs.
static char* unpack(void) {
    mkdir(HOME, 0771);
    mkdir(FILES, 0700);
    bool there = there_already();
    if (!there) unlink(FILES "/build");
    size_t room = 1 << 16, used = 0;
    char* dlls = malloc(room);
    for (const char* at = pack; at < pack_end;) {
        const Packed* file = (const Packed*)at;
        const char* data = at + sizeof *file;
        if (!there && !write_file(file->name, data, file->size)) return NULL;
        if (ends(file->name, ".dll")) used += snprintf(dlls + used, room - used, "%s" FILES "/%s", used ? ":" : "", file->name);
        if (used >= room) { fail("too many files"); return NULL; }
        at = data + ((file->size + 15) & ~15LL);
    }
    if (!there && !write_file("build", BUILD, strlen(BUILD))) return NULL;
    return dlls;
}

static void mono_says(const char* domain, const char* level, const char* message, int fatal, void* data) {
    (void)data;
    say("mono %s %s%s: %s", domain ? domain : "", level ? level : "", fatal ? " FATAL" : "", message);
}

// ---- Two signals that Mono must not have
//
// The game's garbage collector stops threads with SIGPWR and SIGXCPU. Mono would take the same two, and the game's threads would end
// up in Mono's handler, which ends or hangs the game. With MONO_THREADS_SUSPEND=coop it doesn't need them, but takes them all the
// same, so its calls to sigaction go through us.

typedef struct {
    uintptr_t inside;
    const char* import;
    void* to;
    void** old;
    int done;
} Swap;

static int swap_in(struct dl_phdr_info* library, size_t size, void* data) {
    (void)size;
    Swap* s = data;
    uintptr_t base = library->dlpi_addr, relro = 0, relro_end = 0;
    const ElfW(Dyn)* dynamic = NULL;
    bool here = false;
    for (int i = 0; i < library->dlpi_phnum; i++) {
        const ElfW(Phdr)* p = &library->dlpi_phdr[i];
        uintptr_t at = base + p->p_vaddr;
        if (p->p_type == PT_LOAD && s->inside >= at && s->inside < at + p->p_memsz) here = true;
        if (p->p_type == PT_DYNAMIC) dynamic = (const ElfW(Dyn)*)at;
        if (p->p_type == PT_GNU_RELRO) { relro = at; relro_end = at + p->p_memsz; }
    }
    if (!here || !dynamic) return here;
    const ElfW(Rela)* tables[2] = { NULL, NULL };
    size_t bytes[2] = { 0, 0 };
    const ElfW(Sym)* symbols = NULL;
    const char* names = NULL;
    for (; dynamic->d_tag != DT_NULL; dynamic++) {
        uintptr_t at = base + dynamic->d_un.d_ptr;
        if (dynamic->d_tag == DT_JMPREL) tables[0] = (const ElfW(Rela)*)at;
        else if (dynamic->d_tag == DT_PLTRELSZ) bytes[0] = dynamic->d_un.d_val;
        else if (dynamic->d_tag == DT_RELA) tables[1] = (const ElfW(Rela)*)at;
        else if (dynamic->d_tag == DT_RELASZ) bytes[1] = dynamic->d_un.d_val;
        else if (dynamic->d_tag == DT_SYMTAB) symbols = (const ElfW(Sym)*)at;
        else if (dynamic->d_tag == DT_STRTAB) names = (const char*)at;
    }
    for (int t = 0; t < 2; t++)
        for (size_t i = 0; tables[t] && i < bytes[t] / sizeof(ElfW(Rela)); i++) {
            const ElfW(Rela)* r = &tables[t][i];
            uint32_t symbol = ELF64_R_SYM(r->r_info);
            if (!symbol || strcmp(names + symbols[symbol].st_name, s->import) != 0) continue;
            void** slot = (void**)(base + r->r_offset);
            uintptr_t page = sysconf(_SC_PAGESIZE), from = (uintptr_t)slot & ~(page - 1);
            bool closed = (uintptr_t)slot >= relro && (uintptr_t)slot < relro_end;
            if (closed && mprotect((void*)from, page, PROT_READ | PROT_WRITE) != 0) { say("%s: mprotect: %s", s->import, strerror(errno)); continue; }
            *s->old = *slot;
            *slot = s->to;
            if (closed) mprotect((void*)from, page, PROT_READ);
            s->done++;
        }
    return 1;
}

static int (*real_sigaction)(int, const struct sigaction*, struct sigaction*);

static int our_sigaction(int number, const struct sigaction* to, struct sigaction* old) {
    return real_sigaction(number, number == SIGPWR || number == SIGXCPU ? NULL : to, old);
}

static bool keep_signals(void* inside) {
    Swap s = { (uintptr_t)inside, "sigaction", (void*)our_sigaction, (void**)&real_sigaction, 0 };
    dl_iterate_phdr(swap_in, &s);
    return s.done > 0 || fail("Mono's sigaction wasn't found, so .NET would stop the game; not starting it");
}

// ---- .NET's own libraries
//
// A loaded library is found by its name, so where another .NET runs in the game too (Condiment), ours would get that one's
// libSystem.Native.so. build.ps1 gives ours a name of its own.
//
// Reserving room for a file, before a text of more than 8192 characters is written: Venture has no fallocate and stops the game.
// The file is as long as what is written either way.
static int32_t reserve_nothing(intptr_t file, int64_t from, int64_t length) {
    (void)file; (void)from; (void)length;
    return 0;
}

static const void* our_library(const char* library, const char* function) {
    static struct { char name[64]; void* handle; } open[8];
    if (!library || !function || strncmp(library, "libSystem.", 10) != 0 || strlen(library) >= sizeof open[0].name) return NULL;
    if (strcmp(function, "SystemNative_FAllocate") == 0) return (const void*)reserve_nothing;
    static pthread_mutex_t one = PTHREAD_MUTEX_INITIALIZER;
    pthread_mutex_lock(&one);
    void* handle = NULL;
    for (int i = 0; i < 8; i++) {
        if (!open[i].name[0]) {
            char path[256];
            snprintf(path, sizeof path, FILES "/libH3Libs.%s%s", library + 10, ends(library, ".so") ? "" : ".so");
            open[i].handle = dlopen(path, RTLD_NOW | RTLD_LOCAL);
            if (!open[i].handle) say("%s: %s", library, dlerror());
            strcpy(open[i].name, library);
        }
        if (strcmp(open[i].name, library) == 0) { handle = open[i].handle; break; }
    }
    pthread_mutex_unlock(&one);
    return handle ? dlsym(handle, function) : NULL;
}

// ---- Starting

static void (*managed_late_load)(void);

static bool start(void) {
    double began = now();
    const char* dlls = unpack();
    if (!dlls) return false;
    double unpacked = now();

    void* mono = dlopen(FILES "/libcoreclr.so", RTLD_NOW | RTLD_LOCAL);
    if (!mono) return fail("dlopen: %s", dlerror());
#define GET(type, name, ...) type (*name)(__VA_ARGS__) = (type (*)(__VA_ARGS__))dlsym(mono, #name); if (!name) return fail("no " #name)
    GET(int, monovm_initialize, int, const char**, const char**);
    GET(void, mono_trace_set_log_handler, void*, void*);
    GET(void, mono_trace_set_level_string, const char*);
    GET(void, mono_set_signal_chaining, int);
    GET(void*, mono_jit_init, const char*);
    GET(void*, mono_domain_assembly_open, void*, const char*);
    GET(void*, mono_assembly_get_image, void*);
    GET(void*, mono_class_from_name, void*, const char*, const char*);
    GET(void*, mono_class_get_method_from_name, void*, const char*, int);
    GET(void*, mono_runtime_invoke, void*, void*, void**, void**);
    GET(void*, mono_object_to_string, void*, void**);
    GET(char*, mono_string_to_utf8, void*);

    setenv("MONO_THREADS_SUSPEND", "coop", 1);
    if (!keep_signals((void*)mono_jit_init)) return false;
    mono_trace_set_log_handler((void*)mono_says, NULL);
    mono_trace_set_level_string("error");
    const char* keys[] = { "TRUSTED_PLATFORM_ASSEMBLIES", "NATIVE_DLL_SEARCH_DIRECTORIES", "System.Globalization.Invariant", "PINVOKE_OVERRIDE" };
    char override[32];
    snprintf(override, sizeof override, "0x%llx", (unsigned long long)(uintptr_t)our_library);
    const char* values[] = { dlls, FILES, "true", override };
    int result = monovm_initialize(4, keys, values);
    if (result) return fail("monovm_initialize: %d", result);
    // What isn't ours goes on to the handlers from before us: the game's, or another .NET's, where it is a common exception. Not
    // mono_set_crash_chaining: Mono then first writes a report as if the game had crashed.
    mono_set_signal_chaining(1);
    void* domain = mono_jit_init("h3lib");
    if (!domain) return fail(".NET didn't start");
    double started = now();

    void* assembly = mono_domain_assembly_open(domain, FILES "/" ENTRY);
    void* type = assembly ? mono_class_from_name(mono_assembly_get_image(assembly), "H3Lib", "SharedHost") : NULL;
    void* method = type ? mono_class_get_method_from_name(type, "Start", 2) : NULL;
    if (!method) return fail(ENTRY " has no SharedHost.Start");
    const char* stubs = getenv(STUBS);
    intptr_t first = stubs ? (intptr_t)strtoull(stubs, NULL, 16) : 0;
    void* arguments[] = { &first, &managed_late_load };
    void* thrown = NULL;
    mono_runtime_invoke(method, NULL, arguments, &thrown);
    if (thrown) {
        void* again = NULL;
        void* text = mono_object_to_string(thrown, &again);
        return fail("SharedHost.Start threw: %s", text && !again ? mono_string_to_utf8(text) : "?");
    }
    say("ready: files %.0f ms, .NET %.0f ms, mods %.0f ms", unpacked - began, started - unpacked, now() - started);
    return true;
}

EXPORT void setup(CModInfo* info) {
    info->id = "h3lib";
    info->version = VERSION;
    info->version_long = 0;
}

EXPORT void load(void) { start(); }

EXPORT void late_load(void) {
    if (managed_late_load) managed_late_load();
}

// ---- Condiment
//
// A mod loader on a Quest without a PC (github.com/cyclone018/Condiment-Standalone). It calls h3mod_init of each .so in its mods
// folder, once the game's il2cpp runs, and knows nothing of setup() and load(). So this does its work for the mods made with H3Lib,
// which are the same .so files as elsewhere. It also has a .NET of its own in the game: see build.ps1 for how they stay apart.
#ifndef GAME_FILES
#define GAME_FILES "/sdcard/Android/data/com.rustltd.h3vr2/files"
#endif

// The start of its H3ModAPI, version 1 to 3. The functions we don't use are only counted.
typedef struct {
    int version;
    void (*log)(const char*, ...);
    void* unused[15];
    void (*on_frame)(void (*)(void));
} Condiment;

static bool copy(const char* from, const char* to) {
    int in = open(from, O_RDONLY | O_CLOEXEC);
    if (in < 0) return false;
    int out = open(to, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0700);
    if (out < 0) { close(in); return false; }
    char part[1 << 16];
    ssize_t n;
    while ((n = read(in, part, sizeof part)) > 0 && write(out, part, n) == n) { }
    close(in);
    return close(out) == 0 && n == 0;
}

static int by_name(const struct dirent** a, const struct dirent** b) { return strcmp((*a)->d_name, (*b)->d_name); }

static int is_mod(const struct dirent* file) {
    return strncmp(file->d_name, "lib", 3) == 0 && ends(file->d_name, ".so") && strcmp(file->d_name, "libh3lib.so") != 0;
}

// Android starts no library from /sdcard, so they are copied first.
static void sign_up(void) {
    struct dirent** files;
    int count = scandir(GAME_FILES "/mods", &files, is_mod, by_name);
    mkdir(HOME "/h3lib-mods", 0700);
    for (int i = 0; i < count; i++) {
        char from[512], to[512];
        snprintf(from, sizeof from, GAME_FILES "/mods/%s", files[i]->d_name);
        snprintf(to, sizeof to, HOME "/h3lib-mods/%s", files[i]->d_name);
        void* mod = copy(from, to) ? dlopen(to, RTLD_NOW | RTLD_LOCAL) : NULL;
        void (*its_setup)(CModInfo*) = mod ? (void (*)(CModInfo*))dlsym(mod, "setup") : NULL;
        CModInfo info = { 0 };
        if (its_setup && !dlsym(mod, "h3mod_init")) its_setup(&info);
        else if (!mod) fail("%s can't be loaded", files[i]->d_name);
        free(files[i]);
    }
    if (count >= 0) free(files);
}

static void first_frame(void) {
    static bool done;
    if (done) return;
    done = true;
    late_load();
}

EXPORT void h3mod_init(const Condiment* condiment) {
    setenv("H3LIB_DATA", GAME_FILES "/ModData", 1);
    sign_up();
    if (start()) condiment->on_frame(first_frame);
    else condiment->log("H3Lib didn't start: see the lines of H3Lib in logcat");
}
