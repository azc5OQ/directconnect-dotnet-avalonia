using System.Globalization;

namespace DcAvalonia.Core.Hubs.Nmdc;

/// <summary>
/// Class that parses and builds NMDC $MyINFO lines.
/// </summary>
public static class NmdcMyInfo
{
    /// <summary>
    /// Method that parses "$MyINFO $ALL nick description&lt;tag&gt;$ $connection flag$email$share$" into the user.
    /// It returns false when the line has the wrong form.
    /// </summary>
    public static bool Parse(String line, HubUser user)
    {
        const String Prefix = "$MyINFO $ALL ";
        bool status = line.StartsWith(Prefix, StringComparison.Ordinal);
        if (!status)
        {
            return false;
        }
        String rest = line.Substring(Prefix.Length);
        Int32 nickEnd = rest.IndexOf(' ');
        if (nickEnd <= 0)
        {
            nickEnd = rest.IndexOf('$');
        }
        if (nickEnd <= 0)
        {
            return false;
        }
        user.Nick = rest.Substring(0, nickEnd);
        user.Key = user.Nick;
        String[] fields = rest.Substring(nickEnd + 1).Split('$');
        if (fields.Length < 5)
        {
            return true;
        }
        ParseDescription(NmdcEscaping.Unescape(fields[0]), user);

        // Hubs that hide client tags put the mode letter A or P in the field that is otherwise a space.
        bool isModeLetter = fields[1] == "A" || fields[1] == "P";
        if (!user.IsModeKnown && isModeLetter)
        {
            user.IsActive = fields[1] == "A";
            user.IsModeKnown = true;
        }
        ParseConnection(fields[2], user);
        user.Email = NmdcEscaping.Unescape(fields[3]);
        Int64 share = 0;
        status = Int64.TryParse(fields[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out share);
        if (status)
        {
            user.ShareSize = share;
        }
        return true;
    }

    /// <summary>
    /// Method that builds the $MyINFO line for the local user, without the trailing '|'.
    /// </summary>
    public static String Build(String nick, String description, String email, Int64 shareSize, IClientContext client, bool isActive)
    {
        (Int32 Normal, Int32 Registered, Int32 Operator) counts = client.GetHubCounts();
        String mode = isActive ? "A" : "P";
        String tag = BuildTag(client, mode, counts);
        String escapedDescription = NmdcEscaping.Escape(client.FormatDescription(description));
        String escapedEmail = NmdcEscaping.Escape(email);
        // The status byte: bit 0x01 is "normal", bit 0x10 tells other clients that this client accepts encrypted (TLS) connections,
        // bit 0x20 that a passive client supports NAT traversal.
        Int32 status = 0x01;
        if (client.TlsIdentity != null)
        {
            status |= 0x10;
        }
        if (!isActive && client.AllowNatTraversal)
        {
            status |= 0x20;
        }
        Char flag = (Char)status;
        return $"$MyINFO $ALL {nick} {escapedDescription}{tag}$ $100{flag}${escapedEmail}${shareSize.ToString(CultureInfo.InvariantCulture)}$";
    }

    /// <summary>
    /// Method that builds the client tag. The minimal style leaves out mode, hub counts and slots, which some hubs require.
    /// </summary>
    public static String BuildTag(IClientContext client, String mode, (Int32 Normal, Int32 Registered, Int32 Operator) counts)
    {
        if (client.UseMinimalTag)
        {
            return $"<{client.ClientTag} V:{client.ClientVersion}>";
        }
        return $"<{client.ClientTag} V:{client.ClientVersion},M:{mode},H:{counts.Normal}/{counts.Registered}/{counts.Operator},S:{client.UploadSlots}>";
    }

    /// <summary>
    /// Method that splits the description field into the description text and the client tag.
    /// </summary>
    private static void ParseDescription(String field, HubUser user)
    {
        Int32 tagStart = field.LastIndexOf('<');
        bool hasTag = tagStart >= 0 && field.EndsWith('>');
        if (!hasTag)
        {
            user.Description = field;
            return;
        }
        user.Description = field.Substring(0, tagStart);
        String tag = field.Substring(tagStart + 1, field.Length - tagStart - 2);
        // The name ends at the first space. Some clients write no space before the version, as in "<Pulse++KV:r500-x64,M:P,...>",
        // so the name also ends where "V:" starts.
        Int32 nameEnd = tag.IndexOf(' ');
        Int32 versionMark = tag.IndexOf("V:", StringComparison.Ordinal);
        if (versionMark > 0 && (nameEnd < 0 || versionMark < nameEnd))
        {
            nameEnd = versionMark;
        }
        String clientName = nameEnd > 0 ? tag.Substring(0, nameEnd).TrimEnd() : tag;
        String rest = nameEnd > 0 ? tag.Substring(nameEnd).TrimStart() : String.Empty;
        // DC++ writes its name as "++".
        clientName = clientName == "++" ? "DC++" : clientName;
        String version = String.Empty;
        foreach (String part in rest.Split(','))
        {
            bool isVersion = part.StartsWith("V:", StringComparison.Ordinal);
            if (isVersion)
            {
                version = part.Substring(2);
                continue;
            }
            bool isMode = part.StartsWith("M:", StringComparison.Ordinal);
            if (isMode)
            {
                user.IsActive = part.Substring(2) == "A";
                user.IsModeKnown = true;
                continue;
            }
            bool isSlots = part.StartsWith("S:", StringComparison.Ordinal);
            if (!isSlots)
            {
                continue;
            }
            Int32 slots = 0;
            bool status = Int32.TryParse(part.AsSpan(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out slots);
            if (status)
            {
                user.Slots = slots;
            }
        }
        user.Client = version.Length > 0 ? $"{clientName} {version}" : clientName;
    }

    /// <summary>
    /// Method that reads the connection text and the status flag byte at its end.
    /// </summary>
    private static void ParseConnection(String field, HubUser user)
    {
        if (field.Length == 0)
        {
            user.Connection = String.Empty;
            return;
        }
        // The last character of the field is always the status byte. With the bits for TLS and NAT traversal its value
        // is a printable character such as '1' or '!', so it cannot be told from text by its value.
        Char flag = field[field.Length - 1];
        user.Connection = field.Substring(0, field.Length - 1);
        user.IsAway = (flag & 0x02) != 0;
        user.SupportsTls = (flag & 0x10) != 0;
        user.SupportsNatTraversal = (flag & 0x20) != 0;
    }
}
