namespace Nuqla.Domain.Common;

/// <summary>Text the database can hold: PostgreSQL refuses U+0000, and UTF-8 has no form for half of a
/// surrogate pair. The API refuses such input first; here no other caller can get past either.</summary>
public static class StoredText
{
    public static bool Fits(string? text)
    {
        for (var i = 0; i < text?.Length; i++)
        {
            if (text[i] == '\0' || char.IsLowSurrogate(text[i])) return false;
            if (char.IsHighSurrogate(text[i]) && (++i == text.Length || !char.IsLowSurrogate(text[i]))) return false;
        }
        return true;
    }
}
