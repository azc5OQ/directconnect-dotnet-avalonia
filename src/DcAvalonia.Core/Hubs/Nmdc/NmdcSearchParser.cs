using System.Globalization;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Hubs.Nmdc;

/// <summary>
/// Class that parses and builds NMDC $Search and $SR lines.
/// </summary>
public static class NmdcSearchParser
{
    private const Char ResultSeparator = (Char)5;

    /// <summary>
    /// Method that builds a $Search line. The who part is "ip:port" in active mode or "Hub:nick" in passive mode.
    /// </summary>
    public static String BuildSearch(SearchQuery query, String who)
    {
        String sizePart = "F?T?0";
        if (query.MaxSize != null)
        {
            sizePart = $"T?T?{query.MaxSize.Value.ToString(CultureInfo.InvariantCulture)}";
        }
        if (query.MinSize != null)
        {
            sizePart = $"T?F?{query.MinSize.Value.ToString(CultureInfo.InvariantCulture)}";
        }
        if (query.Tth != null)
        {
            return $"$Search {who} F?T?0?9?TTH:{query.Tth}";
        }
        Int32 dataType = query.FileType == SearchFileType.Tth ? 1 : (Int32)query.FileType;
        String pattern = NmdcEscaping.Escape(String.Join(' ', query.Terms)).Replace(' ', '$');
        return $"$Search {who} {sizePart}?{dataType}?{pattern}";
    }

