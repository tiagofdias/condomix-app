using System.Globalization;

namespace Condomix.Domain;

/// <summary>
/// Text for the person who made the request. The app sets the language once for each request. Records and legal notices
/// are always written in Portuguese, and the web app shows its own descriptions of them in English.
/// </summary>
public static class Language
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-PT"), InEnglish = CultureInfo.GetCultureInfo("en-GB");

    public static bool English => CultureInfo.CurrentUICulture.Name == InEnglish.Name;
    public static string Say(string portuguese, string english) => English ? english : portuguese;
    /// <summary>Takes "en" or a browser's list of languages. The first one counts.</summary>
    public static void Set(string? wanted) => CultureInfo.CurrentUICulture = wanted?.TrimStart().StartsWith("en", StringComparison.OrdinalIgnoreCase) == true ? InEnglish : Portuguese;
}
