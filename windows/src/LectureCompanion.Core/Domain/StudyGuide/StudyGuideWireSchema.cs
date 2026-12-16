using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LectureCompanion.Core.Domain.StudyGuide;

public enum StudyGuideValidationStage { Coverage, JsonSyntax, WireSchema, Domain, Persistence }

public sealed record StudyGuideValidationIssue(StudyGuideValidationStage Stage, string Path, string Code);

/// <summary>Evaluates the embedded v2 schema's vocabulary. New keywords fail at load rather than being ignored.</summary>
internal static class StudyGuideWireSchema
{
    private static readonly JsonElement Definition = Load();
    private const string ResourceName = "LectureCompanion.Core.StudyGuideV2.schema.json";

    public static StudyGuideValidationIssue? Validate(JsonElement value) => Evaluate(value, Definition, "$");

    private static JsonElement Load()
    {
        using var stream = typeof(StudyGuideWireSchema).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The Study Guide v2 schema resource is missing.");
        using var document = JsonDocument.Parse(stream);
        var schema = document.RootElement.Clone();
        if (schema.GetProperty("$schema").GetString() != "https://json-schema.org/draft/2020-12/schema")
            throw new InvalidOperationException("Unexpected Study Guide schema dialect.");
        CheckSchema(schema, schema);
        return schema;
    }

    private static void CheckSchema(JsonElement schema, JsonElement root)
    {
        foreach (var keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "$schema": case "$id": case "title": case "description": case "type": case "required":
                case "additionalProperties": case "minItems": case "maxItems": case "uniqueItems":
                case "minLength": case "maxLength": case "const": case "enum": case "minimum": case "maximum":
                    break;
                case "pattern":
                    _ = new Regex(keyword.Value.GetString()!, RegexOptions.CultureInvariant);
                    break;
                case "$ref":
                    _ = ResolveReference(root, keyword.Value);
                    break;
                case "properties": case "$defs":
                    foreach (var child in keyword.Value.EnumerateObject())
                        CheckSchema(child.Value, root);
                    break;
                case "oneOf":
                    foreach (var child in keyword.Value.EnumerateArray())
                        CheckSchema(child, root);
                    break;
                case "items":
                    CheckSchema(keyword.Value, root);
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported embedded schema keyword: {keyword.Name}");
            }
        }
        if (schema.TryGetProperty("type", out var type) &&
            type.GetString() is not ("object" or "array" or "string" or "integer"))
            throw new InvalidOperationException("Unsupported embedded schema type.");
        if (schema.TryGetProperty("additionalProperties", out var extra) &&
            extra.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidOperationException("Schema-valued additionalProperties is unsupported.");
    }

    private static JsonElement ResolveReference(JsonElement root, JsonElement reference)
    {
        var pointer = reference.GetString()!;
        const string prefix = "#/$defs/";
        if (!pointer.StartsWith(prefix, StringComparison.Ordinal) || pointer[prefix.Length..].Contains('/'))
            throw new InvalidOperationException("Study Guide schema references must name a local definition.");
        return root.GetProperty("$defs").GetProperty(pointer[prefix.Length..]);
    }

    private static StudyGuideValidationIssue? Evaluate(JsonElement value, JsonElement schema, string path)
    {
        if (schema.TryGetProperty("$ref", out var reference) &&
            Evaluate(value, ResolveReference(Definition, reference), path) is { } invalidReference)
            return invalidReference;
        if (schema.TryGetProperty("oneOf", out var alternatives) &&
            alternatives.EnumerateArray().Count(alternative => Evaluate(value, alternative, path) is null) != 1)
            return Issue(path, "oneOf");
        if (schema.TryGetProperty("type", out var type) && !MatchesType(value, type.GetString()!))
            return Issue(path, "type");
        var issue = value.ValueKind switch
        {
            JsonValueKind.Object => EvaluateObject(value, schema, path),
            JsonValueKind.Array => EvaluateArray(value, schema, path),
            JsonValueKind.String => EvaluateString(value, schema, path),
            JsonValueKind.Number => EvaluateNumber(value, schema, path),
            _ => null
        };
        if (issue is not null)
            return issue;

        if (schema.TryGetProperty("const", out var constant) && !JsonElement.DeepEquals(value, constant))
            return Issue(path, "const");
        if (schema.TryGetProperty("enum", out var choices) &&
            !choices.EnumerateArray().Any(choice => JsonElement.DeepEquals(value, choice)))
            return Issue(path, "enum");
        return null;
    }

