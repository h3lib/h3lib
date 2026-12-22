// il2cpp access: exports, class/method/field lookup, typed fields and typed calls.
#pragma once

#include <cstddef>
#include <cstdint>
#include <initializer_list>
#include <optional>
#include <string>
#include <type_traits>

struct Il2CppDomain;
struct Il2CppAssembly;
struct Il2CppImage;
struct Il2CppClass;
struct Il2CppType;
struct Il2CppObject;
struct Il2CppString;
struct Il2CppArray;
struct Il2CppException;
struct FieldInfo;

// Only the first two fields of il2cpp's MethodInfo are used; never take its size.
struct MethodInfo {
    void* methodPointer;
    void* virtualMethodPointer;
};

namespace h3lib::il2cpp {

// --- exports (resolved by init) -------------------------------------------------------------

namespace api {
extern Il2CppDomain* (*domain_get)();
extern void* (*thread_current)();
extern void* (*thread_attach)(Il2CppDomain*);
extern void (*thread_detach)(void*);
extern const Il2CppAssembly** (*domain_get_assemblies)(const Il2CppDomain*, size_t*);
extern const Il2CppImage* (*assembly_get_image)(const Il2CppAssembly*);
extern Il2CppClass* (*class_from_name)(const Il2CppImage*, const char*, const char*);
extern const MethodInfo* (*class_get_methods)(Il2CppClass*, void**);
extern const char* (*class_get_name)(Il2CppClass*);
extern const char* (*class_get_namespace)(Il2CppClass*);
extern const Il2CppType* (*class_get_type)(Il2CppClass*);
extern FieldInfo* (*class_get_field_from_name)(Il2CppClass*, const char*);
extern const char* (*method_get_name)(const MethodInfo*);
extern uint32_t (*method_get_param_count)(const MethodInfo*);
extern const Il2CppType* (*method_get_param)(const MethodInfo*, uint32_t);
extern bool (*method_is_generic)(const MethodInfo*);
extern Il2CppClass* (*method_get_class)(const MethodInfo*);
extern char* (*type_get_name)(const Il2CppType*);
extern Il2CppObject* (*type_get_object)(const Il2CppType*);
extern Il2CppObject* (*object_new)(Il2CppClass*);
extern Il2CppClass* (*object_get_class)(Il2CppObject*);
extern void* (*object_unbox)(Il2CppObject*);
extern Il2CppObject* (*runtime_invoke)(const MethodInfo*, void*, void**, Il2CppException**);
extern void (*format_exception)(const Il2CppException*, char*, int);
extern Il2CppString* (*string_new)(const char*);
extern int32_t (*string_length)(Il2CppString*);
extern const uint16_t* (*string_chars)(Il2CppString*);
extern Il2CppArray* (*array_new)(Il2CppClass*, uintptr_t);
extern size_t (*field_get_offset)(FieldInfo*);
extern void (*field_get_value)(Il2CppObject*, FieldInfo*, void*);
extern void (*field_set_value)(Il2CppObject*, FieldInfo*, void*);
// Unity 6: a handle is a pointer (Il2CppGCHandle), not the 32-bit number older versions had.
extern void* (*gchandle_new)(Il2CppObject*, bool);
extern void (*gchandle_free)(void*);
extern Il2CppObject* (*gchandle_get_target)(void*);
}  // namespace api

// Resolves every export above with dlsym from the already-loaded libil2cpp.so. Logs each missing
// one. Call it from load(); everything else in h3lib needs it. Safe to call more than once.
bool init();

// --- lookup -------------------------------------------------------------------------------------

// Searches every assembly. Logs and returns null if there is no such class.
Il2CppClass* find_class(const char* ns, const char* name);

// Finds the non-generic method `name` declared on `klass` (not its parents) whose parameter types
// are exactly `params`, as il2cpp names them: "System.Int32", "System.Boolean", "System.String",
// "UnityEngine.Vector3", "UnityEngine.Color32[]", "TMPro.TextAlignmentOptions". Use {} for no
// parameters. On failure logs every overload with that name (generic ones marked) and returns null.
const MethodInfo* find_method(Il2CppClass* klass, const char* name, std::initializer_list<const char*> params);

// "Namespace.Class::Method(A, B)" for log lines.
std::string describe(const MethodInfo* m);

// System.Type object for a class (for GetComponent(Type) and friends).
Il2CppObject* type_of(Il2CppClass* klass);

// --- strings and arrays -------------------------------------------------------------------------

Il2CppString* str(const char* utf8);
std::string to_std(Il2CppString* s);  // UTF-8; "" for null

// Element data of a managed array (after the 32-byte array header on arm64).
template <typename T>
T* array_data(Il2CppArray* a) {
    return reinterpret_cast<T*>(reinterpret_cast<char*>(a) + 32);
}

// --- argument and value passing -----------------------------------------------------------------
//
// il2cpp passes values two ways, both in il2cpp_field_set_value and il2cpp_runtime_invoke args:
//   reference type (object, string, array): the object pointer itself
//   value type (int, bool, float, Vector3, Color, enums): a pointer to the value
// Getting this wrong for a reference type stores a stack address in the game (MODR 0.1.1-0.1.8).
// h3lib decides from the C++ type: any pointer type is a reference, anything else is a value.
// So write Field<Il2CppObject*> / Field<Color> and pass the value itself, never its address.
// A value-type field that holds a raw pointer (System.IntPtr) needs the IntPtr wrapper below.

struct IntPtr {
    void* value;
};

namespace detail {

template <typename T>
constexpr bool is_ref = std::is_pointer_v<T>;

template <typename T>
void check_type() {
    static_assert(!std::is_pointer_v<std::remove_pointer_t<T>>,
                  "pointer to pointer: pass a reference-type value as the object pointer itself, not its address");
    static_assert(std::is_trivially_copyable_v<T>, "il2cpp values must be trivially copyable");
}

// What goes into an il2cpp argument slot for `v`. v must outlive the call.
template <typename T>
void* slot(T& v) {
    check_type<T>();
    if constexpr (is_ref<T>)
        return const_cast<void*>(reinterpret_cast<const void*>(v));
    else
        return &v;
}

void log_exception(const MethodInfo* m, Il2CppException* exc);
bool check_argc(const MethodInfo* m, size_t argc);

}  // namespace detail

// --- fields -------------------------------------------------------------------------------------

template <typename T>
class Field {
public:
    Field() = default;
    explicit Field(FieldInfo* info) : info_(info) { detail::check_type<T>(); }

