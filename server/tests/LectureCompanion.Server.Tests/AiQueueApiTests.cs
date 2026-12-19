using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Server.Data;
using LectureCompanion.Server.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Xunit;

namespace LectureCompanion.Server.Tests;

public sealed class AiQueueApiTests
{
    private const string Jobs = "/api/v1/ai/jobs";
    private const string HostJobs = "/api/v1/ai/host/jobs";

    [Fact]
    public async Task Share_recipient_preview_checks_host_course_and_grants_without_creating_a_share()
    {
        using var fixture = new QueueFactory();
        using var host = fixture.Device("laptop");
        using var phone = fixture.Device("android-a");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        var root = $"/api/v1/ai/documents/{Guid.NewGuid():D}";
        var url = root + "/share-recipients?courseId=course-a&lectureId=lecture-a";
        await Expect(phone.GetAsync(url), HttpStatusCode.Forbidden);
        await Expect(host.GetAsync(root + "/share-recipients?courseId=course-a&lectureId=lecture-b"), HttpStatusCode.NotFound);
        var response = await Read<JsonElement>(await Expect(host.GetAsync(url), HttpStatusCode.OK));
        Assert.Equal("course-a", response.GetProperty("course_id").GetString());
        var list = response.GetProperty("recipients").EnumerateArray().ToArray();
        Assert.True(list.Single(d => d.GetProperty("id").GetString() == "android-a").GetProperty("eligible").GetBoolean());
        Assert.False(list.Single(d => d.GetProperty("id").GetString() == "android-b").GetProperty("has_course_grant").GetBoolean());
        await Expect(host.GetAsync(root + "/host/versions"), HttpStatusCode.NotFound);

        await Expect(admin.DeleteAsync("/api/v1/admin/ai/courses/course-a/devices/android-a"), HttpStatusCode.NoContent);
        await Expect(host.PutAsJsonAsync(root + "/share", new
        {
            recipient_id = "android-a", course_id = "course-a", lecture_id = "lecture-a",
        }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Studio_share_and_chunk_transfer_resume_after_restart_without_changing_recipient()
    {
        using var fixture = new QueueFactory();
        using var host = fixture.Device("laptop");
        using var owner = fixture.Device("android-a");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        var id = Guid.NewGuid();
        var version = Guid.NewGuid();
        var root = $"/api/v1/ai/documents/{id}";
        var share = new { recipient_id = "android-a", course_id = "course-a", lecture_id = "lecture-a" };
        await Expect(host.PutAsJsonAsync(root + "/share", share), HttpStatusCode.NotFound);
        await Grant(admin);
        await Expect(host.PutAsJsonAsync(root + "/share", share), HttpStatusCode.NoContent);
        await Expect(host.PutAsJsonAsync(root + "/share", share), HttpStatusCode.NoContent);
        using var grantOther = await admin.PutAsync("/api/v1/admin/ai/courses/course-a/devices/android-b", null);
        Assert.True(grantOther.IsSuccessStatusCode);
        await Expect(host.PutAsJsonAsync(root + "/share", share with { recipient_id = "android-b" }), HttpStatusCode.Conflict);

        var pdf = "%PDF-1.7"u8.ToArray();
        var hash = Convert.ToHexStringLower(SHA256.HashData(pdf));
        var payload = JsonSerializer.Serialize(new
        {
            contractVersion = 1, documentId = id, jobId = id, courseId = "course-a", lectureId = "lecture-a",
            snapshotSha256 = hash, snapshot = new { sha256 = hash }, document = new { }, assessment = new { },
            fields = Array.Empty<object>(), academicStatus = "approved", canPrint = true, pdf = new { sha256 = hash, bytes = pdf.Length },
        });
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { version_id = version, payload, sha256 = Secrets.Sha256Hex(payload), pdf_sha256 = hash, pdf });
        var route = $"{root}/host/transfers/{version}";
        var begin = new { length = bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
        await Expect(host.PutAsJsonAsync(route, begin), HttpStatusCode.OK);
        await Expect(host.PutAsync(route + "/chunks/8", new ByteArrayContent(bytes[8..])), HttpStatusCode.Conflict);
        await Expect(host.PutAsync(route + "/chunks/0", new ByteArrayContent(bytes[..8])), HttpStatusCode.OK);
        await Expect(host.PutAsync(route + "/chunks/0", new ByteArrayContent(bytes[..8])), HttpStatusCode.OK);
        await Expect(host.PutAsync(route + "/chunks/0", new ByteArrayContent(new byte[8])), HttpStatusCode.Conflict);
        await Expect(host.PostAsync(route + "/complete", null), HttpStatusCode.Conflict);
        await Expect(owner.GetAsync($"{root}/versions/{version}"), HttpStatusCode.NotFound);

        using var restarted = fixture.WithWebHostBuilder(_ => { });
        using var resumed = restarted.CreateClient();
        Authorize(resumed, "laptop");
        var position = await Read<JsonElement>(await Expect(resumed.PutAsJsonAsync(route, begin), HttpStatusCode.OK));
        Assert.Equal(8, position.GetProperty("offset").GetInt32());
        await Expect(admin.DeleteAsync("/api/v1/admin/ai/courses/course-a/devices/android-a"), HttpStatusCode.NoContent);
        await Expect(resumed.PutAsync(route + "/chunks/8", new ByteArrayContent(bytes[8..])), HttpStatusCode.NotFound);
        await Grant(admin);
        await Expect(resumed.PutAsync(route + "/chunks/8", new ByteArrayContent(bytes[8..])), HttpStatusCode.OK);
        await Expect(resumed.PostAsync(route + "/complete", null), HttpStatusCode.OK);
        await Expect(resumed.PostAsync(route + "/complete", null), HttpStatusCode.OK);
        var versions = await owner.GetFromJsonAsync<JsonElement>(root + "/versions");
        Assert.Equal(1, versions.GetArrayLength());
        Assert.Equal(pdf, await owner.GetByteArrayAsync($"{root}/versions/{version}/pdf"));
    }

    [Fact]
    public async Task Studio_versions_preserve_conflicts_and_protect_approval_pdf_and_course_access()
    {
        using var fixture = new QueueFactory();
        using var owner = fixture.Device("android-a");
        using var other = fixture.Device("android-b");
        using var host = fixture.Device("laptop");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        var job = await Submit(owner, Request());
        var lease = await Claim(host);
        var hash = await Upload(host, "draft result");
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "running", 5)), HttpStatusCode.OK);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "uploading", 99)), HttpStatusCode.OK);
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, hash, 12)), HttpStatusCode.OK);

        var uri = $"/api/v1/ai/documents/{job.JobId}";
        var doc = new { contractVersion = 1, documentId = job.JobId, jobId = job.JobId, courseId = "course-a", lectureId = "lecture-a" };
        var body = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(doc))!.AsObject();
        body["snapshotSha256"] = hash;
        body["snapshot"] = new System.Text.Json.Nodes.JsonObject { ["sha256"] = hash };
        body["document"] = new System.Text.Json.Nodes.JsonObject();
        body["assessment"] = new System.Text.Json.Nodes.JsonObject();
        body["fields"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"key":"title"}]""");
        body["academicStatus"] = "blocked";
        body["canPrint"] = false;
        body["pdf"] = null;
        var first = Guid.NewGuid();
        var packet = new { version_id = first, parent_id = (Guid?)null, payload = body.ToJsonString(), sha256 = Secrets.Sha256Hex(body.ToJsonString()) };
        await Expect(host.PutAsJsonAsync(uri + "/host", packet with { sha256 = new string('0', 64) }), HttpStatusCode.BadRequest);
        await Expect(host.PutAsJsonAsync(uri + "/host", packet), HttpStatusCode.OK);
        await Expect(host.PutAsJsonAsync(uri + "/host", packet), HttpStatusCode.OK);
        await Expect(other.GetAsync(uri + "/versions"), HttpStatusCode.NotFound);
        await Expect(owner.GetAsync(uri + $"/versions/{first}/pdf"), HttpStatusCode.NotFound);

        var pdf = "%PDF-1.7"u8.ToArray();
        var pdfHash = Convert.ToHexStringLower(SHA256.HashData(pdf));
        body["academicStatus"] = "approved";
        body["canPrint"] = true;
        body["pdf"] = new System.Text.Json.Nodes.JsonObject { ["sha256"] = pdfHash, ["bytes"] = pdf.Length };
        var approved = Guid.NewGuid();
        var approval = new { version_id = approved, parent_id = first, payload = body.ToJsonString(),
            sha256 = Secrets.Sha256Hex(body.ToJsonString()), pdf_sha256 = pdfHash, pdf };
        await Expect(host.PutAsJsonAsync(uri + "/host", approval), HttpStatusCode.OK);
        Assert.Equal(pdf, await owner.GetByteArrayAsync(uri + $"/versions/{approved}/pdf"));

        var edit = JsonSerializer.Serialize(new { doc.contractVersion, doc.documentId, doc.jobId, doc.courseId, doc.lectureId,
            edits = new[] { new { key = "title", value = "Titlu editat" } } });
        var forkId = Guid.NewGuid();
        var fork = new { version_id = forkId, parent_id = first, payload = edit, sha256 = Secrets.Sha256Hex(edit) };
        var conflict = await Read<JsonElement>(await Expect(owner.PutAsJsonAsync(uri + "/edit", fork), HttpStatusCode.OK));
        Assert.True(conflict.GetProperty("conflict").GetBoolean());
        await Expect(owner.GetAsync(uri + $"/versions/{forkId}/pdf"), HttpStatusCode.NotFound);
        var resolve = System.Text.Json.Nodes.JsonNode.Parse(edit)!.AsObject();
        resolve["resolveAgainst"] = approved;
        var resolved = await Read<JsonElement>(await Expect(owner.PutAsJsonAsync(uri + "/edit", new
        {
            version_id = Guid.NewGuid(), parent_id = forkId, payload = resolve.ToJsonString(), sha256 = Secrets.Sha256Hex(resolve.ToJsonString()),
        }), HttpStatusCode.OK));
        Assert.False(resolved.GetProperty("conflict").GetBoolean());
        Assert.Equal(4, resolved.GetProperty("revision").GetInt32());
        await Expect(owner.PutAsJsonAsync(uri + "/host", approval), HttpStatusCode.Forbidden);
        await Expect(admin.DeleteAsync("/api/v1/admin/ai/courses/course-a/devices/android-a"), HttpStatusCode.NoContent);
        await Expect(owner.GetAsync(uri + $"/versions/{approved}/pdf"), HttpStatusCode.NotFound);
        await Expect(owner.GetAsync(uri + "/versions"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_a_granted_android_device_can_submit_and_only_the_owner_can_read_or_cancel()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var other = fixture.Device("android-b");
        using var host = fixture.Device("laptop");
        using var legacy = fixture.Device("legacy");
        using var anonymous = fixture.CreateClient();
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();

        var request = Request();
        anonymous.DefaultRequestHeaders.Add("X-Protocol-Version", "1");
        await Expect(anonymous.PostAsJsonAsync(Jobs, request, ServerJson.Options), HttpStatusCode.Unauthorized);
        await Expect(legacy.PostAsJsonAsync(Jobs, request, ServerJson.Options), HttpStatusCode.Forbidden);
        await Expect(android.PostAsJsonAsync(Jobs, request, ServerJson.Options), HttpStatusCode.Forbidden);
        await Expect(android.PutAsync("/api/v1/admin/ai/courses/course-a/devices/android-a", null), HttpStatusCode.Unauthorized);

        await Grant(admin);
        await Grant(admin);
        await Expect(android.PostAsJsonAsync(Jobs, request with { CourseId = "course-b", LectureId = "lecture-b" },
            ServerJson.Options), HttpStatusCode.Forbidden);
        var job = await Submit(android, request);
        Assert.Equal("queued", job.State);
        Assert.Equal(job.JobId, (await Read<AiQueueView>(await Expect(
            android.PostAsJsonAsync(Jobs, request, ServerJson.Options), HttpStatusCode.OK))).JobId);
        await Expect(android.PostAsJsonAsync(Jobs, request with { Options = new(IncludeTables: false) },
            ServerJson.Options), HttpStatusCode.Conflict);

        await Expect(other.GetAsync($"{Jobs}/{job.JobId}"), HttpStatusCode.NotFound);
        await Expect(other.PostAsync($"{Jobs}/{job.JobId}/cancel", null), HttpStatusCode.NotFound);
        await Expect(host.GetAsync($"{Jobs}/{job.JobId}"), HttpStatusCode.Forbidden);
        await Expect(android.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.Forbidden);

        await Expect(admin.DeleteAsync("/api/v1/admin/ai/courses/course-a/devices/android-a"), HttpStatusCode.NoContent);
        await Expect(android.GetAsync($"{Jobs}/{job.JobId}"), HttpStatusCode.NotFound);
        await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Submission_checks_lecture_ownership_revision_attachment_hash_and_payload_shape()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);

        var request = Request();
        foreach (var invalid in new[]
        {
            request with { LectureId = "lecture-b" },
            request with { LectureRevision = 2 },
            request with { Sources = [new("note", "note-b", 1)] },
            request with { Sources = [new("note", "note-a", 99)] },
            request with { Sources = [new("note", "deleted-note", 1)] },
            request with { Sources = [new("recording_segment", "segment-a", 1, new string('b', 64))] },
            request with { Sources = [new("recording_segment", "segment-a", 1, new string('a', 64))] },
        })
            await Expect(android.PostAsJsonAsync(Jobs, invalid, ServerJson.Options), HttpStatusCode.Conflict);

        var withExtra = JsonSerializer.Serialize(request, ServerJson.Options).Insert(1, "\"source_url\":\"https://example.test\",");
        await Expect(android.PostAsync(Jobs, new StringContent(withExtra, Encoding.UTF8, "application/json")),
            HttpStatusCode.BadRequest);

        var sha = await Upload(android, "synthetic input");
        await fixture.AddSegment(sha);
        var queued = await Submit(android, request with { Sources = [new("recording_segment", "segment-ok", 1, sha)] });
        Assert.Equal("queued", queued.State);
    }

    [Fact]
    public async Task Lease_renewal_fences_expiry_and_cancellation_and_recovers_after_restart()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        var job = await Submit(android, Request());
        var first = await Claim(host);
        Assert.Equal(job.JobId, first.Job.JobId);
        Assert.Equal("leased", first.Job.State);
        fixture.Clock.Advance(60);
        await Expect(Post(host, first, "heartbeat", new AiQueueHeartbeat(first.Generation)), HttpStatusCode.OK);
        fixture.Clock.Advance(40);
        await Expect(Post(host, first, "progress", new AiQueueProgress(first.Generation, "running", 50)), HttpStatusCode.OK);
        fixture.Clock.Advance(50);

        // A new HTTP host and database context reuse only the persisted queue.
        using var restarted = fixture.WithWebHostBuilder(_ => { });
        using var resumedHost = restarted.CreateClient();
        Authorize(resumedHost, "laptop");
        await Expect(Post(resumedHost, first, "heartbeat", new AiQueueHeartbeat(first.Generation)), HttpStatusCode.Conflict);
        var second = await Claim(resumedHost);
        Assert.Equal(first.Job.JobId, second.Job.JobId);
        Assert.Equal(2, second.Job.Attempt);
        Assert.NotEqual(first.Generation, second.Generation);
        await Expect(Post(resumedHost, second, "complete", new AiQueueComplete(first.Generation, new string('a', 64), 1)),
            HttpStatusCode.Conflict);
        await Expect(Post(resumedHost, second, "progress", new AiQueueProgress(second.Generation, "running", 10)), HttpStatusCode.OK);
        await Expect(Post(resumedHost, second, "progress", new AiQueueProgress(second.Generation, "uploading", 80)), HttpStatusCode.OK);
        await Expect(android.PostAsync($"{Jobs}/{job.JobId}/cancel", null), HttpStatusCode.OK);
        await Expect(Post(resumedHost, second, "complete", new AiQueueComplete(second.Generation, new string('a', 64), 1)),
            HttpStatusCode.Conflict);
        Assert.Equal("cancelled", (await Status(android, job.JobId)).State);
    }

    [Fact]
    public async Task Host_scopes_are_separate_and_only_configured_windows_identity_can_lease()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var imposter = fixture.Device("other-windows");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        await Submit(android, Request());
        await Expect(imposter.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.Forbidden);
        var lease = await Claim(host);

        await fixture.SetScopes("laptop", "ai:heartbeat");
        await Expect(Post(host, lease, "heartbeat", new AiQueueHeartbeat(lease.Generation)), HttpStatusCode.OK);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "running", 5)), HttpStatusCode.Forbidden);
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, new string('a', 64), 1)), HttpStatusCode.Forbidden);
        await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.Forbidden);
        await fixture.SetScopes("laptop", "ai:report");
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "running", 5)), HttpStatusCode.OK);
        await Expect(Post(host, lease, "heartbeat", new AiQueueHeartbeat(lease.Generation)), HttpStatusCode.Forbidden);
        await fixture.SetScopes("laptop", "ai:complete");
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "uploading", 90)), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Host_manifest_requires_identity_scope_and_current_generation_and_returns_only_pinned_sources()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var imposter = fixture.Device("other-windows");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        await Submit(android, Request());

        const string identity = "/api/v1/ai/host/identity";
        await Expect(imposter.GetAsync(identity), HttpStatusCode.Forbidden);
        await Expect(android.GetAsync(identity), HttpStatusCode.Forbidden);
        var hostIdentity = await Read<JsonElement>(await Expect(host.GetAsync(identity), HttpStatusCode.OK));
        Assert.Equal("laptop", hostIdentity.GetProperty("device_id").GetString());
        var lease = await Claim(host);
        var body = new AiQueueHeartbeat(lease.Generation);
        await Expect(Post(imposter, lease, "sources", body), HttpStatusCode.Forbidden);
        await Expect(Post(host, lease, "sources", new AiQueueHeartbeat(Guid.NewGuid())), HttpStatusCode.Conflict);
        var manifest = await Read<JsonElement>(await Expect(Post(host, lease, "sources", body), HttpStatusCode.OK));
        var entry = Assert.Single(manifest.EnumerateArray());
        Assert.Equal("note-a", entry.GetProperty("source").GetProperty("id").GetString());
        Assert.Equal(Secrets.Sha256Hex(entry.GetProperty("payload").GetString()!), entry.GetProperty("payload_sha256").GetString());
        await fixture.SetScopes("laptop", "ai:heartbeat");
        await Expect(Post(host, lease, "sources", body), HttpStatusCode.Forbidden);
        await fixture.SetScopes("laptop", "ai:lease");
        await fixture.UpdateNote(2);
        await Expect(Post(host, lease, "sources", body), HttpStatusCode.Conflict);
        fixture.Clock.Advance(90);
        await Expect(Post(host, lease, "sources", body), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Completion_requires_uploading_and_verified_bytes_and_refuses_expired_generation()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        var job = await Submit(android, Request());
        var lease = await Claim(host);

        const string payload = "synthetic study guide result";
        var size = Encoding.UTF8.GetByteCount(payload);
        var hash = await Upload(host, payload);
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, hash, size)), HttpStatusCode.Conflict);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "uploading", 80)), HttpStatusCode.Conflict);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "running", 10)), HttpStatusCode.OK);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "running", 9)), HttpStatusCode.Conflict);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "uploading", 90)), HttpStatusCode.OK);

        var foreignHash = await Upload(android, new string('x', size));
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, foreignHash, size)), HttpStatusCode.UnprocessableEntity);
        var file = await fixture.BlobPath(hash);
        await File.WriteAllTextAsync(file, new string('x', size));
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, hash, size)), HttpStatusCode.UnprocessableEntity);
        await File.WriteAllTextAsync(file, payload);
        fixture.Clock.Advance(90);
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, hash, size)), HttpStatusCode.Conflict);

        var retry = await Claim(host);
        await Expect(Post(host, retry, "progress", new AiQueueProgress(retry.Generation, "running", 10)), HttpStatusCode.OK);
        await Expect(Post(host, retry, "progress", new AiQueueProgress(retry.Generation, "uploading", 90)), HttpStatusCode.OK);
        await Expect(Post(host, retry, "complete", new AiQueueComplete(retry.Generation, hash, size)), HttpStatusCode.OK);
        var stored = await Status(android, job.JobId);
        Assert.Equal("completed", stored.State);
        Assert.Equal(100, stored.Progress);
        Assert.Equal(hash, stored.ResultSha256);
        await Expect(Post(host, retry, "complete", new AiQueueComplete(retry.Generation, hash, size)), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Retry_backoff_and_lease_expiry_share_a_bounded_attempt_budget()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);
        var job = await Submit(android, Request());
        var first = await Claim(host);
        await Expect(Post(host, first, "fail", new AiQueueFail(first.Generation, true, "host_unavailable")), HttpStatusCode.OK);
        await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.NoContent);
        fixture.Clock.Advance(5);
        var second = await Claim(host);
        Assert.Equal(2, second.Job.Attempt);
        await Expect(Post(host, second, "fail", new AiQueueFail(second.Generation, true, "upload_failed")), HttpStatusCode.OK);
        fixture.Clock.Advance(9);
        await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.NoContent);
        fixture.Clock.Advance(1);
        Assert.Equal(3, (await Claim(host)).Job.Attempt);
        fixture.Clock.Advance(90);
        Assert.Equal("failed", (await Status(android, job.JobId)).State);
        await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Concurrency_produces_one_idempotent_job_and_one_active_lease()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);

        var request = Request();
        var submissions = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => android.PostAsJsonAsync(Jobs, request, ServerJson.Options)));
        Assert.Single(submissions, result => result.StatusCode == HttpStatusCode.Accepted);
        var jobViews = await Task.WhenAll(submissions.Select(Read<AiQueueView>));
        Assert.Single(jobViews.Select(job => job.JobId).Distinct());
        await Submit(android, Request());
        var leases = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => host.PostAsync("/api/v1/ai/host/lease", null)));
        Assert.Single(leases, result => result.StatusCode == HttpStatusCode.OK);
        Assert.Equal(5, leases.Count(result => result.StatusCode == HttpStatusCode.NoContent));
    }

    [Fact]
    public async Task Changed_source_revision_and_revoked_grant_prevent_execution_or_publication()
    {
        using var fixture = new QueueFactory();
        using var android = fixture.Device("android-a");
        using var host = fixture.Device("laptop");
        using var admin = fixture.CreateAdminClient();
        await fixture.Seed();
        await Grant(admin);

        var stale = await Submit(android, Request());
        await fixture.UpdateNote(2);
        await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.NoContent);
        Assert.Equal("failed", (await Status(android, stale.JobId)).State);

        var active = await Submit(android, Request() with { Sources = [new("note", "note-a", 2)] });
        var lease = await Claim(host);
        Assert.Equal(active.JobId, lease.Job.JobId);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "running", 15)), HttpStatusCode.OK);
        await Expect(Post(host, lease, "progress", new AiQueueProgress(lease.Generation, "uploading", 80)), HttpStatusCode.OK);
        const string payload = "verified result";
        var sha = await Upload(host, payload);
        await Expect(admin.DeleteAsync("/api/v1/admin/ai/courses/course-a/devices/android-a"), HttpStatusCode.NoContent);
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, sha, payload.Length)), HttpStatusCode.Conflict);
        await Grant(admin);
        await fixture.UpdateNote(3);
        await Expect(Post(host, lease, "complete", new AiQueueComplete(lease.Generation, sha, payload.Length)), HttpStatusCode.Conflict);
        Assert.Null((await Status(android, active.JobId)).ResultSha256);
    }

    [Fact]
    public async Task Studio_cleanup_removes_expired_transfers_for_all_authors_and_keeps_active_rows()
    {
        using var fixture = new QueueFactory();
        using var client = fixture.CreateClient();

        var now = fixture.Clock.GetUtcNow().ToUnixTimeSeconds();
        var activeId = Guid.NewGuid();

        using (var db = fixture.CreateDbContext())
        {
            db.StudioDocumentTransfers.AddRange(
                new StudioDocumentTransfer
                {
                    DocumentId = Guid.NewGuid(),
                    Id = Guid.NewGuid(),
                    AuthorId = "android-a",
                    Length = 1,
                    Sha256 = new string('a', 64),
                    Bytes = [1],
                    Offset = 1,
                    ExpiresAt = now - 1
                },
                new StudioDocumentTransfer
                {
                    DocumentId = Guid.NewGuid(),
                    Id = Guid.NewGuid(),
                    AuthorId = "laptop",
                    Length = 1,
                    Sha256 = new string('b', 64),
                    Bytes = [],
                    Offset = 1,
                    ExpiresAt = now - 1,
                    Completed = true
                },
                new StudioDocumentTransfer
                {
                    DocumentId = Guid.NewGuid(),
                    Id = Guid.NewGuid(),
                    AuthorId = "android-b",
                    Length = 1,
                    Sha256 = new string('c', 64),
                    Bytes = [1],
                    Offset = 1,
                    ExpiresAt = now
                },
                new StudioDocumentTransfer
                {
                    DocumentId = Guid.NewGuid(),
                    Id = activeId,
                    AuthorId = "android-a",
                    Length = 1,
                    Sha256 = new string('d', 64),
                    Bytes = [1],
                    Offset = 1,
                    ExpiresAt = now + 3600
                });

            await db.SaveChangesAsync();
        }

        var cleanup = fixture.Services
            .GetRequiredService<StudioDocumentCleanupService>();

        await cleanup.CleanupExpiredAsync();

        using var verify = fixture.CreateDbContext();

        var remaining = await verify.StudioDocumentTransfers
            .Select(t => t.Id)
            .ToArrayAsync();

        Assert.Equal(activeId, Assert.Single(remaining));
    }
    [PostgresFact]
    public async Task Postgres_upgrade_preserves_existing_device_course_and_blob_metadata()
    {
        using var fixture = new QueueFactory(autoMigrate: false);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261124160507_Phase3Sync");
        await fixture.Seed();
        var tokenHash = await db.Devices.Where(row => row.Id == "android-a").Select(row => row.TokenHash).SingleAsync();
        var originalSha = new string('a', 64);
        db.Blobs.Add(new BlobEntity { Sha256 = originalSha, SizeBytes = 5, StoragePath = "/synthetic/legacy.blob",
            CreatedByDeviceId = "android-a", CreatedAt = fixture.Clock.GetUtcNow() });
        await db.SaveChangesAsync();

        await migrator.MigrateAsync();
        Assert.Equal(tokenHash, await db.Devices.Where(row => row.Id == "android-a").Select(row => row.TokenHash).SingleAsync());
        Assert.Equal(1, await db.SyncEntities.Where(row => row.EntityType == "course" && row.EntityId == "course-a")
            .Select(row => row.Rev).SingleAsync());
        Assert.Equal(5, await db.Blobs.Where(row => row.Sha256 == originalSha).Select(row => row.SizeBytes).SingleAsync());
        Assert.Empty(await db.AiJobs.ToListAsync());
        Assert.Empty(await db.AiCourseGrants.ToListAsync());
    }

    private static AiQueueSubmit Request() =>
        new(Guid.NewGuid(), "course-a", "lecture-a", 1, [new("note", "note-a", 1)], new());

    private static Task<HttpResponseMessage> Grant(HttpClient admin) =>
        Expect(admin.PutAsync("/api/v1/admin/ai/courses/course-a/devices/android-a", null), HttpStatusCode.NoContent);

    private static async Task<AiQueueView> Submit(HttpClient client, AiQueueSubmit request) =>
        await Read<AiQueueView>(await Expect(client.PostAsJsonAsync(Jobs, request, ServerJson.Options), HttpStatusCode.Accepted));

    private static async Task<AiQueueLease> Claim(HttpClient host) =>
        await Read<AiQueueLease>(await Expect(host.PostAsync("/api/v1/ai/host/lease", null), HttpStatusCode.OK));

    private static async Task<AiQueueView> Status(HttpClient client, Guid id) =>
        await Read<AiQueueView>(await Expect(client.GetAsync($"{Jobs}/{id}"), HttpStatusCode.OK));

    private static Task<HttpResponseMessage> Post<T>(HttpClient host, AiQueueLease lease, string verb, T request) =>
        host.PostAsJsonAsync($"{HostJobs}/{lease.Job.JobId}/{verb}", request, ServerJson.Options);

    private static async Task<HttpResponseMessage> Expect(Task<HttpResponseMessage> pending, HttpStatusCode expected)
    {
        var response = await pending;
        Assert.True(response.StatusCode == expected,
            $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return response;
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using (response)
            return (await response.Content.ReadFromJsonAsync<T>(ServerJson.Options))!;
    }

    private static async Task<string> Upload(HttpClient client, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var opened = await Read<UploadSessionResponse>(await Expect(client.PostAsJsonAsync("/api/v1/blobs/uploads",
            new { sha256 = sha, size_bytes = bytes.Length, mime_type = "application/json", filename = "study.json" }),
            HttpStatusCode.Created));
        using var chunk = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/blobs/uploads/{opened.UploadId}")
        {
            Content = new ByteArrayContent(bytes),
        };
        chunk.Content.Headers.ContentType = new("application/octet-stream");
        chunk.Headers.Add("Upload-Offset", "0");
        await Expect(client.SendAsync(chunk), HttpStatusCode.OK);
        await Expect(client.PostAsync($"/api/v1/blobs/uploads/{opened.UploadId}/complete", null), HttpStatusCode.OK);
        return sha;
    }

    private static void Authorize(HttpClient client, string id)
    {
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token(id));
        client.DefaultRequestHeaders.Add("X-Protocol-Version", "1");
    }

    private static string Token(string id) => "test-only-device-token-" + id;

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LC_AS10A_POSTGRES")))
                Skip = "Requires the isolated AS-10A PostgreSQL database.";
        }
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => _now;
        internal void Advance(int seconds) => _now = _now.AddSeconds(seconds);
    }

    private sealed class QueueFactory(bool autoMigrate = true) : ServerTestFactory
    {
        private const string HostScopes = "ai:lease,ai:heartbeat,ai:report,ai:complete,blob:read,blob:write";
        private const string AndroidScopes = "ai:submit,ai:read,ai:cancel,blob:write";
        private readonly string? _postgres = MakePostgresSchema();
        internal TestClock Clock { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("AiQueue:HostDeviceId", "laptop");
            builder.UseSetting("Database:AutoMigrate", autoMigrate ? "true" : "false");
            if (_postgres is not null)
            {
                builder.UseSetting("Database:Provider", "postgres");
                builder.UseSetting("ConnectionStrings:Postgres", _postgres);
            }
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
            });
        }

        internal HttpClient Device(string id)
        {
            var client = CreateClient();
            Authorize(client, id);
            return client;
        }

        internal async Task Seed()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            var now = Clock.GetUtcNow();
            foreach (var (id, platform, scopes) in new[]
            {
                ("laptop", "windows", HostScopes), ("other-windows", "windows", HostScopes),
                ("android-a", "android", AndroidScopes), ("android-b", "android", AndroidScopes),
                ("legacy", "android", "sync:read,sync:write"),
            })
                db.Devices.Add(new DeviceEntity { Id = id, Name = id, Platform = platform, CreatedAt = now, PairedAt = now,
                    Scopes = scopes, TokenHash = Secrets.Sha256Hex(Token(id)) });

            db.SyncEntities.AddRange(
                Row("course", "course-a", new { title = "A" }),
                Row("course", "course-b", new { title = "B" }),
                Row("lecture", "lecture-a", new { course_id = "course-a" }),
                Row("lecture", "lecture-b", new { course_id = "course-b" }),
                Row("note", "note-a", new { lecture_id = "lecture-a" }),
                Row("note", "note-b", new { lecture_id = "lecture-b" }),
                Row("note", "deleted-note", new { lecture_id = "lecture-a" }, now),
                Row("recording_segment", "segment-a", new { lecture_id = "lecture-a", sha256 = new string('a', 64) }));
            await db.SaveChangesAsync();
        }

        internal async Task AddSegment(string sha)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            db.SyncEntities.Add(Row("recording_segment", "segment-ok", new { lecture_id = "lecture-a", sha256 = sha }));
            await db.SaveChangesAsync();
        }

        internal async Task UpdateNote(long revision)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            await db.SyncEntities.Where(row => row.EntityType == "note" && row.EntityId == "note-a")
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Rev, revision));
        }

        internal async Task SetScopes(string device, string scopes)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            await db.Devices.Where(row => row.Id == device).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Scopes, scopes));
        }

        internal async Task<string> BlobPath(string sha)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            return await db.Blobs.Where(row => row.Sha256 == sha).Select(row => row.StoragePath).SingleAsync();
        }

        private SyncEntityEntity Row(string type, string id, object payload, DateTimeOffset? deleted = null) =>
            new() { EntityType = type, EntityId = id, Rev = 1, Payload = JsonSerializer.Serialize(payload),
                UpdatedAt = Clock.GetUtcNow(), DeletedAt = deleted };

        private static string? MakePostgresSchema()
        {
            var connectionString = Environment.GetEnvironmentVariable("LC_AS10A_POSTGRES");
            if (string.IsNullOrWhiteSpace(connectionString))
                return null;
            var schema = "as10a_" + Guid.NewGuid().ToString("N");
            using var connection = new NpgsqlConnection(connectionString);
            connection.Open();
            using var command = new NpgsqlCommand("CREATE SCHEMA " + schema, connection);
            command.ExecuteNonQuery();
            return new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schema }.ConnectionString;
        }
    }
}
