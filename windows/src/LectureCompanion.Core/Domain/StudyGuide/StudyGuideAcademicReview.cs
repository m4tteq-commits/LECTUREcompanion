using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LectureCompanion.Core.Domain.StudyGuide;

public sealed record StudyGuideAcademicFinding(string Path, string Reason, bool BlocksApproval);

public sealed record StudyGuideAcademicAssessment(string DocumentSha256, ImmutableArray<StudyGuideAcademicFinding> Findings)
{
    public ImmutableArray<StudyGuideClaimAssessment> Claims { get; init; } = [];
    public bool CanApprove => Findings.All(finding => !finding.BlocksApproval);
}

/// <summary>Conservative checks over the saved document and its original frozen sources.</summary>
public sealed record StudyGuideSourceDisagreement(string Label, string Unit,
    ImmutableArray<string> Values, ImmutableArray<string> Aliases);

public static partial class StudyGuideAcademicReview
{
    private static readonly string[] ClaimFields =
        ["text", "term", "definition", "plainText", "conditions", "variables", "meaning", "unit", "explanation",
         "context", "steps", "result", "rows", "altText", "nodes", "edges"];
    private const string Number = @"[+\-−]?\d{1,12}(?:[.,]\d{1,8})?";
    private static readonly RegexOptions PatternOptions = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    public static IEnumerable<StudyGuideSourceDisagreement> FindSourceDisagreements(IEnumerable<StudyGuideSourceFragment> fragments)
    {
        var measurements = fragments.SelectMany(fragment => NamedMeasurement().Matches(fragment.Text).Concat(ReportedVolume().Matches(fragment.Text))
            .Select(match => (Label: match.Groups["label"].Value.ToUpperInvariant(), Unit: match.Groups["unit"].Value,
                Literal: match.Groups["amount"].Value, Number: ReadNumber(match, "amount"), fragment.Alias,
                fragment.Reference.SourceId)));
        foreach (var group in measurements.GroupBy(item => (item.Label, item.Unit)))
        {
            if (group.Select(item => item.SourceId).Distinct(StringComparer.Ordinal).Count() < 2 ||
                group.Select(item => item.Number).Distinct().Count() < 2)
                continue;
            yield return new(group.Key.Label, group.Key.Unit,
                group.DistinctBy(item => item.Number).Select(item => item.Literal).ToImmutableArray(),
                group.Select(item => item.Alias).Distinct(StringComparer.Ordinal).Take(12).ToImmutableArray());
        }
    }

    public static StudyGuideAcademicAssessment Assess(ValidatedStudyGuide validation, StudyGuideSourceSnapshot snapshot,
        bool tablesRequested = true)
    {
        if (validation.Document.SourceSnapshotHash != snapshot.Sha256)
            throw new InvalidDataException("Evaluarea academică cere snapshot-ul documentului.");
        var sources = snapshot.Fragments.ToDictionary(fragment => fragment.Alias,
            fragment => Normalize(fragment.Text), StringComparer.Ordinal);
        var hasElasticitySource = snapshot.Fragments.Any(fragment => StudyGuideElasticity.IsTopic(fragment.Text));
        var observations = snapshot.Fragments.Select(fragment => (fragment.Alias, Value: StudyGuideElasticity.ReadObservation(fragment.Text)))
            .Where(item => item.Value is not null).ToDictionary(item => item.Alias, item => item.Value!, StringComparer.Ordinal);
        var findings = ImmutableArray.CreateBuilder<StudyGuideAcademicFinding>();
        var claims = ImmutableArray.CreateBuilder<StudyGuideClaimAssessment>();
        var grounding = new StudyGuideClaimGrounding.Review(snapshot);
        var wire = validation.Persistence.Wire;
        foreach (var item in wire.EnumerateObject())
            Inspect(item.Value, "/" + item.Name, []);
        if (tablesRequested)
        {
            var represented = validation.Document.Tables.SelectMany(table => table.Provenance.ReferenceIds)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var fragment in snapshot.Fragments.Where(fragment => !represented.Contains(fragment.Reference.Id) &&
                         (MeasurementPair().Matches(sources[fragment.Alias]).Count >= 2 || StructuredTable().IsMatch(fragment.Text))))
                findings.Add(new("/tables", $"{fragment.Alias} conține măsurători comparabile sau un tabel fără reprezentare tabelară. " +
                    "Confirmă că datele importante apar integral în suport.", false));
        }

