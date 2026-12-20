#include "h3lib/hook.hpp"

#include "h3lib/log.hpp"

namespace h3lib::detail {

bool swap_method_pointer(const MethodInfo* m, void* replacement, void** orig) {
    if (!m) {
        H3LIB_LOGE("hook: null method");
        return false;
    }
    auto* mi = const_cast<MethodInfo*>(m);
    void* prev = mi->methodPointer;
    if (!prev) {
        H3LIB_LOGE("hook %s: method has no compiled code", il2cpp::describe(m).c_str());
        return false;
    }
    *orig = prev;
    if (mi->virtualMethodPointer == prev) mi->virtualMethodPointer = replacement;
    mi->methodPointer = replacement;
    return true;
}

}  // namespace h3lib::detail
