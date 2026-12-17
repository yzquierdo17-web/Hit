namespace Hilt.Core.Engine;

public enum MenuNav { Up, Down, Left, Right }

/// <summary>
/// In-game quick menu: hold Home (the Overlay action), use the D-pad to pick a row and
/// left/right to change it, release Home to close. Games receive a neutral pad while it's open.
/// </summary>
public sealed class QuickMenu
{
    public sealed record Item(string Name, Func<string> Value, Action<int> Change);

    public List<Item> Items { get; } = new();
    public int Index { get; private set; }
    public bool Open { get; set; }

    public void Navigate(MenuNav n)
    {
        if (Items.Count == 0) return;
        switch (n)
        {
            case MenuNav.Up: Index = (Index - 1 + Items.Count) % Items.Count; break;
            case MenuNav.Down: Index = (Index + 1) % Items.Count; break;
            case MenuNav.Left: Items[Index].Change(-1); break;
            case MenuNav.Right: Items[Index].Change(+1); break;
        }
    }

    public string Render()
    {
        var lines = Items.Select((it, i) => $"{(i == Index ? "▶" : "  ")} {it.Name}: {it.Value()}");
        return "Quick menu  (D-pad, release Home to close)\n" + string.Join("\n", lines);
    }
}
