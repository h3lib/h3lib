using System;
using System.Collections.Generic;

namespace H3Lib;

// The page VendoApp.AskText opens: a text and the keys to change it. An app makes one the first time it
// needs it. The Quest's own keyboard isn't used; this one can be shot at, and works in simulators.
sealed class VendoKeyboard
{
    static readonly string[] Letters = ["1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm"];
    static readonly string[] Symbols = ["1234567890", "!@#$%^&*()", "-_=+;:'\"?", ",.<>/|~"];

    readonly VendoApp _app;
    readonly VendoText _title, _shown;
    readonly List<(VendoButton Button, int Row, int Column)> _keys = [];
    readonly VendoButton _shiftKey, _symbolKey;
    string _text = "";
    int _maxLength;
    bool _shift, _symbols;
    Action<string>? _done;

    public VendoPage Page { get; }

    public VendoKeyboard(VendoApp app, VendoPage page)
    {
        _app = app;
        Page = page;
        VendoGroup top = page.Row();
        top.Button("Cancel", app.Back, 60);
        _title = top.Title("");
        _shown = page.Text("", 12);
        VendoGroup line = page.Row();
        AddKeys(line, 0);
        AddKeys(page.Row(), 1);
        AddKeys(page.Row(), 2);
        line = page.Row();
        _shiftKey = line.Button("Shift", () => { _shift = !_shift; Relabel(); }, 60);
        AddKeys(line, 3);
        line.Button("Delete", () => Change(_text.Length > 0 ? _text[..^1] : ""), 60);
        line = page.Row();
        _symbolKey = line.Button("#+=", () => { _symbols = !_symbols; _shift = false; Relabel(); }, 60);
        line.Button("Space", () => Type(' '), 220);
        line.Button("Clear", () => Change(""), 60);
        line.Button("<color=#7CFC7C>Done</color>", Done, 90);
    }

    public void Ask(string title, string text, Action<string> done, int maxLength)
    {
        _title.Text = VendoText.Plain(title);
        _done = done;
        _maxLength = maxLength;
        _shift = _symbols = false;
        Relabel();
        Change(text);
    }

    void AddKeys(VendoGroup line, int row)
    {
        for (int i = 0; i < Letters[row].Length; i++)
        {
            int column = i;
            _keys.Add((line.Button("", () => Type(Key(row, column)), 42), row, column));
        }
    }

    char Key(int row, int column)
    {
        char c = (_symbols ? Symbols : Letters)[row][column];
        return _shift ? char.ToUpperInvariant(c) : c;
    }

    void Type(char c)
    {
        if (_text.Length < _maxLength) Change(_text + c);
        if (!_shift || !char.IsLetter(c)) return;
        _shift = false;   // for one letter, like on a phone
        Relabel();
    }

    void Change(string text)
    {
        _text = text;
        _shown.Text = VendoText.Plain(text) + "<color=#FFC857>|</color>";
    }

    void Relabel()
    {
        foreach ((VendoButton button, int row, int column) in _keys) button.Label = VendoText.Plain(Key(row, column).ToString());
        _shiftKey.Label = _shift ? "<color=#FFC857>Shift</color>" : "Shift";
        _shiftKey.Enabled = !_symbols;
        _symbolKey.Label = _symbols ? "abc" : "#+=";
    }

    void Done()
    {
        // Finished: the vendo's Forward button comes back here, and must not show or save it again.
        (string text, Action<string>? done) = (_text, _done);
        _done = null;
        Change("");
        _app.Back();
        done?.Invoke(text);
    }
}
