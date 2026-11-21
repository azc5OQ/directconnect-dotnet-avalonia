using System.Text.RegularExpressions;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one chat line: time, nick, text, mention mark and an optional magnet link.
/// </summary>
public partial class ChatLineViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that copies the message and finds a magnet link in the text.
    /// </summary>
    public ChatLineViewModel(ChatMessage message, bool isMention)
    {
        this.Message = message;
        this.IsMention = isMention;
        Match match = MagnetPattern().Match(message.Text);
        this.Magnet = match.Success ? MagnetLink.Parse(match.Value) : null;
    }

    /// <summary>
    /// Method that matches magnet links in chat text.
    /// </summary>
    [GeneratedRegex(@"magnet:\?[^\s]+", RegexOptions.IgnoreCase)]
    private static partial Regex MagnetPattern();

    /// <summary>
    /// The message.
    /// </summary>
    public ChatMessage Message { get; }

    /// <summary>
    /// Local time as hours and minutes.
    /// </summary>
    public String TimeText => this.Message.Timestamp.ToString("HH:mm");

    /// <summary>
    /// Nick of the sender.
    /// </summary>
    public String Nick => this.Message.Nick;

    /// <summary>
    /// The line as it is copied to the clipboard: the time, then "&lt;nick&gt;" for chat, "* nick" for actions or nothing for status lines, then the text.
    /// </summary>
    public String ClipboardText
    {
        get
        {
            if (!this.HasNick)
            {
                return $"[{this.TimeText}] {this.Text}";
            }
            String speaker = this.Message.Kind == ChatMessageKind.Action ? this.NickText : $"<{this.Message.Nick}>";
            return $"[{this.TimeText}] {speaker} {this.Text}";
        }
    }

    /// <summary>
    /// Nick as shown before the text: "nick" for chat and "* nick" for actions.
    /// </summary>
    public String NickText => this.Message.Kind == ChatMessageKind.Action ? $"* {this.Message.Nick}" : this.Message.Nick;

    /// <summary>
    /// Text of the line.
    /// </summary>
    public String Text => this.Message.Text;

    /// <summary>
    /// Whether the line is a status line.
    /// </summary>
    public bool IsStatus => this.Message.Kind == ChatMessageKind.Status;

    /// <summary>
    /// Whether the line has a nick.
    /// </summary>
    public bool HasNick => this.Message.Kind != ChatMessageKind.Status;

    /// <summary>
    /// Whether the line mentions the local user.
    /// </summary>
    public bool IsMention { get; }

    /// <summary>
    /// Whether the sender is an operator.
    /// </summary>
    public bool IsFromOperator => this.Message.IsFromOperator;

    /// <summary>
    /// Magnet link found in the text, or null.
    /// </summary>
    public MagnetLink? Magnet { get; }

    /// <summary>
    /// Whether the line has a magnet link.
    /// </summary>
    public bool HasMagnet => this.Magnet != null;

    /// <summary>
    /// Text of the magnet button.
    /// </summary>
    public String MagnetText
    {
        get
        {
            if (this.Magnet == null)
            {
                return String.Empty;
            }
            String name = this.Magnet.Name.Length > 0 ? this.Magnet.Name : this.Magnet.Tth;
            String size = this.Magnet.Size > 0 ? $" ({ByteSize.Format(this.Magnet.Size)})" : String.Empty;
            return $"Search {name}{size}";
        }
    }
}
