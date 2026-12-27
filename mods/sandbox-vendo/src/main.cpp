// Sandbox Vendo for H3VR2: adds a second vendo in the hub that runs in sandbox mode.
//
// How it works:
//   1. In load() we hook VendOS.Start (MethodInfo pointer swap). Unity calls MonoBehaviour.Start
//      through il2cpp's MethodInfo, so this catches every vendo starting up.
//   2. Just before a vendo starts, we clone its Vendo (Object.Instantiate) and move the copy to the side.
//      If Start shows it isn't the hub vendo, the copy is destroyed again.
//   3. When the copy's VendOS starts, we switch it from hub mode to sandbox mode.
//
// Everything is logged under the tag "SandboxVendo" so the first in-game runs tell us what happened.

#include "h3lib/h3lib.hpp"

#define MOD_ID "sandboxvendo"
#define MOD_VERSION "0.2.2"

H3LIB_MOD(MOD_ID, MOD_VERSION, "SandboxVendo")

using namespace h3lib;
using namespace h3lib::il2cpp;

// Where the copy goes, relative to the hub vendo: metres along its right / forward / up axes.
// Change these if the copy ends up inside a wall.
// 1.2 m made the two machines overlap; a vendo is about 2.5 m wide.
static const float kOffsetRight = 3.0f;
static const float kOffsetForward = 0.0f;
static const float kOffsetUp = 0.0f;

