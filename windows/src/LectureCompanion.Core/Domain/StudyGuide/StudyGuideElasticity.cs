using System.Globalization;
using System.Text.RegularExpressions;

namespace LectureCompanion.Core.Domain.StudyGuide;

/// <summary>Recognizes explicit price-elasticity calculations over paired percentage changes.</summary>
public static class StudyGuideElasticity
{
    private const string Number = @"[+\-−]?\d{1,9}(?:[.,]\d{1,8})?";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Topic = new(@"elasticitat\p{L}*[-\s]*(?:preț|(?:a\s+)?cerer)|Δ\s*Q\s*%\s*/\s*Δ\s*P", Options);
    private static readonly Regex Formula = new(@"Δ\s*Q\s*%?\s*/\s*Δ\s*P\s*%?", Options);
    private static readonly Regex Price = Change(@"preț\p{L}*");
    private static readonly Regex Quantity = Change(@"cantit(?:at|ăț)\p{L}*(?:\s+cerut\p{L}*)?");
    private static readonly Regex SentenceBreak = new(@"[.!?](?=\s|$)", Options);
    private static readonly Regex ObservationId = new(@"\bfișa\s+(?:de control\s+)?(?<id>[A-Z])\b", RegexOptions.CultureInvariant);
    private static readonly Regex MissingQuantity = new(@"variația cantității[^.!?]{0,40}(?:nu (?:a fost|este)|lipsește|necunoscut)", Options);
    private static readonly Regex LatexRatio = new(@"\\frac\s*\{\s*(" + Number + @"\s*%?)\s*\}\s*\{\s*(" + Number + @"\s*%?)\s*\}", Options);
    private static readonly Regex Ratio = new(@"(?<![\w.,|/\-−])(?:E\s*=\s*)?\(?\s*(?<q>" + Number +
        @")\s*(?<qUnit>%)?\s*\)?\s*/\s*\(?\s*(?<p>" + Number + @")\s*(?<pUnit>%)?\s*\)?\s*=\s*(?<e>" + Number +
        @")(?![\d,]|\.\d)(?<unit>\s*(?:%|m/s\b|kg\b|J\b|m\b))?", Options);
    private static readonly Regex Value = new(@"(?<![\w|])(?:E\s*=|elasticitatea\s+(?:este|de))\s*(?<e>" + Number +
        @")(?![\d,]|\.\d|\s*%?\s*/)(?<unit>\s*(?:%|m/s\b|kg\b|J\b|m\b))?", Options);
    private static readonly Regex Magnitude = new(@"\|\s*E\s*\|\s*=\s*(?<e>" + Number + @")(?![\d,]|\.\d)", Options);
    private static readonly Regex Class = new(@"(?<!dacă )(?:cererea\s+(?:este\s+)?(?:considerată\s+)?|(?:clasificat\p{L}*\s+ca|cerere|reprezintă\s+elasticitatea)\s+)(?<label>inelastică|elastică|unitară)\b", Options);
    private static readonly Regex SameSignNegative = new(@"(?:ambele|cele două)\s+(?:schimbări|variații)\p{L}*\s+sunt\s+(?:pozitive|negative)[^.;]{0,100}elasticitatea\s+este\s+negativă", Options);
    private static readonly Regex NearZeroUnitary = new(@"ΔP\s*%?\s*≈\s*0[^.;]{0,100}elasticitatea[^.;]{0,40}unitară", Options);
    private static readonly Regex DirectProportional = new(@"prețul și cantitatea sunt direct proporționale", Options);
    private static readonly Regex MagnitudeSign = new(@"magnitudinea[^.;]{0,60}(?:este negativă|valoare negativă)", Options);

    public const string HypothesisMarker = "valoare ipotetică pentru exemplificare";

    public sealed record Observation(decimal Price, decimal? Quantity)
    {
        public decimal? Result => Price == 0 ? null : Quantity / Price;
    }

    public static bool IsTopic(string text) => Topic.IsMatch(text);
    public static bool StatesFormula(string text) => Formula.IsMatch(text);

    public static Observation? ReadObservation(string text)
    {
        var prices = Price.Matches(text);
        var quantities = Quantity.Matches(text);
        if (prices.Count != 1)
            return null;
        if (quantities.Count == 1 && !MissingQuantity.IsMatch(text))
        {
            var start = Math.Min(prices[0].Index, quantities[0].Index);
            var end = Math.Max(prices[0].Index, quantities[0].Index);
            if (SentenceBreak.IsMatch(text[start..end]) ||
                ObservationId.Matches(text).Select(match => match.Groups["id"].Value).Distinct().Skip(1).Any())
                return null;
            return new(SignedChange(prices[0]), SignedChange(quantities[0]));
        }
        return quantities.Count == 0 && MissingQuantity.IsMatch(text) ? new(SignedChange(prices[0]), null) : null;
    }

    // Only the two inputs in a single fragment form an observation. Never pair inputs across sources.
    public static bool UsesObservation(string text, Observation observation)
    {
        if (Ratios(text).Any(match => observation.Quantity == Read(match, "q") && observation.Price == Read(match, "p")))
            return true;
        return ReadObservation(text) == observation;
    }

