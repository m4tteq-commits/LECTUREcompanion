using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LectureCompanion.Core.Domain.StudyGuide;

public enum StudyGuideClaimKind { DirectSupported, Derived, Supplementary, Unsupported, Contradictory, Unverifiable }

public sealed record StudyGuideClaimAssessment(string Path, string Claim, StudyGuideClaimKind Kind,
    ImmutableArray<string> EvidenceAliases, string Reason, bool BlocksApproval);

/// <summary>Claim-level rules for identifiable propositions in generated prose and formulas.</summary>
internal static partial class StudyGuideClaimGrounding
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Number = @"[+\-−]?\d{1,8}(?:[.,]\d{1,6})?";
    private const string Kinetic = @"(?:\bE_?[cₖ]\b|\benergi\p{L}*\s+cinetic\p{L}*\b)";
    private const string Potential = @"(?:\bE_?[pₚ]\b|\benergi\p{L}*\s+potențial\p{L}*\b)";
    private const string Relation = @"\s*(?<op>≠|!=|=|nu (?:este|sunt) egal\p{L}* (?:cu)?|(?:este|sunt) egal\p{L}* (?:cu)?)\s*";

    private sealed record Source(string Alias, string[] Sentences);
    private sealed record Observation(decimal Mass, decimal Speed);
    private sealed record Evidence(string Alias, Observation Value);

    internal sealed class Review(StudyGuideSourceSnapshot snapshot)
    {
        private readonly Source[] _sources = snapshot.Fragments.Select(fragment => new Source(fragment.Alias,
            Split(fragment.Text))).ToArray();

        internal IEnumerable<StudyGuideClaimAssessment> Inspect(string path, string value, IReadOnlyCollection<string> aliases)
        {
            var cited = _sources.Where(source => aliases.Contains(source.Alias, StringComparer.Ordinal)).ToArray();
            foreach (var sentence in Split(value))
            {
                var recognized = false;
                foreach (var assessment in CheckPhysics(path, sentence, cited, _sources))
                {
                    recognized = true;
                    yield return assessment;
                }
                if (recognized)
                    continue;

                var direct = cited.Where(source => source.Sentences.Any(candidate => SameSentence(candidate, sentence))).ToArray();
                if (direct.Length > 0)
                    yield return Finding(path, sentence, StudyGuideClaimKind.DirectSupported, direct, "Afirmația apare în sursa citată.");
                else if (IsSupplementary(sentence, cited))
                    yield return Finding(path, sentence, StudyGuideClaimKind.Supplementary, [], "Context suplimentar declarat, fără atribuire cursului.");
                else
                    yield return Finding(path, sentence, StudyGuideClaimKind.Unverifiable, [],
                        "Afirmația cere verificare în context. Aliasurile disponibile nu demonstrează singure sensul.");
            }
        }
    }

    private static IEnumerable<StudyGuideClaimAssessment> CheckPhysics(string path, string sentence, Source[] cited, Source[] all)
    {
        var equality = EnergyEquality().Match(sentence);
        if (equality.Success)
        {
            var negative = IsNegative(equality);
            var categorical = CategoricalEquality().IsMatch(sentence);
            var direct = cited.Where(source => source.Sentences.Any(candidate => SameSentence(candidate, sentence) ||
                categorical && StatesEquality(candidate, negative))).ToArray();
            var opposite = categorical
                ? all.Where(source => source.Sentences.Any(candidate => StatesEquality(candidate, !negative))).ToArray()
                : [];
            if (Withheld().IsMatch(sentence))
                yield return Finding(path, sentence, StudyGuideClaimKind.Unverifiable, [],
                    "Pasajul marchează explicit relația drept necunoscută.");
            else if (opposite.Length > 0)
                yield return Finding(path, sentence, StudyGuideClaimKind.Contradictory, opposite,
                    "Afirmația despre egalitatea energiilor contrazice explicit o sursă.", true);
            else if (direct.Length > 0)
                yield return Finding(path, sentence, StudyGuideClaimKind.DirectSupported, direct, "Relația dintre energii apare în sursa citată.");
            else if (Qualified().IsMatch(sentence))
                yield return Finding(path, sentence, StudyGuideClaimKind.Unverifiable, [],
                    "Relația condițională dintre energii cere verificarea condițiilor.", true);
            else
                yield return Finding(path, sentence, StudyGuideClaimKind.Unsupported, [],
                    "Relația dintre energia cinetică și cea potențială nu este justificată de sursele citate.", true);
        }

        if (PotentialFormula().IsMatch(sentence) || GravityConstant().IsMatch(sentence))
        {
            var direct = cited.Where(source => source.Sentences.Any(candidate => SameSentence(candidate, sentence))).ToArray();
            if (direct.Length > 0)
                yield return Finding(path, sentence, StudyGuideClaimKind.DirectSupported, direct, "Relația sau valoarea apare în sursa citată.");
            else if (!equality.Success && IsSupplementary(sentence, cited))
                yield return Finding(path, sentence, StudyGuideClaimKind.Supplementary, [], "Context suplimentar de fizică, separat de curs.");
            else
                yield return Finding(path, sentence, StudyGuideClaimKind.Unsupported, [],
                    "Relația sau valoarea din explicația despre energia potențială nu este justificată de sursele citate.", true);
        }

        var full = KineticCalculation().Match(sentence);
        if (full.Success)
            yield return CheckCalculation(path, full, cited);
        else if (KineticResult().Match(sentence) is { Success: true } result)
            yield return CheckResult(path, sentence, result, cited);

        var quadratic = Quadratic().IsMatch(sentence);
        var formula = KineticFormula().IsMatch(sentence);
        var linear = Linear().IsMatch(sentence) && !Negated().IsMatch(sentence);
        if (quadratic || linear || formula)
        {
            var explicitQuadratic = cited.Where(source => source.Sentences.Any(candidate =>
                !Qualified().IsMatch(candidate) && !Negated().IsMatch(candidate) && Quadratic().IsMatch(candidate))).ToArray();
            var citedFormula = FormulaEvidence(cited);
            var evidence = explicitQuadratic.Length == 0 ? citedFormula : explicitQuadratic;
            if ((linear || quadratic && Negated().IsMatch(sentence)) && evidence.Length > 0 && !Qualified().IsMatch(sentence))
                yield return Finding(path, sentence, StudyGuideClaimKind.Contradictory, evidence,
                    "Afirmația contrazice dependența pătratică de viteză din sursele citate.", true);
            else if (!Qualified().IsMatch(sentence))
            {
                if (formula && citedFormula.Length > 0)
                    yield return Finding(path, KineticFormula().Match(sentence).Value, StudyGuideClaimKind.DirectSupported,
                        citedFormula, "Formula energiei cinetice apare în sursele citate.");
                if (quadratic && !Negated().IsMatch(sentence) && evidence.Length > 0)
                    yield return Finding(path, sentence, explicitQuadratic.Length == 0 ? StudyGuideClaimKind.Derived :
                        StudyGuideClaimKind.DirectSupported, evidence, "Dependența pătratică este susținută de sursele citate.");
            }
        }
    }

    private static StudyGuideClaimAssessment CheckCalculation(string path, Match match, Source[] cited)
    {
        var observation = new Observation(Read(match, "mass"), Read(match, "speed"));
        var result = Read(match, "result");
        if (observation.Mass < 0 || observation.Speed < 0 || !MatchesEnergy(observation, result, match.Groups["result"].Value))
            return Finding(path, match.Value, StudyGuideClaimKind.Contradictory, [],
                "Calculul pentru energia cinetică nu respectă m·v²/2 și unitățile SI date.", true);

        var formula = FormulaEvidence(cited);
        var operands = Observations(cited).Where(item => item.Value == observation).ToArray();
        if (formula.Length == 0 || operands.Length == 0)
            return Finding(path, match.Value, StudyGuideClaimKind.Unsupported, [],
                "Calculul este corect aritmetic, dar sursele citate nu confirmă formula și perechea masă–viteză utilizată.", true);
        return new(path, match.Value, StudyGuideClaimKind.Derived, EvidenceAliases(formula, operands),
            "Rezultatul rezultă din formula și operanzii confirmați în sursele citate.", false);
    }

    private static StudyGuideClaimAssessment CheckResult(string path, string sentence, Match match, Source[] cited)
    {
        var direct = cited.Where(source => source.Sentences.Any(candidate => SameSentence(candidate, sentence))).ToArray();
        var formula = FormulaEvidence(cited);
        var operands = Observations(cited);
        var distinct = operands.Select(item => item.Value).Distinct().Take(2).ToArray();
        if (formula.Length > 0 && distinct is [var observation])
        {
            if (!MatchesEnergy(observation, Read(match, "result"), match.Groups["result"].Value))
                return new(path, match.Value, StudyGuideClaimKind.Contradictory, EvidenceAliases(formula, operands),
                    "Rezultatul diferă de calculul cu formula și operanzii confirmați.", true);
            if (direct.Length == 0)
                return new(path, match.Value, StudyGuideClaimKind.Derived, EvidenceAliases(formula, operands),
                    "Rezultatul se deduce din formula și perechea masă–viteză citate.", false);
        }

        return direct.Length > 0
            ? Finding(path, sentence, StudyGuideClaimKind.DirectSupported, direct, "Valoarea este raportată explicit în sursa citată.")
            : Finding(path, match.Value, StudyGuideClaimKind.Unverifiable, [],
                "Verificarea rezultatului cere formula și o pereche neambiguă de operanzi din sursele citate.", true);
    }

    private static Source[] FormulaEvidence(Source[] sources) =>
        sources.Where(source => source.Sentences.Any(candidate => !Qualified().IsMatch(candidate) && KineticFormula().IsMatch(candidate)))
            .ToArray();

    private static Evidence[] Observations(Source[] sources) => sources.SelectMany(source => source.Sentences.SelectMany(sentence =>
    {
        if (Qualified().IsMatch(sentence))
            return [];
        var masses = Mass().Matches(sentence);
        var speeds = Speed().Matches(sentence);
        if (masses.Count == 1 && speeds.Count == 1 && ObservationLabels().Matches(sentence).Count <= 1)
            return new[] { new Evidence(source.Alias, new(Read(masses[0], "mass"), Read(speeds[0], "speed"))) };
        return KineticCalculation().Matches(sentence).Select(match => new Evidence(source.Alias,
            new(Read(match, "mass"), Read(match, "speed"))));
    })).ToArray();

    private static ImmutableArray<string> EvidenceAliases(Source[] formula, Evidence[] operands) =>
        [.. formula.Select(source => source.Alias).Concat(operands.Select(item => item.Alias)).Distinct(StringComparer.Ordinal)];

    private static StudyGuideClaimAssessment Finding(string path, string claim, StudyGuideClaimKind kind,
        Source[] evidence, string reason, bool blocks = false) =>
        new(path, claim, kind, [.. evidence.Select(source => source.Alias)], reason, blocks);

    private static bool IsSupplementary(string value, Source[] cited) => cited.Length == 0 &&
        (value.StartsWith("Context suplimentar:", StringComparison.OrdinalIgnoreCase) ||
         value.StartsWith("Informație suplimentară:", StringComparison.OrdinalIgnoreCase));

    private static bool StatesEquality(string sentence, bool negative) =>
        CategoricalEquality().IsMatch(sentence) && IsNegative(EnergyEquality().Match(sentence)) == negative;

    private static bool IsNegative(Match match) => match.Groups["op"].Value is "≠" or "!=" ||
        match.Groups["op"].Value.StartsWith("nu", StringComparison.OrdinalIgnoreCase);

    private static bool MatchesEnergy(Observation observation, decimal result, string literal)
    {
        var expected = observation.Mass * observation.Speed * observation.Speed / 2m;
        if (result == expected)
            return true;
        var separator = literal.IndexOfAny(['.', ',']);
        return separator >= 0 && decimal.Round(expected, literal.Length - separator - 1, MidpointRounding.AwayFromZero) == result;
    }

    private static decimal Read(Match match, string field) =>
        decimal.Parse(match.Groups[field].Value.Replace(',', '.').Replace('−', '-'), CultureInfo.InvariantCulture);

    private static string[] Split(string text) => SentenceBoundary().Split(text.Normalize())
        .Select(sentence => sentence.Trim()).Where(sentence => sentence.Length > 0).ToArray();

    private static bool SameSentence(string left, string right) => string.Equals(
        Whitespace().Replace(left.TrimEnd('.', '!', '?', ';'), " "),
        Whitespace().Replace(right.TrimEnd('.', '!', '?', ';'), " "), StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?<=[.!?;])\s+|\r?\n+")]
    private static partial Regex SentenceBoundary();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(Kinetic + Relation + Potential + "|" + Potential + Relation + Kinetic, Options)]
    private static partial Regex EnergyEquality();

    [GeneratedRegex(@"^\s*\(?(?:" + Kinetic + Relation + Potential + "|" + Potential + Relation + Kinetic + @")\)?[.!]?\s*$", Options)]
    private static partial Regex CategoricalEquality();

    [GeneratedRegex(@"\b(?:nu se (?:poate|știe)|nu putem|nu rezultă|nu demonstrează|nu deducem)\b", Options)]
    private static partial Regex Withheld();

    [GeneratedRegex(@"\b(?:dacă|presupun\p{L}*|ipotetic\p{L}*|nu se (?:poate|știe)|nu putem|nu rezultă|nu demonstrează|nu deducem|nu este (?:adevărat|corect))\b", Options)]
    private static partial Regex Qualified();

    [GeneratedRegex(@"\bnu\s+(?:este|depinde|crește)\b", Options)]
    private static partial Regex Negated();

    [GeneratedRegex(@"\b(?:proba|fișa|cazul|observația)\s+[\p{L}\d]+", Options)]
    private static partial Regex ObservationLabels();

    [GeneratedRegex(Potential + @"\s*=\s*m\s*[·×*]?\s*g\s*[·×*]?\s*h\b", Options)]
    private static partial Regex PotentialFormula();

    [GeneratedRegex(@"\bg\s*(?:≈|=)\s*9[.,]8\d{0,3}\s*m\s*/\s*s(?:²|\^2)", Options)]
    private static partial Regex GravityConstant();

    [GeneratedRegex(Kinetic + @"\s*=\s*m\s*[·×*]?\s*v\s*(?:²|\^\s*2)\s*/\s*2\b", Options)]
    private static partial Regex KineticFormula();

    [GeneratedRegex(Kinetic + @"\s*=\s*(?<mass>" + Number + @")\s*kg\s*[·×*]\s*\(\s*(?<speed>" + Number +
        @")\s*m\s*/\s*s\s*\)\s*(?:²|\^\s*2)\s*/\s*2\s*=\s*(?<result>" + Number + @")\s*J\b", Options)]
    private static partial Regex KineticCalculation();

    [GeneratedRegex(Kinetic + @"\s*=\s*(?<result>" + Number + @")\s*J\b", Options)]
    private static partial Regex KineticResult();

    [GeneratedRegex(@"\bm\s*=\s*(?<mass>" + Number + @")\s*kg\b|\bmas[ăa]\s+(?:este\s+|de\s+)?(?<mass>" + Number + @")\s*kg\b", Options)]
    private static partial Regex Mass();

    [GeneratedRegex(@"\bv\s*=\s*(?<speed>" + Number + @")\s*m/s\b|\bvitez[aă]\s+(?:este\s+|de\s+)?(?<speed>" + Number + @")\s*m/s\b", Options)]
    private static partial Regex Speed();

    [GeneratedRegex(Kinetic + @"[^.!?;]{0,80}(?:pătrat(?:ul)?\s+vitezei|pătratic\s+de\s+vitez[ăa])", Options)]
    private static partial Regex Quadratic();

    [GeneratedRegex(Kinetic + @"[^.!?;]{0,55}(?:depinde\s+liniar\s+de\s+vitez[ăa]|(?:este\s+)?proporțional\p{L}*\s+cu\s+viteza)\b", Options)]
    private static partial Regex Linear();
}
