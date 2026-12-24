namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>A word, or part of one, heard in an audio clip. Leading spaces are kept in the text.</summary>
/// <param name="Text">What was heard.</param>
/// <param name="End">When it ends, in seconds from the start of the clip.</param>
public readonly record struct SpokenWord(string Text, double End);
