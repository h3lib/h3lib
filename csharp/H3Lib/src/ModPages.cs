using System;
using System.Collections.Generic;

namespace H3Lib;

// A page of your mod for the player to read, on the board right of the stairs in the hub. For what your mod does, its
// buttons, or how things stand:
//
//   ModPages.Add("TUNR", "Hold a gun and open TUNR on the vendo.");
//   ModPages.Add("Kills", () => $"Sosigs killed: <b>{kills}</b>");      // asked again while somebody is near
//   ModPage page = ModPages.Add("News", "...");   page.Text = "...";   page.Picture = path;   page.Remove();
//
// Text can have TextMeshPro's tags, such as <b> and <color=#ff8800>; put text from a file or a player through
// VendoText.Plain. Long text is made smaller to fit. For things to press, make a VendoApp.
//
// From anywhere, OnLoad included. Only mods that share H3Lib (the mod h3lib.qmod) have the board; in one with the library
// compiled into it this does nothing. New in 0.14, so it may still change.
public static class ModPages
{
    static readonly object adding = new();
    static volatile ModPage[] pages = [];
    static volatile int changes;

    internal static ModPage[] All => pages;
    internal static int Changes => changes;   // another number: something is different

    public static ModPage Add(string title, string text) => Add(new ModPage(title) { Text = text });
    public static ModPage Add(string title, Func<string> text) => Add(new ModPage(title) { Live = text });

    static ModPage Add(ModPage page)
    {
        lock (adding) pages = [.. pages, page];
        Changed();
        return page;
    }

    internal static void Remove(ModPage page)
    {
        lock (adding) pages = GameLoop.Without(pages, page);
        Changed();
    }

#pragma warning disable CS0420   // Interlocked is what a volatile field is for
    internal static void Changed() => System.Threading.Interlocked.Increment(ref changes);
#pragma warning restore CS0420
}

public sealed class ModPage
{
    string title, text = "";
    string? picture;

    internal Func<string>? Live;

    internal ModPage(string title) => this.title = title;

    public string Title { get => title; set { title = value; ModPages.Changed(); } }

    // Setting it also ends a text that is asked for again and again.
    public string Text { get => text; set { text = value; Live = null; ModPages.Changed(); } }

    // A PNG or JPG file, which fills the page instead of the text.
    public string? Picture { get => picture; set { picture = value; ModPages.Changed(); } }

    public void Remove() => ModPages.Remove(this);
}