    explicit operator bool() const { return info_ != nullptr; }
    FieldInfo* info() const { return info_; }
    size_t offset() const { return api::field_get_offset(info_); }

    T get(void* obj) const {
        T out{};
        api::field_get_value(static_cast<Il2CppObject*>(obj), info_, &out);
        return out;
    }

    void set(void* obj, T value) const {
        api::field_set_value(static_cast<Il2CppObject*>(obj), info_, detail::slot(value));
    }

private:
    FieldInfo* info_ = nullptr;
};

FieldInfo* find_field_info(Il2CppClass* klass, const char* name);  // logs if missing

// Instance field `name` of `klass`, typed. Check with `if (!f)`.
template <typename T>
Field<T> find_field(Il2CppClass* klass, const char* name) {
    return Field<T>(find_field_info(klass, name));
}

// --- calls through il2cpp_runtime_invoke --------------------------------------------------------
//
// invoke<R>(method, self, args...) calls through il2cpp_runtime_invoke. self is null for static
// methods. Arguments follow the rule above, so pass exactly the C++ type the method takes:
// 6.0f not 6 for a float, an int for an enum. A C# exception is logged with
// il2cpp_format_exception and gives nullopt (false for void). Return values are unboxed.

template <typename R>
using InvokeResult = std::conditional_t<std::is_void_v<R>, bool, std::optional<R>>;

template <typename R = void, typename... A>
InvokeResult<R> invoke(const MethodInfo* m, void* self, A... args) {
    if (!detail::check_argc(m, sizeof...(A))) {
        if constexpr (std::is_void_v<R>) return false;
        else return std::nullopt;
    }
    void* argv[sizeof...(A) + 1] = {detail::slot(args)..., nullptr};
    Il2CppException* exc = nullptr;
    Il2CppObject* r = api::runtime_invoke(m, self, sizeof...(A) ? argv : nullptr, &exc);
    if (exc) {
        detail::log_exception(m, exc);
        if constexpr (std::is_void_v<R>) return false;
        else return std::nullopt;
    }
    if constexpr (std::is_void_v<R>) {
        return true;
    } else if constexpr (std::is_pointer_v<R>) {
        return reinterpret_cast<R>(r);
    } else {
        detail::check_type<R>();
        if (!r) return std::nullopt;
        return *static_cast<R*>(api::object_unbox(r));
    }
}

// invoke, with a default value (null / 0) in place of a failed call.
template <typename R = void, typename... A>
R call(const MethodInfo* m, void* self, A... args) {
    if constexpr (std::is_void_v<R>) {
        invoke<void>(m, self, args...);
    } else {
        return invoke<R>(m, self, args...).value_or(R{});
    }
}

// --- direct calls (fast path) -------------------------------------------------------------------
//
// Calls the compiled method straight through methodPointer: no boxing, no exception catching
// (a C# exception unwinds through your code). Value types are passed by value here, as compiled
// il2cpp code takes them. The argument types must match the method exactly.

template <typename R = void, typename... A>
R direct(const MethodInfo* m, void* self, A... args) {
    using Fn = R (*)(void*, A..., const MethodInfo*);
    return reinterpret_cast<Fn>(m->methodPointer)(self, args..., m);
}

template <typename R = void, typename... A>
R direct_static(const MethodInfo* m, A... args) {
    using Fn = R (*)(A..., const MethodInfo*);
    return reinterpret_cast<Fn>(m->methodPointer)(args..., m);
}

}  // namespace h3lib::il2cpp
