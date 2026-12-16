using System.Security.Cryptography;
using LectureCompanion.Core.Domain;
using LectureCompanion.Core.Infrastructure;
using LectureCompanion.LocalAI;
using LectureCompanion.LocalAI.Hardware;
using LectureCompanion.LocalAI.Jobs;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LectureCompanion.Tests;

[CollectionDefinition("LocalAI credential environment", DisableParallelization = true)]
public sealed class LocalAiCredentialEnvironment;

[Collection("LocalAI credential environment")]
public sealed class CrossPlatformLocalAiTests
{
    [Fact]
    public async Task Windows_dpapi_key_survives_reopen_and_is_read_by_the_client()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var root = new TestPaths();
        var ai = new AiPaths(Path.Combine(root.RootDirectory, "Știință"));
        ai.EnsureDirectories();
        var key = EngineKey.GetOrCreate(ai);
        var original = File.ReadAllBytes(ai.EngineKeyFile);
        var settings = new MemorySettingsService(new AppSettings { AiRootDirectory = ai.Root });
        using var host = new LocalAiEngineHost(root, settings);

        Assert.True(Equal(key, await host.ReadKeyAsync()));
        Assert.True(Equal(key, EngineKey.GetOrCreate(ai)));
        Assert.True(original.AsSpan().SequenceEqual(File.ReadAllBytes(ai.EngineKeyFile)));
    }

    [Fact]
    public async Task Linux_client_and_engine_resolve_the_same_private_credential()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var root = new TestPaths();
        var ai = new AiPaths(Path.Combine(root.RootDirectory, "Știință"));
        ai.EnsureDirectories();
        var path = Path.Combine(ai.Root, "credential");
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        WritePrivate(path, key + "\r\n");
        var previous = Environment.GetEnvironmentVariable(LocalAiKeys.CredentialFileVariable);
        try
        {
            Environment.SetEnvironmentVariable(LocalAiKeys.CredentialFileVariable, path);
            using var host = new LocalAiEngineHost(root,
                new MemorySettingsService(new AppSettings { AiRootDirectory = ai.Root }));
            Assert.True(Equal(key, EngineKey.GetOrCreate(ai)));
            Assert.True(Equal(key, await host.ReadKeyAsync()));
            Assert.False(File.Exists(ai.EngineKeyFile));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.OtherRead);
            Assert.Null(await host.ReadKeyAsync());
        }
        finally
        {
            Environment.SetEnvironmentVariable(LocalAiKeys.CredentialFileVariable, previous);
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("malformed")]
    [InlineData("permissions")]
    [InlineData("symlink")]
    [InlineData("directory-symlink")]
    public void Linux_rejects_bad_credentials_without_creating_an_engine_key(string scenario)
    {
        if (!OperatingSystem.IsLinux()) return;
        using var root = new TestPaths();
        var ai = new AiPaths(Path.Combine(root.RootDirectory, "privat"));
        ai.EnsureDirectories();
        var credential = Path.Combine(ai.Root, "cred");
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        if (scenario == "malformed")
            WritePrivate(credential, key + "x");
        if (scenario == "permissions")
        {
            WritePrivate(credential, key);
            File.SetUnixFileMode(credential, UnixFileMode.UserRead | UnixFileMode.GroupRead);
        }
        if (scenario == "symlink")
        {
            var other = Path.Combine(ai.Root, "other");
            WritePrivate(other, key);
            File.CreateSymbolicLink(credential, other);
        }
        if (scenario == "directory-symlink")
        {
            WritePrivate(credential, key);
            var alias = Path.Combine(root.RootDirectory, "alias");
            Directory.CreateSymbolicLink(alias, ai.Root);
            credential = Path.Combine(alias, "cred");
        }

        Assert.ThrowsAny<Exception>(() => new LinuxLocalAiKeyProvider(credential).GetForEngine(ai.Root));
        Assert.False(File.Exists(ai.EngineKeyFile));
    }

    [Fact]
    public void Linux_model_paths_preserve_unicode_and_reject_case_swapped_roots_and_links()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var root = new TestPaths();
        var ai = new AiPaths(Path.Combine(root.RootDirectory, "Știință"));
        ai.EnsureDirectories();
        var valid = Path.Combine(ai.ModelsDirectory, "Țară.gguf");
        var differentCase = Path.Combine(ai.ModelsDirectory, "țară.gguf");
        File.WriteAllText(valid, "A");
        File.WriteAllText(differentCase, "B");
        Assert.Equal("A", File.ReadAllText(valid));
        Assert.Equal("B", File.ReadAllText(differentCase));
        Assert.True(ai.IsInsideModels(valid));
        Assert.False(ai.IsInsideModels(Path.Combine(ai.ModelsDirectory, "..", "outside")));
        Assert.False(ai.IsInsideModels(Path.Combine(ai.Root, "MODELS", "model")));
        var alias = Path.Combine(ai.ModelsDirectory, "alias");
        Directory.CreateSymbolicLink(alias, root.RootDirectory);
        Assert.False(ai.IsInsideModels(Path.Combine(alias, "nonexistent.gguf")));
        var broken = Path.Combine(ai.ModelsDirectory, "broken.gguf");
        File.CreateSymbolicLink(broken, Path.Combine(root.RootDirectory, "does-not-exist"));
        Assert.False(ai.IsInsideModels(broken));
    }

    [Fact]
    public void Local_database_reopens_with_wal_and_persists_the_queue()
    {
        using var root = new TestPaths();
        var ai = new AiPaths(Path.Combine(root.RootDirectory, "date-Știință"));
        ai.EnsureDirectories();
        var first = new AiJobStore(ai);
        var id = first.Enqueue(AiJobKinds.Lesson, null, null, new { synthetic = true });
        var reopened = new AiJobStore(ai);
        Assert.NotNull(reopened.Get(id));
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ai.JobsDatabase }.ToString());
        c.Open();
        using var command = c.CreateCommand();
        command.CommandText = "PRAGMA journal_mode";
        Assert.Equal("wal", command.ExecuteScalar());
        if (OperatingSystem.IsLinux())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(ai.JobsDatabase));
    }

    [Fact]
    public void Linux_hardware_uses_effective_cgroup_ancestor_limits()
    {
        var files = new Dictionary<string, string>
        {
            ["/proc/meminfo"] = "MemTotal: 1048576 kB\nMemAvailable: 524288 kB",
            ["/proc/self/cgroup"] = "0::/slice/service",
            ["/proc/self/mountinfo"] = "0 0 0:1 / /sys/fs/cgroup rw - cgroup2 cgroup rw",
            ["/sys/fs/cgroup/slice/service/memory.max"] = "max",
            ["/sys/fs/cgroup/slice/memory.max"] = "268435456",
            ["/sys/fs/cgroup/slice/memory.current"] = "67108864",
            ["/sys/fs/cgroup/slice/cpu.max"] = "140000 100000",
            ["/proc/self/status"] = "Cpus_allowed_list: 1-3",
            ["/proc/cpuinfo"] = "processor: 0\nmodel name: ignored\nphysical id: 0\ncore id: 0\n\n" +
                "processor: 1\nmodel name: test\nphysical id: 0\ncore id: 1\n\n" +
                "processor: 2\nphysical id: 0\ncore id: 1\n\nprocessor: 3\nphysical id: 0\ncore id: 2"
        };
        string? Read(string name) => files.GetValueOrDefault(name);
        Assert.Equal((268435456L, 201326592L), LinuxHardware.Memory(Read));
        Assert.Equal(("test", 2, 2), LinuxHardware.Cpu(Read, 16));
    }

    [Fact]
    public void Linux_cuda_demands_native_backend_and_driver()
    {
        using var root = new TestPaths();
        Directory.CreateDirectory(root.RootDirectory);
        var binary = Path.Combine(root.RootDirectory, "libggml-cuda.so");
        File.WriteAllText(binary, "fixture");
        Assert.False(LinuxHardware.CudaAvailable(() => false, [binary], _ => true));
        Assert.False(LinuxHardware.CudaAvailable(() => true, [binary], name => name != binary));
        Assert.False(LinuxHardware.CudaAvailable(() => true, [binary], name => name != "libcuda.so.1"));
        Assert.True(LinuxHardware.CudaAvailable(() => true, [binary], _ => true));
    }

    private static void WritePrivate(string path, string value)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
        using var writer = new StreamWriter(stream);
        writer.Write(value);
    }

    private static bool Equal(string expected, string? actual) =>
        actual is not null && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected), System.Text.Encoding.UTF8.GetBytes(actual));
}
