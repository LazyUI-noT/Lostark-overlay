namespace GaugeOverlay.Core.Domain;

/// <summary>A word typed on the keyboard, then Enter (user, 2026-12-07: 버프 잠금 shows only after "asdf" Enter on 테마·업데이트).
/// Letters are the keys pressed, not what an IME makes of them (ㅁㄴㅇㄹ on a Korean layout is still asdf). Any other key starts
/// over. Pure.</summary>
public sealed class TypedWord(string word)
{
    string _typed = "";

    /// <summary>A letter key (a–z, either case) was pressed.</summary>
    public void Letter(char c)
    {
        _typed += char.ToLowerInvariant(c);
        if (_typed.Length > word.Length) _typed = _typed[^word.Length..];   // only the last few count: "qasdf" still ends in asdf
    }

    /// <summary>Enter: true when the letters just before it are the word. Starts over either way.</summary>
    public bool Enter()
    {
        bool ok = _typed == word;
        _typed = "";
        return ok;
    }

    /// <summary>Any other key, or the page left: starts over.</summary>
    public void Reset() => _typed = "";
}
