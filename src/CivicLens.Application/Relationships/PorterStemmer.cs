using System.Text;

namespace CivicLens.Application.Relationships;

/// <summary>The Porter stemmer as SQLite FTS5 <c>tokenize='porter'</c> implements it. It works on UTF-8 bytes, as FTS5 does, and passes through
/// tokens of fewer than 3 or more than 64 bytes.</summary>
public sealed class PorterStemmer
{
    private const int MinimumTokenBytes = 3;
    private const int MaximumTokenBytes = 64;

    private static readonly (string Suffix, string Replacement)[] StepTwoRules =
    [
        ("ational", "ate"), ("tional", "tion"), ("enci", "ence"), ("anci", "ance"), ("izer", "ize"), ("logi", "log"), ("bli", "ble"),
        ("alli", "al"), ("entli", "ent"), ("eli", "e"), ("ousli", "ous"), ("ization", "ize"), ("ation", "ate"), ("ator", "ate"),
        ("alism", "al"), ("iveness", "ive"), ("fulness", "ful"), ("ousness", "ous"), ("aliti", "al"), ("iviti", "ive"), ("biliti", "ble")
    ];

    private static readonly (string Suffix, string Replacement)[] StepThreeRules =
    [
        ("icate", "ic"), ("ative", ""), ("alize", "al"), ("iciti", "ic"), ("ical", "ic"), ("ful", ""), ("ness", "")
    ];

    private static readonly string[] StepFourSuffixes =
    [
        "al", "ance", "ence", "er", "ic", "able", "ible", "ant", "ement", "ment", "ent", "ion", "ou", "ism", "ate", "iti", "ous", "ive", "ize"
    ];

    private readonly byte[] buffer;
    private int length;

    private PorterStemmer(byte[] token)
    {
        buffer = new byte[token.Length + 1];
        token.CopyTo(buffer, 0);
        length = token.Length;
    }

