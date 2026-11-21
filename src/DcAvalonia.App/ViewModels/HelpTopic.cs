namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds one topic of the Help page.
/// </summary>
/// <param name="Title">Heading of the topic, written as the question or problem a user has.</param>
/// <param name="Text">Explanation in plain words. Paragraphs are separated by an empty line.</param>
public sealed record HelpTopic(String Title, String Text);
