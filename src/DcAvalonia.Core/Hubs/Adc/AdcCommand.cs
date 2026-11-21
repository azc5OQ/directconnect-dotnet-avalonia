using System.Text;

namespace DcAvalonia.Core.Hubs.Adc;

/// <summary>
/// Class that parses and builds one ADC protocol line, including the header fields that depend on the message type.
/// </summary>
public class AdcCommand
{
    /// <summary>
    /// Method that parses a line without the trailing '\n'. It returns null for a line with the wrong form.
    /// </summary>
    public static AdcCommand? Parse(String line)
    {
        if (line.Length < 4)
        {
            return null;
        }
        if (line.Length > 4 && line[4] != ' ')
        {
            return null;
        }
        AdcCommand command = new()
        {
            Type = line[0],
            Name = line.Substring(1, 3),
        };
        String[] tokens = line.Length > 5 ? line.Substring(5).Split(' ') : [];
        Int32 headerCount = GetHeaderCount(command.Type);
        if (tokens.Length < headerCount)
        {
            return null;
        }
        switch (command.Type)
        {
            case 'B':
                command.Sid = tokens[0];
                break;
            case 'D':
            case 'E':
                command.Sid = tokens[0];
                command.TargetSid = tokens[1];
                break;
            case 'F':
                command.Sid = tokens[0];
                command.Features = tokens[1];
                break;
            case 'U':
                command.Cid = tokens[0];
                break;
        }
        for (Int32 index = headerCount; index < tokens.Length; index++)
        {
            if (tokens[index].Length == 0)
            {
                continue;
            }
            command.Parameters.Add(Unescape(tokens[index]));
        }
        return command;
    }

    /// <summary>
    /// Method that escapes a parameter: space as \s, new line as \n and backslash as \\.
    /// </summary>
    public static String Escape(String text)
    {
        StringBuilder builder = new(text.Length + 8);
        foreach (Char character in text)
        {
            switch (character)
            {
                case ' ':
                    builder.Append("\\s");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }
        return builder.ToString();
    }

    /// <summary>
    /// Method that reverses Escape.
    /// </summary>
    public static String Unescape(String text)
    {
        Int32 first = text.IndexOf('\\');
        if (first < 0)
        {
            return text;
        }
        StringBuilder builder = new(text.Length);
        for (Int32 index = 0; index < text.Length; index++)
        {
            Char character = text[index];
            if (character != '\\' || index + 1 >= text.Length)
            {
                builder.Append(character);
                continue;
            }
            Char next = text[index + 1];
            index++;
            switch (next)
            {
                case 's':
                    builder.Append(' ');
                    break;
                case 'n':
                    builder.Append('\n');
                    break;
                default:
                    builder.Append(next);
                    break;
            }
        }
        return builder.ToString();
    }

    /// <summary>
    /// Method that returns the value of the first named parameter with the two-letter code, or null.
    /// </summary>
    public String? GetNamed(String code)
    {
        foreach (String parameter in this.Parameters)
        {
            bool matches = parameter.Length >= 2 && parameter.StartsWith(code, StringComparison.Ordinal);
            if (matches)
            {
                return parameter.Substring(2);
            }
        }
        return null;
    }

    /// <summary>
    /// Method that returns the values of all named parameters with the two-letter code.
    /// </summary>
    public List<String> GetAllNamed(String code)
    {
        return this.Parameters
            .Where(parameter => parameter.Length >= 2 && parameter.StartsWith(code, StringComparison.Ordinal))
            .Select(parameter => parameter.Substring(2))
            .ToList();
    }

    /// <summary>
    /// Method that adds a named parameter.
    /// </summary>
    public AdcCommand AddNamed(String code, String value)
    {
        this.Parameters.Add($"{code}{value}");
        return this;
    }

    /// <summary>
    /// Method that builds the line without the trailing '\n'.
    /// </summary>
    public override String ToString()
    {
        StringBuilder builder = new();
        builder.Append(this.Type);
        builder.Append(this.Name);
        switch (this.Type)
        {
            case 'B':
                builder.Append(' ').Append(this.Sid);
                break;
            case 'D':
            case 'E':
                builder.Append(' ').Append(this.Sid).Append(' ').Append(this.TargetSid);
                break;
            case 'F':
                builder.Append(' ').Append(this.Sid).Append(' ').Append(this.Features);
                break;
            case 'U':
                builder.Append(' ').Append(this.Cid);
                break;
        }
        foreach (String parameter in this.Parameters)
        {
            builder.Append(' ').Append(Escape(parameter));
        }
        return builder.ToString();
    }

    /// <summary>
    /// Method that returns the number of header fields before the parameters for a message type.
    /// </summary>
    private static Int32 GetHeaderCount(Char type)
    {
        return type switch
        {
            'B' => 1,
            'D' => 2,
            'E' => 2,
            'F' => 2,
            'U' => 1,
            _ => 0,
        };
    }

    /// <summary>
    /// Message type: B, C, D, E, F, H, I or U.
    /// </summary>
    public Char Type { get; set; }

    /// <summary>
    /// Three-letter command name, for example INF or MSG.
    /// </summary>
    public String Name { get; set; } = String.Empty;

    /// <summary>
    /// SID of the sender for B, D, E and F messages.
    /// </summary>
    public String Sid { get; set; } = String.Empty;

    /// <summary>
    /// SID of the receiver for D and E messages.
    /// </summary>
    public String TargetSid { get; set; } = String.Empty;

    /// <summary>
    /// CID of the sender for U messages.
    /// </summary>
    public String Cid { get; set; } = String.Empty;

    /// <summary>
    /// Feature selector for F messages, for example "+TCP4-NAT0".
    /// </summary>
    public String Features { get; set; } = String.Empty;

    /// <summary>
    /// Unescaped positional and named parameters.
    /// </summary>
    public List<String> Parameters { get; set; } = [];
}
