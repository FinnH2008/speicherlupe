namespace Speicherlupe.Core;

/// <summary>Findet beim Abstieg durch den Baum die Regeln, die auf einen Pfad passen.</summary>
internal sealed class Matcher
{
    internal readonly record struct State(Pattern Pattern, int At);

    internal sealed record Pattern(Rule Rule, string[] Parts, bool IsFile, bool Anywhere);

    private readonly List<State> _start = [];
    private readonly Dictionary<string, List<Pattern>> _anywhere = new(StringComparer.OrdinalIgnoreCase);

    public Matcher(IEnumerable<Rule> rules)
    {
        foreach (var rule in rules)
        {
            foreach (var path in rule.Folders) Add(rule, path, false);
            foreach (var path in rule.FilePaths) Add(rule, path, true);
        }
    }

    private void Add(Rule rule, string path, bool isFile)
    {
        var anywhere = path.StartsWith(@"**\", StringComparison.Ordinal);
        var parts = (anywhere ? path[3..] : path).Split('\\');
        var pattern = new Pattern(rule, parts, isFile, anywhere);
        if (!anywhere) _start.Add(new(pattern, 0));
        else if (_anywhere.TryGetValue(parts[0], out var list)) list.Add(pattern);
        else _anywhere[parts[0]] = [pattern];
    }

    public IReadOnlyList<State> Start => _start;

    /// <summary>Geht einen Ordner tiefer. <paramref name="hit"/> ist die genaueste passende Regel.</summary>
    public IReadOnlyList<State> Down(IReadOnlyList<State> from, string name, Category? inside, out Rule? hit)
    {
        List<State>? next = null;
        hit = null;
        var exact = -1;

        void Advance(Pattern pattern, int at, ref Rule? found)
        {
            if (at + 1 == pattern.Parts.Length)
            {
                if (pattern.IsFile) return;
                var weight = pattern.Parts.Sum(p => p.Contains('*') ? 1 : 1000);
                if (weight > exact) { exact = weight; found = pattern.Rule; }
            }
            else (next ??= []).Add(new(pattern, at + 1));
        }

        foreach (var state in from)
            if (Fits(state.Pattern.Parts[state.At], name)) Advance(state.Pattern, state.At, ref hit);
        if (_anywhere.TryGetValue(name, out var fresh))
            foreach (var pattern in fresh)
                // In Programmen und App-Daten wäre so ein Ordner Teil der App. Steam liegt gern im Spieleordner.
                if (inside is null || (inside == Category.Games && name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))) Advance(pattern, 0, ref hit);
        return next ?? (IReadOnlyList<State>)[];
    }

    public static Rule? File(IReadOnlyList<State> states, string name)
    {
        foreach (var state in states)
            if (state.Pattern.IsFile && state.At + 1 == state.Pattern.Parts.Length && Fits(state.Pattern.Parts[state.At], name))
                return state.Pattern.Rule;
        return null;
    }

    private static bool Fits(string part, string name) =>
        part == "*" || (part.EndsWith('*')
            ? name.AsSpan().StartsWith(part.AsSpan(0, part.Length - 1), StringComparison.OrdinalIgnoreCase)
            : part.Equals(name, StringComparison.OrdinalIgnoreCase));
}
