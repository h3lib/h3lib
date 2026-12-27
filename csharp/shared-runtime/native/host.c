// Starts one .NET runtime in the game and hands over to Host.dll. An experiment, see README.md.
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
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>
#include <unwind.h>

#define PACKAGE "com.rustltd.h3vr2"
#define FROM "/sdcard/ModData/" PACKAGE "/h3rt"
#define TO "/data/data/" PACKAGE "/files/h3rt"   // libraries can't be opened from /sdcard

#define say(...) __android_log_print(ANDROID_LOG_INFO, "SharedRt", __VA_ARGS__)

typedef struct {
    const char* id;
    const char* version;
    uint64_t version_long;
} CModInfo;

static double now(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return t.tv_sec * 1000.0 + t.tv_nsec / 1e6;
}

static bool ends(const char* name, const char* with) {
    size_t n = strlen(name), w = strlen(with);
    return n > w && strcmp(name + n - w, with) == 0;
}

static bool copy(const char* name) {
    static char buffer[1 << 16];
    char a[512], b[512];
    snprintf(a, sizeof a, FROM "/%s", name);
    snprintf(b, sizeof b, TO "/%s", name);
    int in = open(a, O_RDONLY | O_CLOEXEC), out = open(b, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0700);
    bool ok = in >= 0 && out >= 0;
    ssize_t n = 0;
    while (ok && (n = read(in, buffer, sizeof buffer)) > 0) ok = write(out, buffer, n) == n;
    if (!ok || n < 0) say("%s can't be copied: %s", name, strerror(errno));
    if (in >= 0) close(in);
    if (out >= 0) close(out);
    return ok && n == 0;
}

static void mono_says(const char* domain, const char* level, const char* message, int fatal, void* data) {
    (void)data;
    say("mono %s %s%s: %s", domain ? domain : "", level ? level : "", fatal ? " FATAL" : "", message);
}

static void* on_a_thread(void* function) {
    say("a thread of the game's calls into C#");
    ((void (*)(void))function)();
    return NULL;
}

// ---- Finding out what Mono does: its calls to these go through us

static uintptr_t mono_base;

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
    mono_base = base;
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

static void swap(void* inside, const char* import, void* to, void** old) {
    Swap s = { (uintptr_t)inside, import, to, old, 0 };
    dl_iterate_phdr(swap_in, &s);
    say("watching %s: %d places", import, s.done);
}

#define FROM_MONO ((unsigned long)((uintptr_t)__builtin_return_address(0) - mono_base))
static void (*real_exit)(int), (*real_abort)(void);
static int (*real_create)(pthread_t*, const pthread_attr_t*, void* (*)(void*), void*);
static int (*real_kill)(pthread_t, int);
static int (*real_sigaction)(int, const struct sigaction*, struct sigaction*);

static _Unwind_Reason_Code step(struct _Unwind_Context* at, void* count) {
    uintptr_t pc = _Unwind_GetIP(at);
    Dl_info info = { 0 };
    dladdr((void*)pc, &info);
    say("  from %s +0x%lx (%s)", info.dli_fname ? info.dli_fname : "?", (unsigned long)(pc - (uintptr_t)info.dli_fbase), info.dli_sname ? info.dli_sname : "?");
    return ++*(int*)count < 24 ? _URC_NO_REASON : _URC_END_OF_STACK;
}

static void our_exit(int code) {
    int count = 0;
    _Unwind_Backtrace(step, &count);
    say("Mono calls exit(%d) from +0x%lx, thread %d", code, FROM_MONO, gettid()); real_exit(code);
}
static void our_abort(void) { say("Mono calls abort() from +0x%lx, thread %d", FROM_MONO, gettid()); real_abort(); }
static int our_create(pthread_t* thread, const pthread_attr_t* how, void* (*run)(void*), void* with) {
    int result = real_create(thread, how, run, with);
    say("Mono starts a thread from +0x%lx, which runs +0x%lx: %d", FROM_MONO, (unsigned long)((uintptr_t)run - mono_base), result);
    return result;
}
static int our_kill(pthread_t thread, int number) {
    int result = real_kill(thread, number);
    say("Mono sends signal %d from +0x%lx: %d", number, FROM_MONO, result);   // none, we hope
    return result;
}

static int our_sigaction(int number, const struct sigaction* to, struct sigaction* old) {
    if (to && (number == SIGPWR || number == SIGXCPU)) {
        say("signal %d stays the game's", number);
        return real_sigaction(number, NULL, old);
    }
    return real_sigaction(number, to, old);
}

// What it prints would be lost.
static void* print(void* pipe_end) {
    FILE* in = fdopen((int)(intptr_t)pipe_end, "r");
    char line[1024];
    while (in && fgets(line, sizeof line, in)) say("printed: %s", line);
    return NULL;
}

static void catch_output(void) {
    int ends[2];
    pthread_t thread;
    if (pipe(ends) != 0) return;
    setvbuf(stdout, NULL, _IONBF, 0);
    dup2(ends[1], 1);
    dup2(ends[1], 2);
    if (pthread_create(&thread, NULL, print, (void*)(intptr_t)ends[0]) == 0) pthread_detach(thread);
}

