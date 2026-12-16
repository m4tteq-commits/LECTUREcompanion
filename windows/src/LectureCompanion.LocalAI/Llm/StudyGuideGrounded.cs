using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.LocalAI.Llm;

/// <summary>Copies explicit definitions and equation notation from frozen fragments.</summary>
internal static partial class StudyGuideGrounded
{
    internal static IEnumerable<(string Field, JsonObject Value)> Extract(string alias, string source)
    {
        foreach (Match match in Equation().Matches(source))
        {
            var symbol = match.Groups["symbol"].Value;
            var right = match.Groups["right"].Value.TrimEnd();
            // The deliberately narrow pattern requires actual mathematical notation, not arbitrary "=" expressions.
            if (right.Length == 0 || !right.Any(character => char.IsDigit(character) || "+−×*/^²³√∩|".Contains(character)) &&
                !SymbolProduct().IsMatch(right))
                continue;
            var expression = match.Value.TrimEnd();
            if (char.IsDigit(expression[^1]) &&
                MeasurementUnit().Match(source, match.Index + expression.Length) is { Success: true } unit)
                expression += unit.Value;
            yield return ("formulas", new JsonObject
            {
                ["name"] = symbol, ["latex"] = expression, ["plainText"] = expression,
                ["variables"] = new JsonArray(), ["origin"] = "course",
                ["sourceAliases"] = new JsonArray(JsonValue.Create(alias))
            });
        }

        foreach (Match match in Definition().Matches(source))
        {
            var term = match.Groups["term"].Value;
            var definition = match.Groups["description"].Value;
            yield return ("definitions", new JsonObject
            {
                ["term"] = term, ["definition"] = definition, ["origin"] = "course",
                ["sourceAliases"] = new JsonArray(JsonValue.Create(alias))
            });
        }
    }

    internal static JsonObject? ExplicitExample(string alias, string source)
    {
        var match = MedianExample().Match(source);
        if (!match.Success)
            match = Example().Match(source);
        if (!match.Success)
            return null;
        return new JsonObject
        {
            ["title"] = "Exemplu din material",
            ["explanation"] = match.Value.Trim(),
            ["origin"] = "course",
            ["sourceAliases"] = new JsonArray(JsonValue.Create(alias))
        };
    }