    /// <summary>
    /// Method that parses the argument of a $Search line. It returns null for a line with the wrong form.
    /// </summary>
    public static IncomingSearch? ParseSearch(String argument, IHub hub)
    {
        Int32 space = argument.IndexOf(' ');
        if (space <= 0)
        {
            return null;
        }
        String who = argument.Substring(0, space);
        String[] fields = argument.Substring(space + 1).Split('?', 5);
        if (fields.Length < 5)
        {
            return null;
        }
        SearchQuery query = ParseQueryFields(fields);
        bool isPassive = who.StartsWith("Hub:", StringComparison.Ordinal);
        if (isPassive)
        {
            return new IncomingSearch
            {
                Hub = hub,
                Query = query,
                IsPassive = true,
                RequesterNick = who.Substring(4),
            };
        }
        Int32 colon = who.LastIndexOf(':');
        if (colon <= 0)
        {
            return null;
        }
        Int32 port = 0;
        bool status = Int32.TryParse(who.AsSpan(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out port);
        if (!status)
        {
            return null;
        }
        return new IncomingSearch
        {
            Hub = hub,
            Query = query,
            IsPassive = false,
            ReplyHost = who.Substring(0, colon),
            ReplyPort = port,
        };
    }

    /// <summary>
    /// Method that builds a $SR line without the trailing '|'. A target nick is added for passive results sent through the hub.
    /// </summary>
    public static String BuildResult(String ownNick, ShareMatch match, Int32 freeSlots, Int32 totalSlots, String hubName, String hubEndPoint, String? targetNick)
    {
        String path = match.VirtualPath.Replace('/', '\\');
        String slots = $"{freeSlots}/{totalSlots}";
        String target = targetNick == null ? String.Empty : $"{ResultSeparator}{targetNick}";
        if (match.IsDirectory)
        {
            return $"$SR {ownNick} {path} {slots}{ResultSeparator}{hubName} ({hubEndPoint}){target}";
        }
        String size = match.Size.ToString(CultureInfo.InvariantCulture);
        return $"$SR {ownNick} {path}{ResultSeparator}{size} {slots}{ResultSeparator}TTH:{match.Tth} ({hubEndPoint}){target}";
    }

    /// <summary>
    /// Method that parses a $SR line. The hub endpoint from the parentheses goes to hubEndPoint. It returns null for a line with the wrong form.
    /// </summary>
    public static SearchResult? ParseResult(String line, out String hubEndPoint)
    {
        hubEndPoint = String.Empty;
        bool status = line.StartsWith("$SR ", StringComparison.Ordinal);
        if (!status)
        {
            return null;
        }
        String rest = line.Substring(4);
        Int32 nickEnd = rest.IndexOf(' ');
        if (nickEnd <= 0)
        {
            return null;
        }
        SearchResult result = new()
        {
            Nick = rest.Substring(0, nickEnd),
        };
        String[] parts = rest.Substring(nickEnd + 1).Split(ResultSeparator);
        if (parts.Length < 2)
        {
            return null;
        }
        String hubPart;
        String slotsPart;
        // A file result has three parts and the third holds "TTH:... (hub)". A passive folder result may carry the target nick as a third part.
        bool isFile = parts.Length >= 3 && parts[2].Contains('(');
        if (isFile)
        {
            result.Path = parts[0];
            String[] sizeAndSlots = parts[1].Split(' ', 2);
            Int64 size = 0;
            Int64.TryParse(sizeAndSlots[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
            result.Size = size;
            slotsPart = sizeAndSlots.Length > 1 ? sizeAndSlots[1] : String.Empty;
            hubPart = parts[2];
        }
        else
        {
            Int32 slotsStart = parts[0].LastIndexOf(' ');
            if (slotsStart <= 0)
            {
                return null;
            }
            result.Path = parts[0].Substring(0, slotsStart);
            result.IsDirectory = true;
            slotsPart = parts[0].Substring(slotsStart + 1);
            hubPart = parts[1];
        }
        result.Path = result.Path.Replace('\\', '/').TrimStart('/');
        ReadSlots(slotsPart, result);
        bool hasTth = hubPart.StartsWith("TTH:", StringComparison.Ordinal);
        if (hasTth)
        {
            Int32 tthEnd = hubPart.IndexOf(' ');
            result.Tth = tthEnd > 4 ? hubPart.Substring(4, tthEnd - 4) : hubPart.Substring(4);
        }
        Int32 open = hubPart.LastIndexOf('(');
        Int32 close = hubPart.LastIndexOf(')');
        if (open >= 0 && close > open)
        {
            hubEndPoint = hubPart.Substring(open + 1, close - open - 1);
        }
        status = Base32.IsValid(result.Tth, TigerHash.HashSize);
        if (!status && !result.IsDirectory)
        {
            return null;
        }
        return result;
    }

    /// <summary>
    /// Method that reads the size limit, data type and pattern fields of a $Search line.
    /// </summary>
    private static SearchQuery ParseQueryFields(String[] fields)
    {
        SearchQuery query = new();
        bool isSizeRestricted = fields[0] == "T";
        bool isMaxSize = fields[1] == "T";
        Int64 size = 0;
        Int64.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
        if (isSizeRestricted && isMaxSize)
        {
            query.MaxSize = size;
        }
        if (isSizeRestricted && !isMaxSize)
        {
            query.MinSize = size;
        }
        Int32 dataType = 1;
        Int32.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out dataType);
        String pattern = fields[4];
        bool isTth = dataType == 9 && pattern.StartsWith("TTH:", StringComparison.Ordinal);
        if (isTth)
        {
            query.FileType = SearchFileType.Tth;
            query.Tth = pattern.Substring(4);
            return query;
        }
        bool isKnownType = dataType >= 1 && dataType <= 8;
        query.FileType = isKnownType ? (SearchFileType)dataType : SearchFileType.Any;
        query.Extensions.AddRange(SearchFileTypes.GetExtensions(query.FileType));
        String unescaped = NmdcEscaping.Unescape(pattern.Replace('$', ' '));
        query.Terms.AddRange(unescaped.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return query;
    }

    /// <summary>
    /// Method that reads "free/total" into the result.
    /// </summary>
    private static void ReadSlots(String text, SearchResult result)
    {
        String[] slots = text.Split('/');
        Int32 free = 0;
        Int32 total = 0;
        Int32.TryParse(slots[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out free);
        if (slots.Length > 1)
        {
            Int32.TryParse(slots[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out total);
        }
        result.FreeSlots = free;
        result.TotalSlots = total;
    }
}
