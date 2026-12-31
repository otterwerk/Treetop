using System.Globalization;

namespace Treetop.Core;

public enum Language { System, English, German }

/// <summary>The app speaks English and German. Both texts stand together where they are used.</summary>
public static class Texts
{
    public static bool German { get; private set; }

    public static void Use(Language language) =>
        German = language == Language.German || (language == Language.System && CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "de");

    public static string T(string english, string german) => German ? german : english;
}
