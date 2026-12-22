// Method hooks by swapping MethodInfo->methodPointer.
//
// Works for anything the game calls through the MethodInfo: Unity messages (Start, Update, ...),
// runtime_invoke, and virtual calls if you hook before the class is first used (in load()): each class
// copies the pointers of its virtual methods then. H3Lib's C# Hook.Install updates those copies.
// It does NOT catch compiled C++ code calling the method directly.
//
// Chaining: each mod saves the pointer it found as its orig and calls it, so several mods can hook
// the same method in any load order (Sandbox Vendo and MODR both hook VendOS.Start). Never unhook:
// a mod loaded after you may have saved your hook as its orig.
#pragma once

#include "h3lib/il2cpp.hpp"

namespace h3lib {

namespace detail {
bool swap_method_pointer(const MethodInfo* m, void* replacement, void** orig);
}

// The hook and orig have the compiled il2cpp signature: (self, args..., const MethodInfo*) for
// instance methods, (args..., const MethodInfo*) for static ones. Example:
//
//   void (*orig_start)(void*, const MethodInfo*);
//   void my_start(void* self, const MethodInfo* m) { ...; orig_start(self, m); }
//   h3lib::hook(m_start, my_start, orig_start);
//
// virtualMethodPointer is swapped too when it equals methodPointer (non-virtual methods).
// Returns false (and logs) for a null method or one with no compiled code.
template <typename R, typename... A>
bool hook(const MethodInfo* m, R (*replacement)(A...), R (*&orig)(A...)) {
    // orig is written before the swap goes live, so the hook never sees it unset.
    return detail::swap_method_pointer(m, reinterpret_cast<void*>(replacement), reinterpret_cast<void**>(&orig));
}

}  // namespace h3lib
