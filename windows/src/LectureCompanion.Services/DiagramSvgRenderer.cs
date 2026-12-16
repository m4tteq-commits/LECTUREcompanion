using System.Globalization;
using System.Text;
using System.Xml.Linq;
using LectureCompanion.Core.Domain.StudyGuide;

namespace LectureCompanion.Services;

/// <summary>Builds a bounded SVG from a canonical graph. No input SVG, resources or executable elements are accepted.</summary>
internal static class DiagramSvgRenderer
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private const int Width = 480;
    private const int BoxWidth = 94;
    private const int BoxHeight = 48;

    internal static string? Render(StudyGuideDiagram diagram)
    {
        if (diagram.Nodes.Length is < 2 or > 20 || diagram.Edges.Length is < 1 or > 30 ||
            diagram.Nodes.Any(node => node.Label.Length is < 1 or > 120) ||
            diagram.Nodes.Select(node => node.Id).Distinct(StringComparer.Ordinal).Count() != diagram.Nodes.Length)
            return null;

        var ring = diagram.Kind is StudyGuideDiagramKind.Cycle or StudyGuideDiagramKind.ConceptMap &&
            diagram.Nodes.Length <= 7 && diagram.Nodes.Length >= 3;
        var columns = Math.Min(4, diagram.Nodes.Length);
        var height = ring ? 265 : ((diagram.Nodes.Length + columns - 1) / columns) * 88;
        var positions = diagram.Nodes.Select((node, index) =>
        {
            var angle = -Math.PI / 2 + index * Math.Tau / diagram.Nodes.Length;
            var center = ring
                ? new Point(Width / 2d + 165 * Math.Cos(angle), height / 2d + 90 * Math.Sin(angle))
                : new Point((index % columns + .5) * Width / columns, 44 + index / columns * 88);
            return (node, center, index);
        }).ToArray();
        var indexById = positions.ToDictionary(item => item.node.Id, item => item, StringComparer.Ordinal);
        // Parallel edges or self-edges need routing not represented by this compact layout.
        if (diagram.Edges.Any(edge => !indexById.ContainsKey(edge.From) || !indexById.ContainsKey(edge.To) ||
                                      edge.From == edge.To) ||
            diagram.Edges.Select(edge => (edge.From, edge.To)).Distinct().Count() != diagram.Edges.Length)
            return null;

        var root = new XElement(Svg + "svg", A("width", Width), A("height", height), new XAttribute("viewBox", $"0 0 {Width} {height}"));
        foreach (var edge in diagram.Edges)
        {
            var from = indexById[edge.From].center;
            var to = indexById[edge.To].center;
            var dx = to.X - from.X;
            var dy = to.Y - from.Y;
            var factor = Math.Min((BoxWidth / 2d + 3) / Math.Abs(dx), (BoxHeight / 2d + 3) / Math.Abs(dy));
            var exit = new Point(from.X + dx * factor, from.Y + dy * factor);
            var entry = new Point(to.X - dx * factor, to.Y - dy * factor);
            root.Add(new XElement(Svg + "line", A("x1", exit.X), A("y1", exit.Y), A("x2", entry.X), A("y2", entry.Y),
                new XAttribute("stroke", "#385675"), new XAttribute("stroke-width", "1.5")));
            var length = Math.Sqrt(dx * dx + dy * dy);
            var ux = dx / length;
            var uy = dy / length;
            var arrow = new[] { entry, new Point(entry.X - 8 * ux - 4 * uy, entry.Y - 8 * uy + 4 * ux),
                new Point(entry.X - 8 * ux + 4 * uy, entry.Y - 8 * uy - 4 * ux) };
            root.Add(new XElement(Svg + "polygon",
                new XAttribute("points", string.Join(" ", arrow.Select(point => $"{N(point.X)},{N(point.Y)}"))),
                new XAttribute("fill", "#385675")));
        }

        foreach (var (node, center, index) in positions)
        {
            root.Add(new XElement(Svg + "rect", A("x", center.X - BoxWidth / 2d), A("y", center.Y - BoxHeight / 2d),
                A("width", BoxWidth), A("height", BoxHeight), A("rx", 7), new XAttribute("fill", "#EAF1F8"),
                new XAttribute("stroke", "#385675")));
            var label = node.Label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var lines = new List<string>();
            foreach (var word in label)
            {
                if (lines.Count == 0 || lines[^1].Length + word.Length + 1 > 13)
                    lines.Add(word.Length > 13 ? string.Concat(word.EnumerateRunes().Take(9)) + "…" : word);
                else
                    lines[^1] += " " + word;
            }
            if (lines.Count > 2)
                lines[1] = string.Concat(lines[1].EnumerateRunes().Take(10)) + "…";
            AddText(center.X, center.Y - 10, (index + 1).ToString(CultureInfo.InvariantCulture), 9);
            foreach (var (line, row) in lines.Take(2).Select((line, row) => (line, row)))
                AddText(center.X, center.Y + 3 + row * 12, line, 10);
        }

        return root.ToString(SaveOptions.DisableFormatting);

        void AddText(double x, double y, string value, int size) =>
            root.Add(new XElement(Svg + "text", A("x", x), A("y", y), A("font-size", size),
                new XAttribute("font-family", "Arial"), new XAttribute("text-anchor", "middle"),
                new XAttribute("fill", "#142B40"), value));
    }

    private static XAttribute A(string name, double value) => new(name, N(value));
    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private readonly record struct Point(double X, double Y);
}
