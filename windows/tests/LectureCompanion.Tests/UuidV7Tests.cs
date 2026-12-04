using LectureCompanion.Core.Domain;
using Xunit;

namespace LectureCompanion.Tests;

public class UuidV7Tests
{
    [Fact]
    public void Generated_id_has_version_7_and_rfc4122_variant()
    {
        var id = UuidV7.NewId();

        Assert.Equal(36, id.Length);
        Assert.Equal('7', id[14]);
        Assert.Contains(id[19], new[] { '8', '9', 'a', 'b' });
    }

    [Fact]
    public void Ids_with_increasing_timestamps_sort_lexicographically()
    {
        var baseMillis = DateTimeOffset.Parse("2026-11-24T10:00:00Z").ToUnixTimeMilliseconds();

        var first = UuidV7.NewId(baseMillis);
        var second = UuidV7.NewId(baseMillis + 1_000);

        Assert.True(string.CompareOrdinal(first, second) < 0);
    }
}