static bool start(void) {
    double began = now();
    mkdir(TO, 0700);

    size_t room = 1 << 16, used = 0;
    char* assemblies = malloc(room);
    assemblies[0] = 0;
    DIR* dir = opendir(FROM);
    if (!dir) { say("no " FROM); return false; }
    for (struct dirent* e; (e = readdir(dir));) {
        if (ends(e->d_name, ".so") && !copy(e->d_name)) return false;
        if (ends(e->d_name, ".dll")) used += snprintf(assemblies + used, room - used, "%s" FROM "/%s", used ? ":" : "", e->d_name);
        if (used >= room) { say("too many files"); return false; }
    }
    closedir(dir);
    say("files copied after %.0f ms", now() - began);

    void* mono = dlopen(TO "/libcoreclr.so", RTLD_NOW | RTLD_LOCAL);
    if (!mono) { say("dlopen: %s", dlerror()); return false; }
#define GET(type, name, ...) type (*name)(__VA_ARGS__) = (type (*)(__VA_ARGS__))dlsym(mono, #name); if (!name) { say("no " #name); return false; }
    GET(int, monovm_initialize, int, const char**, const char**)
    GET(void, mono_trace_set_log_handler, void*, void*)
    GET(void, mono_trace_set_level_string, const char*)
    GET(void, mono_set_signal_chaining, int)
    GET(void, mono_set_crash_chaining, int)
    GET(void*, mono_jit_init, const char*)
    GET(void*, mono_domain_assembly_open, void*, const char*)
    GET(void*, mono_assembly_get_image, void*)
    GET(void*, mono_class_from_name, void*, const char*, const char*)
    GET(void*, mono_class_get_method_from_name, void*, const char*, int)
    GET(void*, mono_runtime_invoke, void*, void*, void**, void**)
    GET(void*, mono_string_new, void*, const char*)
    GET(void*, mono_object_to_string, void*, void**)
    GET(char*, mono_string_to_utf8, void*)

    // The game's garbage collector stops threads with signals 30 and 24, and so would Mono's: the game's threads then end up in
    // Mono's handler, which ends the game (runs 200 to 204). This way Mono's threads stop by themselves, without signals. It would
    // still take the two, so our_sigaction leaves them to the game.
    setenv("MONO_THREADS_SUSPEND", "coop", 1);
    catch_output();
    void* inside = (void*)mono_jit_init;
    swap(inside, "exit", (void*)our_exit, (void**)&real_exit);
    swap(inside, "abort", (void*)our_abort, (void**)&real_abort);
    swap(inside, "pthread_create", (void*)our_create, (void**)&real_create);
    swap(inside, "pthread_kill", (void*)our_kill, (void**)&real_kill);
    swap(inside, "sigaction", (void*)our_sigaction, (void**)&real_sigaction);
    say("this is thread %d", gettid());

    const char* keys[] = { "TRUSTED_PLATFORM_ASSEMBLIES", "NATIVE_DLL_SEARCH_DIRECTORIES", "System.Globalization.Invariant" };
    const char* values[] = { assemblies, TO, "true" };
    mono_trace_set_log_handler((void*)mono_says, NULL);
    mono_trace_set_level_string("info");
    int result = monovm_initialize(3, keys, values);
    say("monovm_initialize: %d after %.0f ms", result, now() - began);
    if (result) return false;
    // The game's own handlers for crashes come after Mono's.
    mono_set_signal_chaining(1);
    mono_set_crash_chaining(1);
    void* domain = mono_jit_init("h3");
    say(".NET started: %s, after %.0f ms", domain ? "yes" : "no", now() - began);
    if (!domain) return false;

    void* assembly = mono_domain_assembly_open(domain, FROM "/Host.dll");
    void* type = assembly ? mono_class_from_name(mono_assembly_get_image(assembly), "SharedRuntime", "Host") : NULL;
    void* method = type ? mono_class_get_method_from_name(type, "Start", 2) : NULL;
    if (!method) { say("no Host.Start: assembly %p, class %p", assembly, type); return false; }
    void* function = NULL;
    void* arguments[] = { mono_string_new(domain, FROM "/mods"), &function };
    void* thrown = NULL;
    mono_runtime_invoke(method, NULL, arguments, &thrown);
    if (thrown) {
        void* again = NULL;
        void* text = mono_object_to_string(thrown, &again);
        say("Host.Start threw: %s", text && !again ? mono_string_to_utf8(text) : "?");
        return false;
    }
    say("Host.Start is done after %.0f ms", now() - began);
    pthread_t thread;
    if (function && pthread_create(&thread, NULL, on_a_thread, function) == 0) pthread_detach(thread);
    return true;
}

__attribute__((visibility("default"))) void setup(CModInfo* info) {
    info->id = "sharedrt";
    info->version = "0.0.1";
    info->version_long = 0;
}

__attribute__((visibility("default"))) void load(void) {
    if (!start()) say("FAILED");
}

__attribute__((visibility("default"))) void late_load(void) { }