    public static string Stem(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);
        if (bytes.Length < MinimumTokenBytes || bytes.Length > MaximumTokenBytes) return token;
        var stemmer = new PorterStemmer(bytes);
        stemmer.Run();
        return Encoding.UTF8.GetString(stemmer.buffer, 0, stemmer.length);
    }

    private void Run()
    {
        StepOneA();
        StepOneB();
        StepOneC();
        ApplyFirstMatch(StepTwoRules, MeasureAbove(0));
        ApplyFirstMatch(StepThreeRules, MeasureAbove(0));
        StepFour();
        StepFive();
    }

    private void StepOneA()
    {
        if (Last(1) != 's') return;
        if (Last(2) == 'e')
        {
            var plural = (length > 4 && Last(4) == 's' && Last(3) == 's') || (length > 3 && Last(3) == 'i');
            length -= plural ? 2 : 1;
        }
        else if (Last(2) != 's')
        {
            length -= 1;
        }
    }

    private void StepOneB()
    {
        if (length > 3 && EndsWith("eed"))
        {
            if (MeasureOf(length - 3) > 0) length -= 1;
            return;
        }
        if (length > 2 && EndsWith("ed") && HasVowel(length - 2)) length -= 2;
        else if (length > 3 && EndsWith("ing") && HasVowel(length - 3)) length -= 3;
        else return;
        RepairStemAfterRemoval();
    }

    private void RepairStemAfterRemoval()
    {
        if (TryReplaceEnding("at", "ate") || TryReplaceEnding("bl", "ble") || TryReplaceEnding("iz", "ize")) return;
        var last = Last(1);
        if (!IsVowel(last, previousIsConsonant: false) && last != 'l' && last != 's' && last != 'z' && last == Last(2)) length -= 1;
        else if (MeasureOf(length) == 1 && EndsConsonantVowelConsonant(length)) Append('e');
    }

    private void StepOneC()
    {
        if (Last(1) == 'y' && HasVowel(length - 1)) buffer[length - 1] = (byte)'i';
    }

    private void StepFour()
    {
        var suffix = StepFourSuffixes.FirstOrDefault(EndsWith);
        if (suffix is null) return;
        var stem = length - suffix.Length;
        var allowed = suffix == "ion" ? MeasureOf(stem) > 1 && stem > 0 && Buffer(stem - 1) is 's' or 't' : MeasureOf(stem) > 1;
        if (allowed) length = stem;
    }

    private void StepFive()
    {
        if (Last(1) == 'e')
        {
            var measure = MeasureOf(length - 1);
            if (measure > 1 || (measure == 1 && !EndsConsonantVowelConsonant(length - 1))) length -= 1;
        }
        if (length > 1 && Last(1) == 'l' && Last(2) == 'l' && MeasureOf(length - 1) > 1) length -= 1;
    }

    private void ApplyFirstMatch((string Suffix, string Replacement)[] rules, Func<int, bool> stemQualifies)
    {
        foreach (var (suffix, replacement) in rules)
        {
            if (!EndsWith(suffix)) continue;
            var stem = length - suffix.Length;
            if (stemQualifies(stem)) Replace(stem, replacement);
            return;
        }
    }

    private Func<int, bool> MeasureAbove(int minimum) => stem => MeasureOf(stem) > minimum;

    private bool TryReplaceEnding(string suffix, string replacement)
    {
        if (!EndsWith(suffix)) return false;
        Replace(length - suffix.Length, replacement);
        return true;
    }

    private void Replace(int stem, string replacement)
    {
        length = stem;
        foreach (var character in replacement) Append(character);
    }

    private void Append(char character) => buffer[length++] = (byte)character;

    private char Buffer(int index) => (char)buffer[index];

    private char Last(int fromEnd) => length >= fromEnd ? (char)buffer[length - fromEnd] : '\0';

    private bool EndsWith(string suffix)
    {
        if (length < suffix.Length) return false;
        for (var i = 0; i < suffix.Length; i++)
            if (buffer[length - suffix.Length + i] != suffix[i]) return false;
        return true;
    }

    private static bool IsVowel(char character, bool previousIsConsonant) =>
        character is 'a' or 'e' or 'i' or 'o' or 'u' || (previousIsConsonant && character == 'y');

    private bool HasVowel(int stem)
    {
        for (var i = 0; i < stem; i++)
            if (IsVowel(Buffer(i), previousIsConsonant: i > 0)) return true;
        return false;
    }

    /// <summary>The Porter measure m of the first <paramref name="stem"/> bytes, counted as FTS5 counts it: how many vowel-consonant runs follow the first
    /// vowel. It stops counting at 2.</summary>
    private int MeasureOf(int stem)
    {
        var first = GobbleVowelConsonant(0, stem, previousIsConsonant: false);
        if (first == 0) return 0;
        return GobbleVowelConsonant(first, stem, previousIsConsonant: true) == 0 ? 1 : 2;
    }

    private int GobbleVowelConsonant(int start, int stem, bool previousIsConsonant)
    {
        var consonant = previousIsConsonant;
        var i = start;
        for (; i < stem; i++)
        {
            consonant = !IsVowel(Buffer(i), consonant);
            if (!consonant) break;
        }
        for (i++; i < stem; i++)
        {
            consonant = !IsVowel(Buffer(i), consonant);
            if (consonant) return i + 1 - start;
        }
        return 0;
    }

    /// <summary>The Porter condition *o: the stem ends consonant, vowel, consonant, and the last consonant is not w, x or y.</summary>
    private bool EndsConsonantVowelConsonant(int stem)
    {
        if (stem == 0 || Buffer(stem - 1) is 'w' or 'x' or 'y') return false;
        var mask = 0;
        var consonant = false;
        for (var i = 0; i < stem; i++)
        {
            consonant = !IsVowel(Buffer(i), consonant);
            mask = (mask << 1) + (consonant ? 1 : 0);
        }
        return (mask & 0b111) == 0b101;
    }
}
