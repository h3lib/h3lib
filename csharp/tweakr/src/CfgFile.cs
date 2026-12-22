using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Tweakr;

public enum Kind { Switch, Choice, Range, Number, Text }

// One key=value line. The kind of control is worked out from the value and the comment after it:
// "1 = yes, 0 = no" lists the options, "(0–300)" is a range.
public sealed partial record Setting(string Key, string Value, string Comment)
{
    static readonly string[][] Words = [["0", "1"], ["off", "on"], ["false", "true"], ["no", "yes"]];

    public Kind Kind { get; private init; }
    public int Min { get; private init; }
    public int Max { get; private init; }
    public bool ZeroOr { get; private init; }            // 0 has its own meaning, below Min
    public IReadOnlyList<string> Options { get; private init; } = [];

    // any_round -> Any round
    public string Label => Key.Length == 0 ? "" : char.ToUpperInvariant(Key[0]) + Key[1..].Replace('_', ' ');

    public static Setting Of(string key, string value, string comment)
    {
        var s = new Setting(key, value, comment);
        int[] options = [.. OptionPattern().Matches(comment).Select(m => int.Parse(m.Groups[1].Value)).Distinct().Order()];
        Match range = RangePattern().Match(comment);
        bool whole = int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number);

        if (whole && range.Success && int.Parse(range.Groups[1].Value) is var min && int.Parse(range.Groups[2].Value) is var max
            && min < max && (number == 0 || (number >= min && number <= max)))
            return s with { Kind = Kind.Range, Min = min, Max = max, ZeroOr = min > 0 && (number == 0 || options.Contains(0)) };
        if (whole && options.Length is >= 3 and <= 5 && options.Contains(number))
            return s with { Kind = Kind.Choice, Options = [.. options.Select(o => o.ToString(CultureInfo.InvariantCulture))] };
        if (Words.Any(w => w.Contains(value, StringComparer.OrdinalIgnoreCase))) return s with { Kind = Kind.Switch };
        if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _))
            return s with { Kind = Kind.Number };
        return s with { Kind = Kind.Text };
    }

    // --- switch ---

    public bool On => Words.Any(w => w[1].Equals(Value, StringComparison.OrdinalIgnoreCase));

    // The other word of the same pair: a mod that reads "on" may not understand "1".
    public string Flipped
    {
        get
        {
            string[] pair = Words.First(w => w.Contains(Value, StringComparer.OrdinalIgnoreCase));
            return On ? pair[0] : pair[1];
        }
    }

    // --- range ---

    // The nearest value that is allowed and round: 5 at a time from 100 up, 10 at a time from 1000 up.
    public int Snap(float v)
    {
        if (ZeroOr && v < Min / 2f) return 0;
        int step = Max >= 1000 ? 10 : Max >= 100 ? 5 : 1;
        return Math.Clamp((int)MathF.Round(v / step) * step, Min, Max);
    }

    // --- number ---

    // A step that suits its size: 7 -> 1, 20 -> 1, 150 -> 10, 0.5 -> 0.1. Never drops below zero from above.
    public string Stepped(int direction)
    {
        decimal v = decimal.Parse(Value, CultureInfo.InvariantCulture);
        decimal step = Value.Contains('.') ? 0.1m : 1;
        while (Math.Abs(v) >= step * 100) step *= 10;
        decimal next = v + direction * step;
        if (v >= 0 && next < 0) next = 0;
        return next.ToString(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"(?<![\w.,–-])(\d{1,6}) = ")]
    private static partial Regex OptionPattern();

    [GeneratedRegex(@"\((\d{1,6})\s?[–-]\s?(\d{1,6})\)")]
    private static partial Regex RangePattern();
}

// A mod's settings file. It is read again before every change, since the mod may write it too, and
// only the value is replaced: comments, spacing and line ends stay as they were.
public sealed partial class CfgFile(string path)
{
    static readonly UTF8Encoding Utf8 = new(false);

    public string Name => Path.GetFileNameWithoutExtension(path);

    public List<Setting> Read()
    {
        var settings = new List<Setting>();
        foreach (string line in Lines())
            if (LinePattern().Match(line) is { Success: true } m)
                settings.Add(Setting.Of(m.Groups["key"].Value, m.Groups["value"].Value, m.Groups["comment"].Value.TrimStart(' ', '\t', '#').TrimEnd()));
        return settings;
    }

    public void Set(string key, string value)
    {
        string[] lines = Lines();
        // The last line wins when a key is there twice.
        int at = Array.FindLastIndex(lines, l => LinePattern().Match(l) is { Success: true } m && m.Groups["key"].Value == key);
        if (at < 0) throw new InvalidDataException($"{path} no longer has {key}");
        Group old = LinePattern().Match(lines[at]).Groups["value"];
        lines[at] = lines[at][..old.Index] + value + lines[at][(old.Index + old.Length)..];
        // Written beside it first, so that a crash can't leave half a file.
        File.WriteAllBytes(path + ".new", Utf8.GetBytes(string.Join('\n', lines)));
        File.Move(path + ".new", path, true);
    }

    string[] Lines() => Utf8.GetString(File.ReadAllBytes(path)).Split('\n');

    // key = value   # comment
    [GeneratedRegex(@"^[\s\uFEFF]*(?<key>[^\s#;=][^=]*?)\s*=[ \t]*(?<value>.*?)(?<comment>[ \t]+#.*)?\s*$")]
    private static partial Regex LinePattern();
}
