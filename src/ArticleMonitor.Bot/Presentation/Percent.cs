using System.Globalization;

namespace ArticleMonitor.Bot.Presentation;

internal static class Percent
{
    /// <summary>A share from 0 to 1 as a whole percentage, e.g. 0.71 as "71%".</summary>
    public static string Of(decimal share) =>
        (share * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>A whole percentage from 0 to 100 as the API's share, e.g. 60 as 0.60.</summary>
    public static decimal ToShare(int percent) => percent / 100m;

    /// <summary>The API's share as the whole percentage a command takes.</summary>
    public static int FromShare(decimal share) => (int)Math.Round(share * 100, MidpointRounding.AwayFromZero);
}