        var disagreements = FindSourceDisagreements(snapshot.Fragments).ToArray();
        foreach (var disagreement in disagreements)
        {
            var labelled = wire.GetProperty("uncertain").EnumerateArray().Any(item =>
            {
                var text = Normalize(item.GetProperty("text").GetString()!);
                return text.Contains(disagreement.Label, StringComparison.OrdinalIgnoreCase) &&
                    disagreement.Values.All(value => ContainsClaim(text, $"{value} {disagreement.Unit}")) &&
                    item.TryGetProperty("sourceAliases", out var linked) &&
                    disagreement.Aliases.All(alias => linked.EnumerateArray().Any(entry => entry.GetString() == alias));
            });
            labelled = labelled || HasLinkedCalibrationUncertainty(wire, disagreement, disagreements, sources);
            findings.Add(new("/uncertain", $"Sursele indică valori diferite pentru proba {disagreement.Label}. " +
                "Păstrează valorile și marchează neconcordanța fără să presupui că observațiile sunt comparabile.", !labelled));
        }

        var serialized = Encoding.UTF8.GetBytes(StudyGuideContract.Serialize(validation));
        return new(Convert.ToHexStringLower(SHA256.HashData(serialized)), findings.Distinct().ToImmutableArray())
        {
            Claims = claims.ToImmutable(),
        };