    public static bool HasResult(string text, Observation observation)
    {
        if (observation.Result is not { } expected)
            return false;
        return Ratios(text).Concat(Value.Matches(Normalize(text)).Cast<Match>())
            .Any(match => Rounded(expected, match.Groups["e"].Value));
    }

    public static string? Check(string text, IReadOnlyCollection<Observation> observations, bool elasticityContext, bool requireEvidence = false)
    {
        text = Normalize(text);
        var ratios = Ratios(text).ToArray();
        var values = Value.Matches(text);
        var marked = text.Contains(HypothesisMarker, StringComparison.OrdinalIgnoreCase);
        var observation = observations.Count == 1 ? observations.Single() : null;
        if (!elasticityContext && !IsTopic(text))
            return null;

        if (SameSignNegative.IsMatch(text) || NearZeroUnitary.IsMatch(text) || MagnitudeSign.IsMatch(text) ||
            observation?.Result < 0 && DirectProportional.IsMatch(text))
            return "elasticity_rule";

        var stated = SentenceBreak.Split(text).Select(ReadObservation).OfType<Observation>()
            .Where(item => item.Quantity is not null).Distinct().Take(2).ToArray();
        decimal? expected = null;
        foreach (var ratio in ratios)
        {
            var q = Read(ratio, "q");
            var p = Read(ratio, "p");
            if (p == 0 || ratio.Groups["qUnit"].Success != ratio.Groups["pUnit"].Success ||
                !Rounded(q / p, ratio.Groups["e"].Value) || ratio.Groups["unit"].Success)
                return "elasticity_arithmetic_or_unit";
            if (observation is not null && (!marked || observation.Quantity is decimal sourceQuantity &&
                Math.Abs(sourceQuantity) == Math.Abs(q) && Math.Abs(observation.Price) == Math.Abs(p)) &&
                (observation.Quantity != q || observation.Price != p))
                return "elasticity_source_operands";
            if (stated.Length == 1 && (stated[0].Quantity != q || stated[0].Price != p))
                return "elasticity_stated_operands";
            expected = q / p;
        }

        if (ratios.Length > 1)
            return requireEvidence && !marked ? "elasticity_ambiguous_calculation" : null;
        if (expected is null && !marked)
            expected = observation?.Result;
        if (observations.Any(item => item.Result is null) && (values.Count > 0 || ratios.Length > 0))
            return "elasticity_undetermined";
        foreach (Match value in values)
            if (value.Groups["unit"].Success || expected is decimal e && !Rounded(e, value.Groups["e"].Value))
                return "elasticity_value_or_unit";
        if (expected is null && values.Count == 1)
            expected = Read(values[0], "e");
        foreach (Match magnitude in Magnitude.Matches(text))
            if (Read(magnitude, "e") < 0 || expected is decimal e && !Rounded(Math.Abs(e), magnitude.Groups["e"].Value))
                return "elasticity_magnitude";
        if (expected is decimal result && (ratios.Length > 0 || values.Count > 0))
            foreach (Match label in Class.Matches(text))
                if (!label.Groups["label"].Value.Equals(Classify(result), StringComparison.OrdinalIgnoreCase))
                    return "elasticity_classification";
        return requireEvidence && !marked && observations.Count != 1 && (ratios.Length > 0 || values.Count > 0)
            ? "elasticity_missing_source_operands" : null;
    }

    public static string Classify(decimal value) => Math.Abs(value) switch
    {
        > 1 => "elastică", < 1 => "inelastică", _ => "unitară"
    };

    private static IEnumerable<Match> Ratios(string text) => Ratio.Matches(Normalize(text)).Cast<Match>();
    private static string Normalize(string text) => LatexRatio.Replace(text.Replace(@"\%", "%").Replace("÷", "/").Replace("$", ""), "($1)/($2)");
    private static Regex Change(string label) => new(@"\b(?:(?<direction>creștere|scădere)(?:a|\s+a)\s+" + label +
        @"\s+(?:de|cu)|" + label + @"\s+(?<direction>crește|scade)\s+cu)\s*(?<amount>" + Number + @")\s*%", Options);
    private static decimal SignedChange(Match match) => match.Groups["direction"].Value.StartsWith("sc", StringComparison.OrdinalIgnoreCase)
        ? -Math.Abs(Read(match, "amount")) : Math.Abs(Read(match, "amount"));
    private static decimal Read(Match match, string name) => Parse(match.Groups[name].Value);
    private static decimal Parse(string literal) => decimal.Parse(literal.Replace('−', '-').Replace(',', '.'), CultureInfo.InvariantCulture);
    private static bool Rounded(decimal expected, string literal)
    {
        var actual = Parse(literal);
        var sep = literal.IndexOfAny(['.', ',']);
        return actual == expected || sep >= 0 && Math.Sign(actual) == Math.Sign(expected) &&
            decimal.Round(expected, literal.Length - sep - 1, MidpointRounding.AwayFromZero) == actual;
    }
}
