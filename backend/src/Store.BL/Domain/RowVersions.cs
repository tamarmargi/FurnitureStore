namespace Store.BL.Domain;

/// <summary>RowVersion עובר ב-API כ-Base64 (8 בתים ב-SQL Server).</summary>
public static class RowVersions
{
    /// <summary>הטקסט שנשלח ללקוח.</summary>
    public static string Encode(byte[] rowVersion) => Convert.ToBase64String(rowVersion);

    /// <summary>מפענח RowVersion שהגיע מהלקוח. null אם אינו Base64 תקין של 8 בתים.</summary>
    public static byte[]? Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var buffer = new byte[8];
        return Convert.TryFromBase64String(value, buffer, out var written) && written == buffer.Length ? buffer : null;
    }
}
