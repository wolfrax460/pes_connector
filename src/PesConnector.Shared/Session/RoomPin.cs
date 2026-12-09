namespace PesConnector.Session;

/// <summary>Cleans a PIN the way people copy it: "016 544", "016-544" and pasted padding all work.</summary>
public static class RoomPin
{
    public const int Length = 6;

    /// <summary>Removes spaces, hyphens and invisible spaces, then requires exactly six ASCII digits.</summary>
    public static bool TryNormalize(string? text, out string pin)
    {
        pin = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var cleaned = new string(text.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '\u200B' or '\u00A0')).ToArray());
        if (cleaned.Length != Length || !cleaned.All(char.IsAsciiDigit)) return false;
        pin = cleaned;
        return true;
    }
}
