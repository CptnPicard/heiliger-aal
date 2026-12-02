using UnityEngine;

// Art bible ("Heiliger Aal"): "Friendly 2.5D top-down diorama: chunky primitives
// with dark outlines, strong colors, team colors blue and red on banners, roofs,
// scarves and belts." Mood: warm late-morning sun from the south-west, cool
// blue bounce in the shadows, drifting cloud shadows over a meadow.
// Every color in the project comes from here.
public static class Palette
{
    // world
    public static readonly Color Meadow     = Hex("#5F8A4A");
    public static readonly Color MeadowDark = Hex("#4E7A40");
    public static readonly Color Lane       = Hex("#C9A66B");
    public static readonly Color LaneEdge   = Hex("#A8865A");
    public static readonly Color Foliage    = Hex("#2F6B3A");
    public static readonly Color Conifer    = Hex("#24553A");
    public static readonly Color Bark       = Hex("#6B4F36");
    public static readonly Color Flower1    = Hex("#E7D1E8");
    public static readonly Color Flower2    = Hex("#F7E7A6");
    public static readonly Color SkyCool    = Hex("#9DB8D9");
    public static readonly Color SunWarm    = Hex("#FFF0D6");

    // teams
    public static readonly Color Ally       = Hex("#3E7CC9");
    public static readonly Color AllyLight  = Hex("#E9E1CF");
    public static readonly Color Enemy      = Hex("#C8463D");
    public static readonly Color EnemyDark  = Hex("#7A2A2A");
    public static readonly Color StoneCool  = Hex("#8C929C"); // blue castle stone
    public static readonly Color StoneWarm  = Hex("#9C8E84"); // red castle stone

    // materials of things
    public static readonly Color Stone      = Hex("#7A7468");
    public static readonly Color Wood       = Hex("#9C7448");
    public static readonly Color Hay        = Hex("#D9B85C");
    public static readonly Color Snow       = Hex("#F7F5F0");
    public static readonly Color Pink       = Hex("#E8A0A8");
    public static readonly Color Skin       = Hex("#E6B98F");
    public static readonly Color Hair       = Hex("#5A4030");
    public static readonly Color Robe       = Hex("#8B6844");
    public static readonly Color Glass      = Hex("#6FA0DC");
    public static readonly Color Iron       = Hex("#3A3D44");
    public static readonly Color Blood      = Hex("#9E1B1B");

    // accents and UI
    public static readonly Color Shadow     = Hex("#2E3440");
    public static readonly Color Gold       = Hex("#F2B634");
    public static readonly Color TextLight  = Hex("#F4EEDF");

    public static Color TeamColor(Team t) => t == Team.Ally ? Ally : Enemy;
    public static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out var c);
        return c;
    }
}