        void Inspect(JsonElement element, string path, string[] parentAliases)
        {
            if (path == "/uncertain")
            {
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    if (Normalize(item.GetProperty("text").GetString()!).Equals("ce lipsește", StringComparison.OrdinalIgnoreCase) ||
                        Normalize(item.GetProperty("reason").GetString()!).Equals("de ce materialul nu ajunge", StringComparison.OrdinalIgnoreCase))
                        findings.Add(new($"{path}/{index}", "Înlocuiește textul demonstrativ cu incertitudinea și motivul concret.", true));
                    index++;
                }
                return;
            }
            if (element.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var child in element.EnumerateArray())
                    Inspect(child, path + "/" + index++, parentAliases);
                return;
            }
            if (element.ValueKind == JsonValueKind.String)
            {
                CheckCalculation(element.GetString()!, path, parentAliases);
                if (path.StartsWith("/executiveSummary/", StringComparison.Ordinal) ||
                    path.StartsWith("/learningObjectives/", StringComparison.Ordinal) ||
                    path.StartsWith("/conclusions/", StringComparison.Ordinal) ||
                    path.StartsWith("/glossary/", StringComparison.Ordinal) ||
                    path.EndsWith("/intro", StringComparison.Ordinal))
                    findings.Add(new(path, "Rezumat sau obiectiv generat. Verifică fidelitatea față de material.", false));
                return;
            }
            if (element.ValueKind != JsonValueKind.Object)
                return;
            var aliases = element.TryGetProperty("sourceAliases", out var array)
                ? array.EnumerateArray().Select(alias => alias.GetString()!).ToArray() : parentAliases;
            var origin = element.TryGetProperty("origin", out var tag) ? tag.GetString() : null;
            if (origin is "ai" or "course")
            {
                var values = aliases.Where(observations.ContainsKey).Select(alias => observations[alias]).Distinct().ToArray();
                var text = string.Join(" ", ClaimFields.Where(field => element.TryGetProperty(field, out _))
                    .SelectMany(field => Claims(element.GetProperty(field))));
                var elasticityContext = hasElasticitySource && text.Contains("elasticitat", StringComparison.OrdinalIgnoreCase) ||
                    values.Length > 0 || aliases.Any(alias =>
                    sources.TryGetValue(alias, out var sourceText) && StudyGuideElasticity.IsTopic(sourceText));
                if (StudyGuideElasticity.Check(text, values, elasticityContext, requireEvidence: origin == "ai") is { } problem)
                    findings.Add(new(path, $"Verifică calculul elasticității și operanzii din sursele citate ({problem}).", true));
            }
            if (origin == "course")
            {
                var claims = ClaimFields.Where(field => element.TryGetProperty(field, out _))
                    .SelectMany(field => Claims(element.GetProperty(field))).ToArray();
                if (claims.Length == 0 || claims.Any(claim =>
                        !aliases.Any(alias => sources.TryGetValue(alias, out var text) && ContainsClaim(text, claim))))
                    findings.Add(new(path, "Cel puțin o afirmație marcată «Din curs» nu apare în sursele citate.", true));
                if (element.TryGetProperty("text", out var textNode) && textNode.GetString() is { } excerpt &&
                    excerpt.Length >= 90 && aliases.Any(alias => sources.TryGetValue(alias, out var source) &&
                        IsInteriorExcerpt(source, excerpt)))
                    findings.Add(new(path, "Fragmentul se încheie în interiorul unei fraze. Verifică sensul în context.", false));
            }
            else if (origin == "ai")
            {
                var field = element.TryGetProperty("text", out _) ? "text" : "plainText";
                if (element.TryGetProperty(field, out var claimText) && claimText.ValueKind == JsonValueKind.String)
                {
                    foreach (var claim in grounding.Inspect(path + "/" + field, claimText.GetString()!, aliases))
                    {
                        claims.Add(claim);
                        if (claim.BlocksApproval)
                            findings.Add(new(claim.Path, claim.Reason + " Pasaj: " + claim.Claim, true));
                    }
                }
                findings.Add(new(path, "Explicație AI. Verifică afirmațiile, concluziile și relevanța citărilor.", false));
            }

            foreach (var child in element.EnumerateObject())
                if (child.Name is not ("sourceAliases" or "id" or "type" or "origin" or "from" or "to" or "kind"))
                    Inspect(child.Value, path + "/" + child.Name, aliases);
        }

        void CheckCalculation(string text, string path, string[] aliases)
        {
            foreach (var error in ArithmeticErrors(text))
                findings.Add(new(path, error, true));

            var cited = aliases.Where(sources.ContainsKey).Select(alias => sources[alias]).ToArray();
            if (NegativeMagnitude().IsMatch(text))
                findings.Add(new(path, "O valoare absolută nu poate fi negativă.", true));
            if (KineticTopic().IsMatch(text) && Regex.IsMatch(text, @"\b(?:impact|creștere|dependență)\s+exponențial\p{L}*", PatternOptions))
                findings.Add(new(path, "Energia cinetică depinde pătratic de viteză la masă constantă.", true));
            if (HasWrongMedianRule(text))
                findings.Add(new(path, "Mediana unui număr impar de valori este valoarea centrală. Media a două valori se aplică unui număr par.", true));

            if (PositionAsVelocity().IsMatch(text) && cited.Any(source => PositionAndVelocity().IsMatch(source)))
                findings.Add(new(path, "Explicația atribuie poziției s(t) rezultatul exprimat în m/s.", true));
            var comparison = KineticComparison().Match(text);
            var mass = cited.Select(source => KineticMass().Match(source)).FirstOrDefault(match => match.Success);
            if (comparison.Success && mass is not null && KineticTopic().IsMatch(text))
            {
                var v0 = ReadNumber(comparison, "v0");
                var v1 = ReadNumber(comparison, "v1");
                var factor = ReadNumber(mass, "mass") / 2;
                if (factor * v0 * v0 != ReadNumber(comparison, "e0") || factor * v1 * v1 != ReadNumber(comparison, "e1"))
                    findings.Add(new(path, "Comparația energiilor cinetice nu respectă m·v²/2 pentru masa și vitezele citate.", true));
            }
        }
    }

    private static bool HasLinkedCalibrationUncertainty(JsonElement wire, StudyGuideSourceDisagreement disagreement,
        StudyGuideSourceDisagreement[] disagreements, IReadOnlyDictionary<string, string> sources)
    {
        if (!disagreement.Aliases.All(alias => MissingCalibrationInSource().IsMatch(sources[alias])))
            return false;

        var requiredAliases = disagreement.Aliases.ToHashSet(StringComparer.Ordinal);
        bool SameSources(JsonElement node) => node.TryGetProperty("sourceAliases", out var linked) &&
            requiredAliases.SetEquals(linked.EnumerateArray().Select(alias => alias.GetString()!));

        // When several samples share the same sources, a generic note could refer to a different sample.
        var sample = @"\bprob[aă]\s+" + Regex.Escape(disagreement.Label) + @"\b";
        var unique = disagreements.Count(item => requiredAliases.SetEquals(item.Aliases)) == 1;
        if (!wire.GetProperty("uncertain").EnumerateArray().Any(item =>
            SameSources(item) &&
            MissingCalibrationInNote().IsMatch(Normalize(item.GetProperty("text").GetString()!)) &&
            !Normalize(item.GetProperty("reason").GetString()!).Equals("de ce materialul nu ajunge", StringComparison.OrdinalIgnoreCase) &&
            (unique || Regex.IsMatch(Normalize(item.GetProperty("text").GetString()!), sample, PatternOptions))))
            return false;

        var expected = disagreement.Values.Select(value => $"{value} {disagreement.Unit}").ToHashSet(StringComparer.Ordinal);
        return wire.GetProperty("chapters").EnumerateArray()
            .SelectMany(chapter => chapter.GetProperty("blocks").EnumerateArray())
            .Any(block => block.GetProperty("type").GetString() == "paragraph" && SameSources(block) &&
                UnresolvedMeasurement().Matches(Normalize(block.GetProperty("text").GetString()!)).Any(match =>
                    match.Groups["sample"].Value.Equals(disagreement.Label, StringComparison.OrdinalIgnoreCase) &&
                    expected.SetEquals(MeasurementAlternatives().Split(match.Groups["alternatives"].Value))));
    }

    [GeneratedRegex(@"\bnu există (?:informații|date) de calibrare\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MissingCalibrationInSource();

    [GeneratedRegex(@"\blipsesc (?:informațiile|datele) de calibrare\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MissingCalibrationInNote();

    [GeneratedRegex(@"\bnu se poate determina care dintre (?:cele două )?valori\s*\((?<alternatives>[^()]{1,120})\)\s+reprezintă rezultatul corect pentru prob[aă]\s+(?<sample>[\p{L}\d]{1,6})\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex UnresolvedMeasurement();

    [GeneratedRegex(@"\s*(?:/|\bsau\b)\s*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MeasurementAlternatives();

    public static IEnumerable<string> ArithmeticErrors(string text)
    {
        foreach (Match match in MeanArithmetic().Matches(text))
        {
            var expected = (ReadNumber(match, "a") + ReadNumber(match, "b")) / 2;
            if (!MatchesRoundedResult(expected, ReadNumber(match, "result"), match.Groups["result"].Value))
                yield return $"Media celor două valori nu corespunde calculului: {match.Value.Trim()}.";
        }
        foreach (Match match in Arithmetic().Matches(text))
        {
            var a = ReadNumber(match, "a");
            var b = ReadNumber(match, "b");
            var actual = ReadNumber(match, "result");
            var op = match.Groups["op"].Value;
            var divisionByZero = b == 0 && op is "/" or "÷";
            var expected = op switch
            {
                "+" => a + b, "-" or "−" => a - b, "*" or "×" => a * b,
                _ => divisionByZero ? 0 : a / b
            };
            if (divisionByZero || !MatchesRoundedResult(expected, actual, match.Groups["result"].Value))
                yield return $"Calcul incompatibil: {match.Value.Trim()}.";
        }
    }

    private static bool MatchesRoundedResult(decimal expected, decimal actual, string literal)
    {
        if (expected == actual)
            return true;
        var separator = literal.IndexOfAny(['.', ',']);
        return separator >= 0 && decimal.Round(expected, literal.Length - separator - 1, MidpointRounding.AwayFromZero) == actual;
    }

    private static decimal ReadNumber(Match match, string field) =>
        decimal.Parse(match.Groups[field].Value.Replace(',', '.').Replace('−', '-'), CultureInfo.InvariantCulture);

    private static bool ContainsClaim(string source, string claim)
    {
        var normalized = Normalize(claim);
        return normalized.Length > 0 && Regex.IsMatch(source,
            @"(?<![\p{L}\d])" + Regex.Escape(normalized) + @"(?![\p{L}\d])", RegexOptions.CultureInvariant);
    }

    private static bool IsInteriorExcerpt(string source, string excerpt)
    {
        var normalized = Normalize(excerpt);
        var start = source.IndexOf(normalized, StringComparison.Ordinal);
        var end = start + normalized.Length;
        return start >= 0 && end < source.Length && !".!?;".Contains(normalized[^1]) &&
            source[end] == ' ' && end + 1 < source.Length && char.IsLower(source[end + 1]);
    }

    private static string Normalize(string value) => Whitespace().Replace(value.Normalize(), " ").Trim();

    private static IEnumerable<string> Claims(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? [] : [value.GetString()!],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Claims),
        JsonValueKind.Object => value.EnumerateObject().Where(field => field.Name is "label" or "meaning" or "symbol" or "unit")
            .SelectMany(field => Claims(field.Value)),
        _ => []
    };

    // Match complete, simple equalities, not a suffix of a longer expression or an approximate assertion.
    private static readonly Regex ArithmeticPattern = new(
        @"(?<![\w.,*/×÷+\-−^(])(?<!\d\s)(?<![*/×÷+\-−^]\s)(?<a>" + Number +
        @")\s*(?<op>[-−+*/×÷])\s*(?<b>" + Number + @")\s*=\s*(?<result>" + Number +
        @")(?![\w,*/×÷+−^])(?!(?:\.\d|\s*[-−+*/×÷^=]))", PatternOptions);
    private static Regex Arithmetic() => ArithmeticPattern;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\bîn valoare absolută\b[^.!?]{0,80}\bpoate fi pozitiv[ă]?(?:\s*\([^)]{0,55}\))?\s+sau negativ[ă]?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NegativeMagnitude();

    [GeneratedRegex(@"\bimpar\b[^.!?;]{0,80}\bmedian\p{L}*[^.!?;]{0,45}\bmedia\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OddMedianRule();

    [GeneratedRegex(@"\bmedian\p{L}*[^.!?]{0,40}\bimpar\p{L}*[^.!?]{0,35}\(\s*\d+\s*\+\s*\d+\s*\)\s*/\s*2", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WrongOddMedian();

    public static bool HasWrongMedianRule(string text) =>
        OddMedianRule().IsMatch(text) || WrongOddMedian().IsMatch(text) || MedianOddSeries().IsMatch(text);

    [GeneratedRegex(@"\(\s*(?<a>" + Number + @")\s*\+\s*(?<b>" + Number + @")\s*\)\s*/\s*2\s*=\s*(?<result>" + Number + @")(?![\d,]|\.\d|\s*[-−+*/×÷^=])", RegexOptions.CultureInvariant)]
    private static partial Regex MeanArithmetic();

    [GeneratedRegex(@"\bseri[ae]\s+\d+(?:,\s*\d+){2}(?:(?:,\s*\d+){2})*(?![,\d])[^.!?]{0,180}\bmediana\s+(?:este(?:\s+calculată\s+ca)?|se calculează ca)\s+media\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MedianOddSeries();

    [GeneratedRegex(@"\bs\s*\(\s*t\s*\)\s*=\s*\d+(?:[.,]\d+)?\s*m/s\b", RegexOptions.CultureInvariant)]
    private static partial Regex PositionAsVelocity();

    [GeneratedRegex(@"\bs\s*\(\s*t\s*\)\s*=.*\bv\s*\(\s*t\s*\)\s*=", RegexOptions.CultureInvariant)]
    private static partial Regex PositionAndVelocity();

    [GeneratedRegex(@"\bcorp\s+de\s+(?<mass>\d+(?:[.,]\d+)?)\s+kg\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KineticMass();

    [GeneratedRegex(@"\benergi\p{L}*\s+cinetic\p{L}*\b|\bdublarea vitezei\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KineticTopic();

    [GeneratedRegex(@"(?<v1>\d+(?:[.,]\d+)?)\s*m/s\s+în\s+loc\s+de\s+(?<v0>\d+(?:[.,]\d+)?)\s*m/s\)?[^()]{0,120}\((?<e0>\d+(?:[.,]\d+)?)\s*J\s+înlocuit\s+cu\s+(?<e1>\d+(?:[.,]\d+)?)\s*J\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KineticComparison();

    [GeneratedRegex(@"\bprob[aăei]+\s+(?<label>[\p{Lu}\d]{1,6})[^.!?\d]{0,60}\b(?:a măsurat|are|a fost)\s+(?<amount>" + Number + @")\s+(?<unit>J|V|A|Ω|W|kg|m|s|Pa|mol)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex NamedMeasurement();

    [GeneratedRegex(@"\bprob[aă]\s+(?<label>[\p{Lu}\d]{1,6})[^.!?]{0,110}\bfișa\s+[\p{Lu}\d]+\s+raportează\s+(?<amount>" + Number + @")\s+(?<unit>mL)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ReportedVolume();

    [GeneratedRegex(@"\b(?:proba|valoarea|măsurarea)\s+[\p{L}\d]+\s+(?:are|este)\s+(?:[\p{L}]+\s+){0,3}(?:de\s+)?\d+(?:[.,]\d+)?\s+[\p{L}Ω]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MeasurementPair();

    [GeneratedRegex(@"(?:\|[^|\n]+){3,}|\t[^\r\n]+\t", RegexOptions.CultureInvariant)]
    private static partial Regex StructuredTable();
}
