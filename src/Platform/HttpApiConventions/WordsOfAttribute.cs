namespace HttpApiConventions;

[AttributeUsage(AttributeTargets.Property)]
public abstract class DocumentedWordsAttribute(IReadOnlyList<string> words) : Attribute
{
    public IReadOnlyList<string> Words { get; } = words;
}

public sealed class WordsOfAttribute<TWords>() : DocumentedWordsAttribute(Enum.GetNames<TWords>())
    where TWords : struct, Enum;
