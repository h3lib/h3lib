// Keeping managed objects alive between calls.
//
// A pointer to a managed object held only in native memory is invisible to the GC: the object can
// be collected and its memory reused while you still use it (MODR 0.1.3 found a TextAsset where its
// Texture2D had been). Hold such objects with a GC handle.
#pragma once

#include <utility>

#include "h3lib/il2cpp.hpp"

namespace h3lib {

// Owns a strong GC handle: the object stays alive until the GcHandle is reset or destroyed.
// Move-only. get() returns the object (null when empty).
class GcHandle {
public:
    GcHandle() = default;
    explicit GcHandle(void* obj, bool pinned = false) { reset(obj, pinned); }
    ~GcHandle() { reset(); }

    GcHandle(GcHandle&& o) noexcept : handle_(std::exchange(o.handle_, nullptr)) {}
    GcHandle& operator=(GcHandle&& o) noexcept {
        if (this != &o) {
            reset();
            handle_ = std::exchange(o.handle_, nullptr);
        }
        return *this;
    }
    GcHandle(const GcHandle&) = delete;
    GcHandle& operator=(const GcHandle&) = delete;

    void reset(void* obj = nullptr, bool pinned = false) {
        if (handle_) il2cpp::api::gchandle_free(handle_);
        handle_ = obj ? il2cpp::api::gchandle_new(static_cast<Il2CppObject*>(obj), pinned) : nullptr;
    }

    Il2CppObject* get() const { return handle_ ? il2cpp::api::gchandle_get_target(handle_) : nullptr; }
    template <typename T>
    T* as() const {
        return reinterpret_cast<T*>(get());
    }
    explicit operator bool() const { return handle_ != nullptr; }

private:
    void* handle_ = nullptr;
};

// Put one at the top of load(). The loader calls it on a thread the game's GC doesn't know; if a
// collection happens to start there, the game aborts. This introduces the thread until load() returns.
class GameThread {
public:
    GameThread() {
        if (il2cpp::init() && !il2cpp::api::thread_current()) attached_ = il2cpp::api::thread_attach(il2cpp::api::domain_get());
    }
    ~GameThread() {
        if (attached_) il2cpp::api::thread_detach(attached_);
    }
    GameThread(const GameThread&) = delete;
    GameThread& operator=(const GameThread&) = delete;

private:
    void* attached_ = nullptr;
};

// Takes a strong handle that is never freed, and returns obj. For objects handed to the game that
// must live as long as the game uses them (a few per vendo).
template <typename T>
T* keep_forever(T* obj) {
    if (obj) il2cpp::api::gchandle_new(reinterpret_cast<Il2CppObject*>(obj), false);
    return obj;
}

}  // namespace h3lib
