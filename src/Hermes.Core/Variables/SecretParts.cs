using System.Text;

namespace Hermes.Core.Variables;

/// <summary>
/// The parts of a text that came from a secret variable, kept up to date while <see cref="VariableResolver"/> replaces
/// variables in it pass by pass. The text itself holds the real values until <see cref="Mask"/>, so it resolves exactly
/// like the one that is sent.
/// </summary>
internal sealed class SecretParts
{
    private readonly List<Replacement> _replacements = [];
    private List<Part> _parts = [];

    /// <summary>Notes a replacement of the current pass, in text order. Positions are those before the pass.</summary>
    public void AddReplacement(int start, int length, int newLength, bool isSecret) =>
        _replacements.Add(new Replacement(start, start + length, newLength, isSecret));

    /// <summary>Moves the parts to where they are after the replacements of the pass, and adds the new secrets.</summary>
    public void EndPass()
    {
        var parts = MovedParts();
        var shift = 0;
        foreach (var replacement in _replacements)
        {
            if (replacement.IsSecret)
            {
                var start = replacement.Start + shift;
                parts.Add(new Part(start, start + replacement.NewLength));
            }

            shift += replacement.Growth;
        }

        _parts = Merged(parts);
        _replacements.Clear();
    }

    /// <summary>
    /// <paramref name="text"/> with every secret part replaced by <see cref="VariableScope.MaskedValue"/>. A blank part
    /// hides nothing and stays, so that what is left out for being empty is left out of the masked copy too.
    /// </summary>
    public string Mask(string text)
    {
        var masked = new StringBuilder();
        var position = 0;
        foreach (var part in _parts)
        {
            if (string.IsNullOrWhiteSpace(text[part.Start..part.End]))
            {
                continue;
            }

            masked.Append(text, position, part.Start - position).Append(VariableScope.MaskedValue);
            position = part.End;
        }

        return masked.Append(text, position, text.Length - position).ToString();
    }

    /// <summary>
    /// A part that begins or ends inside a replaced variable (a name such as <c>{{key-{{secret}}}}</c>) grows to cover
    /// its whole value, because a secret decided which value that is.
    /// </summary>
    private List<Part> MovedParts()
    {
        var moved = new List<Part>(_parts.Count);
        var next = 0;
        var shift = 0;
        foreach (var part in _parts)
        {
            SkipReplacementsUpTo(part.Start);
            var start = shift + (IsInsideNext(part.Start) ? _replacements[next].Start : part.Start);
            SkipReplacementsUpTo(part.End);
            var end = shift + (IsInsideNext(part.End) ? _replacements[next].Start + _replacements[next].NewLength : part.End);
            moved.Add(new Part(start, end));
        }

        return moved;

        void SkipReplacementsUpTo(int position)
        {
            while (next < _replacements.Count && _replacements[next].End <= position)
            {
                shift += _replacements[next].Growth;
                next++;
            }
        }

        bool IsInsideNext(int position) => next < _replacements.Count && _replacements[next].Start < position;
    }

    /// <summary>Joins parts that overlap, so a secret made of other secrets is masked once.</summary>
    private static List<Part> Merged(List<Part> parts)
    {
        var merged = new List<Part>(parts.Count);
        foreach (var part in parts.Where(p => p.End > p.Start).OrderBy(p => p.Start))
        {
            if (merged.Count > 0 && part.Start < merged[^1].End)
            {
                merged[^1] = new Part(merged[^1].Start, Math.Max(merged[^1].End, part.End));
            }
            else
            {
                merged.Add(part);
            }
        }

        return merged;
    }

    /// <summary>From <paramref name="Start"/> up to, but not including, <paramref name="End"/>.</summary>
    private readonly record struct Part(int Start, int End);

    private readonly record struct Replacement(int Start, int End, int NewLength, bool IsSecret)
    {
        public int Growth => NewLength - (End - Start);
    }
}
