using System.Globalization;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Presentation.Wording;

/// <summary>Time and wording helpers shared by the flyout, the tug window and the tray.</summary>
internal static class MeetingText
{
    /// <summary>"3 hours 40 minutes", for a screen reader; whole minutes, "less than a minute" below one.</summary>
    public static string SpokenDuration(TimeSpan span, ILocalizer text, CultureInfo culture)
    {
        var minutes = Math.Max(0, (long)span.TotalMinutes);
        var parts = new List<string>(2);
        if (minutes / 60 > 0)
        {
            parts.Add(Plural("Tug_Spoken_Hour", minutes / 60, text, culture));
        }

        if (minutes % 60 > 0)
        {
            parts.Add(Plural("Tug_Spoken_Minute", minutes % 60, text, culture));
        }

        return parts.Count == 0 ? text.GetString("Tug_Spoken_LessThanAMinute") : string.Join(' ', parts);
    }

    /// <summary>"4 minutes 5 seconds" for a countdown (seconds are rounded up by the caller).</summary>
    public static string SpokenClock(long totalSeconds, ILocalizer text, CultureInfo culture)
    {
        var parts = new List<string>(3);
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds % 3600 / 60;
        var seconds = totalSeconds % 60;
        if (hours > 0)
        {
            parts.Add(Plural("Tug_Spoken_Hour", hours, text, culture));
        }

        if (minutes > 0)
        {
            parts.Add(Plural("Tug_Spoken_Minute", minutes, text, culture));
        }

        if (seconds > 0)
        {
            parts.Add(Plural("Tug_Spoken_Second", seconds, text, culture));
        }

        return string.Join(' ', parts);
    }

    /// <summary>"1 hour" / "2 hours", using the suffixed resource keys.</summary>
    public static string Plural(string keyPrefix, long count, ILocalizer text, CultureInfo culture) =>
        count == 1 ? text.GetString(keyPrefix + "_One") : string.Format(culture, text.GetString(keyPrefix + "_Other"), count);

    /// <summary>"7:15 PM": the short local time with a plain space so the text is stable across Windows and ICU versions.</summary>
    public static string Clock(DateTimeOffset instant, TimeZoneInfo zone, CultureInfo culture) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString("t", culture).Replace(' ', ' ').Replace(' ', ' ');

    /// <summary>"7:15 – 8:00 PM": the AM/PM marker is written once when both ends share it.</summary>
    public static string Range(string key, DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone, ILocalizer text, CultureInfo culture)
    {
        var (a, b) = RangeEnds(start, end, zone, culture);
        return string.Format(culture, text.GetString(key), a, b);
    }

    /// <summary>The two clock times with a shared AM/PM marker written only once, on the end.</summary>
    private static (string Start, string End) RangeEnds(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone, CultureInfo culture)
    {
        var a = Clock(start, zone, culture);
        var b = Clock(end, zone, culture);
        foreach (var marker in new[] { culture.DateTimeFormat.AMDesignator, culture.DateTimeFormat.PMDesignator })
        {
            if (marker.Length > 0 && a.EndsWith(" " + marker, StringComparison.Ordinal) && b.EndsWith(" " + marker, StringComparison.Ordinal))
            {
                return (a[..^(marker.Length + 1)], b);
            }
        }

        return (a, b);
    }
}
