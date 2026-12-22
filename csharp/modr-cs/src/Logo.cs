using System;
using H3Lib.Unity;

namespace ModrCs;

// White "MODR" in 5x7 block letters on transparent, drawn straight into pixels.
static class Logo
{
    public const int Width = 512, Height = 128;
    const int Scale = 12, Gap = 2;

    static readonly string[][] Letters =
    [
        ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],  // M
        ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],  // O
        ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],  // D
        ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],  // R
    ];

    public static Color32[] Draw()
    {
        var px = new Color32[Width * Height];
        int left = (Width - (4 * 5 + 3 * Gap) * Scale) / 2, bottom = (Height - 7 * Scale) / 2;
        for (int ch = 0; ch < Letters.Length; ch++)
            for (int row = 0; row < 7; row++)
                for (int col = 0; col < 5; col++)
                {
                    if (Letters[ch][row][col] != '1') continue;
                    int x = left + (ch * (5 + Gap) + col) * Scale;
                    int y = bottom + (6 - row) * Scale;  // Unity textures start at the bottom row
                    for (int line = y; line < y + Scale; line++)
                        px.AsSpan(line * Width + x, Scale).Fill(new Color32(255, 255, 255));
                }
        return px;
    }
}
