#include "h3lib/il2cpp.hpp"

#include <dlfcn.h>

#include <cstring>

#include "h3lib/log.hpp"

namespace h3lib::il2cpp {

namespace api {
Il2CppDomain* (*domain_get)();
void* (*thread_current)();
void* (*thread_attach)(Il2CppDomain*);
void (*thread_detach)(void*);
const Il2CppAssembly** (*domain_get_assemblies)(const Il2CppDomain*, size_t*);
const Il2CppImage* (*assembly_get_image)(const Il2CppAssembly*);
Il2CppClass* (*class_from_name)(const Il2CppImage*, const char*, const char*);
const MethodInfo* (*class_get_methods)(Il2CppClass*, void**);
const char* (*class_get_name)(Il2CppClass*);
const char* (*class_get_namespace)(Il2CppClass*);
const Il2CppType* (*class_get_type)(Il2CppClass*);
FieldInfo* (*class_get_field_from_name)(Il2CppClass*, const char*);
const char* (*method_get_name)(const MethodInfo*);
uint32_t (*method_get_param_count)(const MethodInfo*);
const Il2CppType* (*method_get_param)(const MethodInfo*, uint32_t);
bool (*method_is_generic)(const MethodInfo*);
Il2CppClass* (*method_get_class)(const MethodInfo*);
char* (*type_get_name)(const Il2CppType*);
Il2CppObject* (*type_get_object)(const Il2CppType*);
Il2CppObject* (*object_new)(Il2CppClass*);
Il2CppClass* (*object_get_class)(Il2CppObject*);
void* (*object_unbox)(Il2CppObject*);
Il2CppObject* (*runtime_invoke)(const MethodInfo*, void*, void**, Il2CppException**);
void (*format_exception)(const Il2CppException*, char*, int);
Il2CppString* (*string_new)(const char*);
int32_t (*string_length)(Il2CppString*);
const uint16_t* (*string_chars)(Il2CppString*);
Il2CppArray* (*array_new)(Il2CppClass*, uintptr_t);
size_t (*field_get_offset)(FieldInfo*);
void (*field_get_value)(Il2CppObject*, FieldInfo*, void*);
void (*field_set_value)(Il2CppObject*, FieldInfo*, void*);
void* (*gchandle_new)(Il2CppObject*, bool);
void (*gchandle_free)(void*);
Il2CppObject* (*gchandle_get_target)(void*);
}  // namespace api

namespace {

bool g_ready;

template <typename T>
bool resolve(void* lib, const char* name, T& out) {
    out = reinterpret_cast<T>(dlsym(lib, name));
    if (!out) H3LIB_LOGE("missing il2cpp export %s", name);
    return out != nullptr;
}

}  // namespace

bool init() {
    if (g_ready) return true;
    void* lib = dlopen("libil2cpp.so", RTLD_NOW | RTLD_NOLOAD);
    if (!lib) {
        H3LIB_LOGE("libil2cpp.so is not loaded: %s", dlerror());
        return false;
    }
    bool ok = true;
#define R(n) ok &= resolve(lib, "il2cpp_" #n, api::n)
    R(domain_get);
    R(thread_current);
    R(thread_attach);
    R(thread_detach);
    R(domain_get_assemblies);
    R(assembly_get_image);
    R(class_from_name);
    R(class_get_methods);
    R(class_get_name);
    R(class_get_namespace);
    R(class_get_type);
    R(class_get_field_from_name);
    R(method_get_name);
    R(method_get_param_count);
    R(method_get_param);
    R(method_is_generic);
    R(method_get_class);
    R(type_get_name);
    R(type_get_object);
    R(object_new);
    R(object_get_class);
    R(object_unbox);
    R(runtime_invoke);
    R(format_exception);
    R(string_new);
    R(string_length);
    R(string_chars);
    R(array_new);
    R(field_get_offset);
    R(field_get_value);
    R(field_set_value);
    R(gchandle_new);
    R(gchandle_free);
    R(gchandle_get_target);
#undef R
    g_ready = ok;
    return ok;
}

Il2CppClass* find_class(const char* ns, const char* name) {
    size_t count = 0;
    const Il2CppAssembly** assemblies = api::domain_get_assemblies(api::domain_get(), &count);
    for (size_t i = 0; i < count; i++) {
        if (Il2CppClass* k = api::class_from_name(api::assembly_get_image(assemblies[i]), ns, name)) return k;
    }
    H3LIB_LOGE("class %s.%s not found", ns, name);
    return nullptr;
}

namespace {

std::string param_list(const MethodInfo* m) {
    std::string sig;
    for (uint32_t i = 0; i < api::method_get_param_count(m); i++) {
        if (i) sig += ", ";
        sig += api::type_get_name(api::method_get_param(m, i));
    }
    return sig;
}

std::string class_name(Il2CppClass* k) {
    std::string ns = api::class_get_namespace(k);
    return ns.empty() ? api::class_get_name(k) : ns + "." + api::class_get_name(k);
}

}  // namespace

const MethodInfo* find_method(Il2CppClass* klass, const char* name, std::initializer_list<const char*> params) {
    if (!klass) return nullptr;
    void* iter = nullptr;
    while (const MethodInfo* m = api::class_get_methods(klass, &iter)) {
        if (strcmp(api::method_get_name(m), name) != 0 || api::method_is_generic(m) ||
            api::method_get_param_count(m) != params.size()) {
            continue;
        }
        bool match = true;
        uint32_t i = 0;
        for (const char* want : params) {
            if (strcmp(api::type_get_name(api::method_get_param(m, i)), want) != 0) {
                match = false;
                break;
            }
            i++;
        }
        if (match) return m;
    }

    std::string want;
    for (const char* p : params) want += std::string(want.empty() ? "" : ", ") + p;
    H3LIB_LOGE("method %s::%s(%s) not found; overloads with that name:", class_name(klass).c_str(), name, want.c_str());
    int n = 0;
    iter = nullptr;
    while (const MethodInfo* m = api::class_get_methods(klass, &iter)) {
        if (strcmp(api::method_get_name(m), name) != 0) continue;
        H3LIB_LOGE("  %s(%s)%s", name, param_list(m).c_str(), api::method_is_generic(m) ? " [generic]" : "");
        n++;
    }
    if (n == 0) H3LIB_LOGE("  (none)");
    return nullptr;
}

std::string describe(const MethodInfo* m) {
    if (!m) return "(null method)";
    return class_name(api::method_get_class(m)) + "::" + api::method_get_name(m) + "(" + param_list(m) + ")";
}

Il2CppObject* type_of(Il2CppClass* klass) { return api::type_get_object(api::class_get_type(klass)); }

Il2CppString* str(const char* utf8) { return api::string_new(utf8); }

std::string to_std(Il2CppString* s) {
    if (!s) return {};
    int32_t len = api::string_length(s);
    const uint16_t* c = api::string_chars(s);
    std::string out;
    out.reserve(len);
    for (int32_t i = 0; i < len; i++) {
        uint32_t cp = c[i];
        if (cp >= 0xD800 && cp < 0xDC00 && i + 1 < len && c[i + 1] >= 0xDC00 && c[i + 1] < 0xE000) {
            cp = 0x10000 + ((cp - 0xD800) << 10) + (c[i + 1] - 0xDC00);
            i++;
        }
        if (cp < 0x80) {
            out += static_cast<char>(cp);
        } else if (cp < 0x800) {
            out += static_cast<char>(0xC0 | (cp >> 6));
            out += static_cast<char>(0x80 | (cp & 0x3F));
        } else if (cp < 0x10000) {
            out += static_cast<char>(0xE0 | (cp >> 12));
            out += static_cast<char>(0x80 | ((cp >> 6) & 0x3F));
            out += static_cast<char>(0x80 | (cp & 0x3F));
        } else {
            out += static_cast<char>(0xF0 | (cp >> 18));
            out += static_cast<char>(0x80 | ((cp >> 12) & 0x3F));
            out += static_cast<char>(0x80 | ((cp >> 6) & 0x3F));
            out += static_cast<char>(0x80 | (cp & 0x3F));
        }
    }
    return out;
}

FieldInfo* find_field_info(Il2CppClass* klass, const char* name) {
    if (!klass) return nullptr;
    FieldInfo* f = api::class_get_field_from_name(klass, name);
    if (!f) H3LIB_LOGE("field %s.%s not found", class_name(klass).c_str(), name);
    return f;
}

namespace detail {

void log_exception(const MethodInfo* m, Il2CppException* exc) {
    char msg[1024];
    api::format_exception(exc, msg, sizeof(msg));
    H3LIB_LOGE("%s threw: %s", api::method_get_name(m), msg);
}

bool check_argc(const MethodInfo* m, size_t argc) {
    if (!m) {
        H3LIB_LOGE("invoke: null method");
        return false;
    }
    uint32_t want = api::method_get_param_count(m);
    if (want == argc) return true;
    H3LIB_LOGE("invoke %s: given %zu arguments, it takes %u", describe(m).c_str(), argc, want);
    return false;
}

}  // namespace detail

}  // namespace h3lib::il2cpp
