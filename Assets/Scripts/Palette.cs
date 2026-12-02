using UnityEngine;

// Art bible: "Flat-shaded tabletop fantasy diorama: chunky tilted primitives,
// clear team colors (blue = you, red = bots)." Mood: warm late-morning sun from
// the south-west, cool blue sky bounce in the shadows.
// Every color in the project comes from here.
public static class Palette
{
    public static readonly Color Meadow     = Hex("#5F8A4A");
    public static readonly Color MeadowDark = Hex("#4E7A40");
    public static readonly Color Lane       = Hex("#C9A66B");
    public static readonly Color LaneEdge   = Hex("#A8865A");
    public static readonly Color Ally       = Hex("#3E7CC9");
    public static readonly Color AllyLight  = Hex("#E9E1CF");
    public static readonly Color Enemy      = Hex("#C8463D");
    public static readonly Color EnemyDark  = Hex("#7A2A2A");
    public static readonly Color Stone      = Hex("#7A7468");
    public static readonly Color Foliage    = Hex("#2F6B3A");
    public static readonly Color Bark       = Hex("#6B4F36");
    public static readonly Color Shadow     = Hex("#2E3440");
    public static readonly Color Gold       = Hex("#F2B634");
    public static readonly Color SkyCool    = Hex("#9DB8D9");
    public static readonly Color SunWarm    = Hex("#FFF0D6");
    public static readonly Color TextLight  = Hex("#F4EEDF");

    public static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out var c);
        return c;
    }
}