namespace {

// --- game methods we use -------------------------------------------------------------------

const MethodInfo* m_vendos_start;
const MethodInfo* m_get_in_hub_mode;
const MethodInfo* m_set_in_hub_mode;
const MethodInfo* m_get_in_sandbox_mode;
const MethodInfo* m_set_in_sandbox_mode;
const MethodInfo* m_destroy;
const MethodInfo* m_get_game_object;
const MethodInfo* m_get_vendo;
const MethodInfo* m_instantiate;
const MethodInfo* m_get_transform;
const MethodInfo* m_get_position;
const MethodInfo* m_set_position;
const MethodInfo* m_get_right;
const MethodInfo* m_get_forward;
const MethodInfo* m_get_up;
const MethodInfo* m_get_in_children;
Il2CppObject* t_fivr;  // System.Type of the FivR app
Field<void*> f_vendo_vendos;  // Vendo._vendOS

// All calls here go straight through methodPointer, as before h3lib.
bool get_bool(const MethodInfo* m, void* self) { return direct<bool>(m, self); }
void set_bool(const MethodInfo* m, void* self, bool v) { direct<void>(m, self, v); }
void* get_obj(const MethodInfo* m, void* self) { return direct<void*>(m, self); }
Vector3 get_vec(const MethodInfo* m, void* self) { return direct<Vector3>(m, self); }

// --- state ---------------------------------------------------------------------------------

void (*orig_vendos_start)(void*, const MethodInfo*);
void* g_clone_vendos;      // VendOS of the copy we kept as the sandbox vendo
void* g_source_vendos;     // the hub VendOS we copied (cleared again when a new hub loads)

// Every VendOS copy we made, recorded BEFORE the original's Start runs. If that Start throws, our
// code after it never runs; 0.1.2 then didn't know the copy was ours, so the copy's own Start
// copied it again, and again (a row of vendos). A copy is never copied.
void* g_copies[64];
int g_copy_count;

void remember_copy(void* vendos) {
    g_copies[g_copy_count % 64] = vendos;
    g_copy_count++;
}

bool is_copy(void* vendos) {
    for (int i = 0; i < 64 && i < g_copy_count; i++)
        if (g_copies[i] == vendos) return true;
    return false;
}

void set_sandbox_flags(void* vendos) {
    set_bool(m_set_in_hub_mode, vendos, false);
    set_bool(m_set_in_sandbox_mode, vendos, true);
}

// The copy's Start sets the mode from the scene (hub), so switch to sandbox after it.
// Sandbox mode is what makes spawning free.
void start_copy(void* vendos, const MethodInfo* method) {
    orig_vendos_start(vendos, method);
    set_sandbox_flags(vendos);
    LOGI("copy started, switched to sandbox (hub=%d sandbox=%d)", get_bool(m_get_in_hub_mode, vendos),
         get_bool(m_get_in_sandbox_mode, vendos));
}

void destroy_copy(void* copy) {
    void* go = get_obj(m_get_game_object, copy);
    direct_static<void>(m_destroy, go);
}

// Copies a vendo BEFORE its Start runs. Start fills the home screen with app buttons; copying
// after that gave the copy the original's buttons (broken: NullReferenceException in
// AppLauncher) plus its own set, so every app showed twice.
// Returns the copy's Vendo component, or null.
void* clone_vendo(void* vendos, void** copy_vendos_out) {
    *copy_vendos_out = nullptr;
    void* vendo = get_obj(m_get_vendo, vendos);
    if (!vendo) {
        LOGE("VendOS has no Vendo before Start, nothing to copy");
        return nullptr;
    }

    // The settings panel in a new save's first room is also a Vendo with a VendOS in hub mode, but has no FivR app.
    if (!call<void*>(m_get_in_children, vendo, t_fivr, true)) {
        LOGI("no FivR app, so not a real vendo; not copying it");
        return nullptr;
    }

    void* copy = direct_static<void*>(m_instantiate, vendo);
    if (!copy) {
        LOGE("Instantiate returned null");
        return nullptr;
    }

    void* src_t = get_obj(m_get_transform, vendo);
    void* dst_t = get_obj(m_get_transform, copy);
    Vector3 p = get_vec(m_get_position, src_t);
    Vector3 r = get_vec(m_get_right, src_t);
    Vector3 f = get_vec(m_get_forward, src_t);
    Vector3 u = get_vec(m_get_up, src_t);
    Vector3 q = {p.x + r.x * kOffsetRight + f.x * kOffsetForward + u.x * kOffsetUp,
                 p.y + r.y * kOffsetRight + f.y * kOffsetForward + u.y * kOffsetUp,
                 p.z + r.z * kOffsetRight + f.z * kOffsetForward + u.z * kOffsetUp};
    direct<void>(m_set_position, dst_t, q);

    void* copy_vendos = f_vendo_vendos.get(copy);
    if (!copy_vendos || copy_vendos == vendos) {
        // The VendOS isn't inside the Vendo's object tree, so the copy still points at the original.
        LOGE("copy shares the original VendOS; removing it");
        destroy_copy(copy);
        return nullptr;
    }
    LOGI("copied vendo: (%.2f, %.2f, %.2f) -> (%.2f, %.2f, %.2f)", p.x, p.y, p.z, q.x, q.y, q.z);
    *copy_vendos_out = copy_vendos;
    return copy;
}

void hook_vendos_start(void* self, const MethodInfo* method) {
    if (is_copy(self)) {
        if (self == g_clone_vendos) {
            start_copy(self, method);
        } else {
            // A copy whose original's Start failed: leave it as a normal vendo, don't copy it.
            LOGE("copy %p starting without a finished original; not copying it", self);
            orig_vendos_start(self, method);
        }
        return;
    }

    // We only know a vendo is the hub's after its Start has run, but the copy has to be made
    // before. So copy every vendo, then delete the copy unless this turns out to be the hub.
    void* copy_vendos = nullptr;
    void* copy = self != g_source_vendos ? clone_vendo(self, &copy_vendos) : nullptr;
    if (copy) remember_copy(copy_vendos);

    orig_vendos_start(self, method);

    bool hub = get_bool(m_get_in_hub_mode, self);
    LOGI("VendOS.Start %p hub=%d sandbox=%d", self, hub, get_bool(m_get_in_sandbox_mode, self));

    if (!copy) return;
    if (hub) {
        g_source_vendos = self;
        g_clone_vendos = copy_vendos;
        LOGI("kept the copy as the sandbox vendo");
    } else {
        destroy_copy(copy);
    }
}

bool install() {
    if (!il2cpp::init()) return false;

    Il2CppClass* vendos = find_class("Footlong.VendOS", "VendOS");
    Il2CppClass* vendo = find_class("Footlong", "Vendo");
    Il2CppClass* object = find_class("UnityEngine", "Object");
    Il2CppClass* component = find_class("UnityEngine", "Component");
    Il2CppClass* transform = find_class("UnityEngine", "Transform");
    Il2CppClass* fivr = find_class("Footlong.VendOS.FivR", "FivR");
    if (!vendos || !vendo || !object || !component || !transform || !fivr) return false;
    t_fivr = type_of(fivr);

    m_vendos_start = find_method(vendos, "Start", {});
    m_get_in_hub_mode = find_method(vendos, "get_InHubMode", {});
    m_set_in_hub_mode = find_method(vendos, "set_InHubMode", {"System.Boolean"});
    m_get_in_sandbox_mode = find_method(vendos, "get_InSandboxMode", {});
    m_set_in_sandbox_mode = find_method(vendos, "set_InSandboxMode", {"System.Boolean"});
    m_get_vendo = find_method(vendos, "get_Vendo", {});
    m_instantiate = find_method(object, "Instantiate", {"UnityEngine.Object"});  // not the generic Instantiate<T>(T)
    m_get_transform = find_method(component, "get_transform", {});
    m_get_game_object = find_method(component, "get_gameObject", {});
    m_destroy = find_method(object, "Destroy", {"UnityEngine.Object"});
    m_get_position = find_method(transform, "get_position", {});
    m_set_position = find_method(transform, "set_position", {"UnityEngine.Vector3"});
    m_get_right = find_method(transform, "get_right", {});
    m_get_forward = find_method(transform, "get_forward", {});
    m_get_up = find_method(transform, "get_up", {});
    m_get_in_children = find_method(component, "GetComponentInChildren", {"System.Type", "System.Boolean"});
    f_vendo_vendos = find_field<void*>(vendo, "_vendOS");

    if (!m_vendos_start || !m_get_in_hub_mode || !m_set_in_hub_mode || !m_get_in_sandbox_mode ||
        !m_set_in_sandbox_mode || !m_destroy || !m_get_game_object || !m_get_vendo || !m_instantiate || !m_get_transform ||
        !m_get_position || !m_set_position || !m_get_right || !m_get_forward || !m_get_up || !m_get_in_children || !t_fivr || !f_vendo_vendos) {
        return false;
    }

    // Chains with other mods hooking VendOS.Start (MODR): each calls the pointer it found.
    return hook(m_vendos_start, hook_vendos_start, orig_vendos_start);
}

}  // namespace

H3LIB_EXPORT void load() {
    h3lib::GameThread known;
    if (install()) {
        LOGI("hooked VendOS.Start");
    } else {
        LOGE("setup failed, mod inactive");
    }
}

H3LIB_EXPORT void late_load() {}
