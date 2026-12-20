// Unity value types, laid out as in UnityEngine. Pass them by value to h3lib::il2cpp calls and fields.
#pragma once

#include <cstdint>

namespace h3lib {

struct Vector2 {
    float x, y;
};
struct Vector3 {
    float x, y, z;
};
struct Rect {
    float x, y, width, height;
};
struct Color {
    float r, g, b, a;
};
struct Color32 {
    uint8_t r, g, b, a;
};

}  // namespace h3lib