    private static bool MatchesType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number &&
            value.TryGetDecimal(out var number) && decimal.Truncate(number) == number &&
            JsonElement.DeepEquals(value, JsonSerializer.SerializeToElement(number)),
        _ => throw new InvalidOperationException("Unsupported embedded schema type.")
    };

    private static StudyGuideValidationIssue? EvaluateObject(JsonElement value, JsonElement schema, string path)
    {
        if (schema.TryGetProperty("required", out var required))
            foreach (var name in required.EnumerateArray())
                if (!value.TryGetProperty(name.GetString()!, out _))
                    return Issue($"{path}.{name.GetString()}", "required");

        var hasProperties = schema.TryGetProperty("properties", out var properties);
        var strict = schema.TryGetProperty("additionalProperties", out var extra) && !extra.GetBoolean();
        foreach (var member in value.EnumerateObject())
        {
            string name;
            try
            {
                name = member.Name;
            }
            catch (InvalidOperationException)
            {
                return Issue(path, "invalid_unicode");
            }

            if (hasProperties && properties.TryGetProperty(name, out var propertySchema))
            {
                if (Evaluate(member.Value, propertySchema, $"{path}.{name}") is { } issue)
                    return issue;
            }
            else if (strict)
                return Issue(path, "additionalProperties");
        }

        return null;
    }

    private static StudyGuideValidationIssue? EvaluateArray(JsonElement value, JsonElement schema, string path)
    {
        var count = value.GetArrayLength();
        if (schema.TryGetProperty("minItems", out var min) && count < min.GetInt32())
            return Issue(path, "minItems");
        if (schema.TryGetProperty("maxItems", out var max) && count > max.GetInt32())
            return Issue(path, "maxItems");

        if (schema.TryGetProperty("items", out var itemSchema))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
                if (Evaluate(item, itemSchema, $"{path}[{index++}]") is { } issue)
                    return issue;
        }

        if (schema.TryGetProperty("uniqueItems", out var unique) && unique.GetBoolean())
        {
            var set = new List<JsonElement>();
            foreach (var item in value.EnumerateArray())
            {
                if (set.Any(previous => JsonElement.DeepEquals(previous, item)))
                    return Issue(path, "uniqueItems");
                set.Add(item);
            }
        }

        return null;
    }

    private static StudyGuideValidationIssue? EvaluateString(JsonElement element, JsonElement schema, string path)
    {
        string value;
        try
        {
            value = element.GetString()!;
        }
        catch (InvalidOperationException)
        {
            return Issue(path, "invalid_unicode");
        }

        var length = value.EnumerateRunes().Count();
        if (schema.TryGetProperty("minLength", out var min) && length < min.GetInt32())
            return Issue(path, "minLength");
        if (schema.TryGetProperty("maxLength", out var max) && length > max.GetInt32())
            return Issue(path, "maxLength");
        if (schema.TryGetProperty("pattern", out var pattern) &&
            !Regex.IsMatch(value, pattern.GetString()!, RegexOptions.CultureInvariant))
            return Issue(path, "pattern");
        return null;
    }

    private static StudyGuideValidationIssue? EvaluateNumber(JsonElement value, JsonElement schema, string path)
    {
        if (schema.TryGetProperty("minimum", out var min) &&
            (!value.TryGetDecimal(out var lower) || lower < min.GetDecimal()))
            return Issue(path, "minimum");
        if (schema.TryGetProperty("maximum", out var max) &&
            (!value.TryGetDecimal(out var upper) || upper > max.GetDecimal()))
            return Issue(path, "maximum");
        return null;
    }

    private static StudyGuideValidationIssue Issue(string path, string code) =>
        new(StudyGuideValidationStage.WireSchema, path, code);
}