    [GeneratedRegex(@"(?:\A|(?<=[.!?])\s+)(?:Exemplu(?: practic| de laborator)?\s*:\s*|Un exemplu(?: practic| de laborator)?\s+|În laborator,\s+|De exemplu,\s+)[^\r\n!?]{12,500}",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Example();

    [GeneratedRegex(@"Seria impară [^.\r\n]{5,150}mediana [^.\r\n]{1,60}\.\s+Seria pară [^.\r\n]{5,150}mediana [^.\r\n]{1,60}\.", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MedianExample();

    [GeneratedRegex(@"(?<![\p{L}\p{N}_])(?<symbol>[\p{L}][\p{L}\p{N}_]{0,14}(?:\([A-Za-z|∩]{1,8}\))?)[ \t]*=[ \t]*(?<right>(?:\d+(?:[.,]\d+)?|P\([A-Za-z|∩]{1,8}\)|[A-Za-zΔΩ√][²³₀-₉]?(?![\p{L}])|[()+−×*/^²³\-][ \t]*|[ \t]){1,90})",
        RegexOptions.CultureInvariant)]
    private static partial Regex Equation();

    [GeneratedRegex(@"\G[ \t]+(?:mol/L|km/h|m/s²|m/s|kg|mol|Pa|Hz|J|V|A|Ω|W|m|s|L)(?![\p{L}\d/²³])",
        RegexOptions.CultureInvariant)]
    private static partial Regex MeasurementUnit();

    [GeneratedRegex(@"^[A-Z](?:[ \t]+[A-Z])+$", RegexOptions.CultureInvariant)]
    private static partial Regex SymbolProduct();

    internal static JsonObject ElasticityExample(string alias, string formulaAlias, StudyGuideElasticity.Observation observation)
    {
        static string Number(decimal value) => (value < 0 ? "−" : value > 0 ? "+" : "") +
            Math.Abs(value).ToString("0.########", CultureInfo.GetCultureInfo("ro-RO"));
        var result = observation.Result!.Value;
        var signed = Number(result);
        var magnitude = Number(Math.Abs(result)).TrimStart('+');
        var signExplanation = result < 0 ? "Semnul negativ arată variații în sensuri opuse." :
            result > 0 ? "Semnul pozitiv arată variații în același sens." : "Cantitatea nu s-a modificat.";
        var classification = StudyGuideElasticity.Classify(result);
        var threshold = Math.Abs(result) switch { > 1 => "> 1", < 1 => "< 1", _ => "= 1" };
        var equals = decimal.Parse(signed.Replace('−', '-'), CultureInfo.GetCultureInfo("ro-RO")) == result ? "=" : "≈";
        return new JsonObject
        {
            ["title"] = "Elasticitatea cererii din datele cursului",
            ["context"] = "Calcul din procentele de variație citate.",
            ["steps"] = new JsonArray(JsonValue.Create("Pentru ΔP% diferit de zero, E = ΔQ% / ΔP%."),
                JsonValue.Create($"E = ({Number(observation.Quantity!.Value)}%) / ({Number(observation.Price)}%) {equals} {signed}.")),
            ["result"] = $"E {equals} {signed}.",
            ["explanation"] = $"{signExplanation} Modulul {magnitude} {threshold}, deci cererea este {classification}. Rezultatul este fără unitate.",
            ["origin"] = "ai",
            ["sourceAliases"] = Cells(new[] { alias, formulaAlias }.Distinct(StringComparer.Ordinal))
        };
    }

    // Preserve values verbatim when a source contains a complete pipe table or comparable measurements.
    internal static JsonObject? ExplicitTable(string alias, string source)
    {
        var lines = source.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith('|') && line.EndsWith('|'))
            .Select(line => line[1..^1].Split('|').Select(cell => cell.Trim()).ToArray()).ToArray();
        if (lines.Length is >= 3 and <= 42 && lines[0].Length is >= 2 and <= 8 &&
            lines[0].All(cell => cell.Length is > 0 and <= 100) &&
            lines[1].Length == lines[0].Length && lines[1].All(cell => cell.Length >= 3 && cell.All(ch => ch is '-' or ':')) &&
            lines.Skip(2).All(row => row.Length == lines[0].Length && row.All(cell => cell.Length <= 500)))
            return Table(lines[0], lines.Skip(2));

        var inline = InlineTable().Match(source);
        if (inline.Success)
        {
            var columns = inline.Groups["columns"].Value.Split('|', StringSplitOptions.TrimEntries);
            var rows = inline.Groups["rows"].Value.Split(';', StringSplitOptions.TrimEntries)
                .Select(row => row.Split('|', StringSplitOptions.TrimEntries)).ToArray();
            if (columns.Length is >= 2 and <= 8 && columns.All(cell => cell.Length is > 0 and <= 100) &&
                rows.Length is >= 2 and <= 40 && rows.All(row => row.Length == columns.Length &&
                    row.All(cell => cell.Length is > 0 and <= 100)))
                return Table(columns, rows);
        }

        var matches = Measurement().Matches(source);
        if (matches.Count is >= 2 and <= 40 &&
            matches.Select(match => match.Groups["unit"].Value).Distinct(StringComparer.Ordinal).Count() == 1)
            return Table(["Probă", "Valoare"], matches.Select(match => new[] { match.Groups["label"].Value,
                match.Groups["value"].Value }));
        return null;

        JsonObject Table(string[] columns, IEnumerable<string[]> rows) => new()
        {
            ["title"] = "Date din material", ["columns"] = Cells(columns),
            ["rows"] = new JsonArray(rows.Select(row => (JsonNode?)Cells(row)).ToArray()),
            ["origin"] = "course", ["sourceAliases"] = new JsonArray(JsonValue.Create(alias))
        };
    }

    private static JsonArray Cells(IEnumerable<string> cells) =>
        new(cells.Select(cell => (JsonNode?)JsonValue.Create(cell)).ToArray());

    [GeneratedRegex(@"\b(?<label>Proba\s+[\p{L}\d]{1,8})\s+are\s+(?:[\p{L}]+\s+){0,3}(?:de\s+)?(?<value>\d+(?:[.,]\d+)?\s+(?<unit>J|V|A|Ω|W|kg|m|s|Pa|mol))\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Measurement();

    [GeneratedRegex(@"Coloane\s*:\s*(?<columns>[^.\r\n]{3,240})\.\s*Rândurile sunt\s+(?<rows>[^.\r\n]{3,600})\.", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex InlineTable();

    [GeneratedRegex(@"(?:\A|(?<=[.!?])\s+)(?<description>(?<term>[\p{L}][\p{L}\p{N} -]{1,38}?) (?:se definește ca|desemnează|descrie) [^\r\n.!?]{8,160}[.!?]?)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Definition();
}
