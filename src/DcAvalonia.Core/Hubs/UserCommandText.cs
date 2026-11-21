using System.Text;

namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that reads and replaces the placeholders in the text of a hub command. A placeholder has the form %[name].
/// The name "line:question" stands for a line of text the user is asked for with that question.
/// </summary>
public static class UserCommandText
{
    /// <summary>
    /// Method that returns the questions of the "line:question" placeholders in a text, each once, in their order.
    /// </summary>
    public static List<String> GetQuestions(String text)
    {
        List<String> questions = [];
        Expand(text, name =>
        {
            bool isQuestion = name.StartsWith(LinePrefix, StringComparison.Ordinal);
            String question = isQuestion ? name.Substring(LinePrefix.Length) : String.Empty;
            if (isQuestion && !questions.Contains(question))
            {
                questions.Add(question);
            }
            return String.Empty;
        });
        return questions;
    }

    /// <summary>
    /// Method that replaces every placeholder by the value the given function returns for its name.
    /// </summary>
    public static String Expand(String text, Func<String, String> getValue)
    {
        StringBuilder result = new();
        Int32 position = 0;
        while (true)
        {
            Int32 start = text.IndexOf("%[", position, StringComparison.Ordinal);
            Int32 end = start < 0 ? -1 : text.IndexOf(']', start + 2);
            if (end < 0)
            {
                break;
            }
            result.Append(text, position, start - position);
            result.Append(getValue(text.Substring(start + 2, end - start - 2)));
            position = end + 1;
        }
        result.Append(text, position, text.Length - position);
        return result.ToString();
    }

    /// <summary>
    /// Start of the placeholder name that asks the user for a line of text.
    /// </summary>
    public const String LinePrefix = "line:";
}
