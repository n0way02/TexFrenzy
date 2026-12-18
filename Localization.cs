using System;

namespace TexFrenzy;

public static class L
{
    public static bool IsPt => string.Equals(Plugin.Config?.Language, "pt", StringComparison.OrdinalIgnoreCase);

    public static string T(string en, string pt) => IsPt ? pt : en;
}
