using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LectureCompanion.Server.Contracts;
using LectureCompanion.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LectureCompanion.Server.Tests;

internal static class TestJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static StringContent Body(object value) =>
        new(JsonSerializer.Serialize(value, Options), Encoding.UTF8, "application/json");

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return Read<T>(body);
    }

    public static T Read<T>(string body)
    {
        var value = JsonSerializer.Deserialize<T>(body, Options);
        Assert.NotNull(value);
        return value!;
    }
}

public sealed record ProblemBody(
    string? Type,
    string? Title,
    int Status,
    string? Code,
    string? Detail);

public sealed class Phase3ApiTests : IClassFixture<ServerTestFactory>
{
    private readonly ServerTestFactory _factory;

    public Phase3ApiTests(ServerTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Windows_http_client_pairs_and_resumes_audio_over_kestrel()
    {
        using var server = new ServerTestFactory();
        server.UseKestrel(0);
        using var admin = server.CreateAdminClient();
        using var windows = new HttpSyncApi();
        var baseUrl = admin.BaseAddress!.GetLeftPart(UriPartial.Authority);
        var pairing = await CreatePairingCode(admin, "Windows release test");
        var redeemed = await windows.RedeemAsync(baseUrl, pairing.Code, "Windows release test", "0.8.0", null);
        await Approve(admin, redeemed.PairingId);
        var issued = await windows.IssueTokenAsync(baseUrl, redeemed.PairingId, redeemed.PairingSecret, null);
        var token = Assert.IsType<string>(issued.Token);

        var fixture = Encoding.UTF8.GetBytes("Local release test audio payload");
        var hash = Convert.ToHexStringLower(SHA256.HashData(fixture));
        var firstUpload = await windows.CreateUploadAsync(baseUrl, token, hash, fixture.Length, "audio/mp4", "fixture.m4a", null);
        var session = Assert.IsType<LectureCompanion.Core.Domain.UploadSessionDto>(firstUpload.Session);
        const int boundary = 8;
        Assert.Equal(boundary, await windows.UploadChunkAsync(baseUrl, token, session.UploadId, 0, fixture[..boundary], null));

        var resumedUpload = await windows.CreateUploadAsync(baseUrl, token, hash, fixture.Length, "audio/mp4", "fixture.m4a", null);
        var resumedSession = Assert.IsType<LectureCompanion.Core.Domain.UploadSessionDto>(resumedUpload.Session);
        Assert.Equal(session.UploadId, resumedSession.UploadId);
        Assert.Equal(boundary, resumedSession.Offset);
        Assert.Equal(fixture.Length, await windows.UploadChunkAsync(baseUrl, token, session.UploadId, boundary, fixture[boundary..], null));
        Assert.True((await windows.CompleteUploadAsync(baseUrl, token, session.UploadId, null)).Verified);

        var target = Path.Combine(server.BlobRoot, "test-download.m4a");
        await File.WriteAllBytesAsync(target, fixture[..boundary]);
        var download = await windows.DownloadBlobAsync(baseUrl, token, hash, target, boundary, null);
        Assert.True(download.Resumed);
        Assert.Equal(fixture.Length, download.TotalBytes);
        Assert.Equal(fixture, await File.ReadAllBytesAsync(target));
        await windows.RevokeSelfAsync(baseUrl, token, null);
        var revoked = await Assert.ThrowsAsync<ApiException>(() => windows.StatusAsync(baseUrl, token, null));
        Assert.Equal((int)HttpStatusCode.Unauthorized, revoked.Status);
    }

    [Fact]
    public async Task Pairing_issues_scoped_token_and_revocation_blocks_sync()
    {
        using var admin = _factory.CreateAdminClient();
        using var anonymous = _factory.CreateClient();
        var pairing = await CreatePairingCode(admin, "Xiaomi 14");
        var redeemed = await Redeem(anonymous, pairing.Code, "Xiaomi 14");

        using (var pendingRequest = new HttpRequestMessage(
                   HttpMethod.Post,
                   $"/api/v1/pairing/{pairing.PairingId}/token"))
        {
            pendingRequest.Headers.Add("X-Pairing-Secret", redeemed.PairingSecret);
            var pending = await anonymous.SendAsync(pendingRequest);
            Assert.Equal(HttpStatusCode.Accepted, pending.StatusCode);
            Assert.Contains("pending_approval", await pending.Content.ReadAsStringAsync());
        }

        await Approve(admin, pairing.PairingId);
        var token = await IssueToken(anonymous, pairing.PairingId, redeemed.PairingSecret);
        Assert.NotNull(token.Scopes);
        Assert.Equal(4, token.Scopes!.Length);
        Assert.Contains("sync:write", token.Scopes);

        using var device = _factory.CreateDeviceClient(token.Token!);
        var statusResponse = await device.GetAsync("/api/v1/sync/status");
        statusResponse.EnsureSuccessStatusCode();
        var status = await TestJson.ReadAsync<SyncStatusResponse>(statusResponse);
        Assert.Equal(token.DeviceId, status.DeviceId);
        Assert.Equal(1, status.ProtocolVersion);

        var devicesResponse = await admin.GetAsync("/api/v1/admin/devices");
        devicesResponse.EnsureSuccessStatusCode();
        var devices = await TestJson.ReadAsync<DevicesResponse>(devicesResponse);
        var listed = Assert.Single(devices.Devices, d => d.Id == token.DeviceId);
        Assert.Equal("active", listed.Status);
        Assert.Contains("sync:read", listed.Scopes);

        var revoke = await admin.PostAsync($"/api/v1/admin/devices/{token.DeviceId}/revoke", null);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        var afterRevoke = await device.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.Unauthorized, afterRevoke.StatusCode);
        var problem = await TestJson.ReadAsync<ProblemBody>(afterRevoke);
        Assert.Equal("auth.revoked", problem.Code);
    }

    [Fact]
    public async Task Denied_pairing_cannot_issue_a_token()
    {
        using var admin = _factory.CreateAdminClient();
        using var anonymous = _factory.CreateClient();
        var pairing = await CreatePairingCode(admin, "Tabletă");
        var redeemed = await Redeem(anonymous, pairing.Code, "Tabletă");

        var deny = await admin.PostAsync(
            $"/api/v1/admin/pairing-codes/{pairing.PairingId}/deny",
            null);
        Assert.Equal(HttpStatusCode.NoContent, deny.StatusCode);

        using var tokenRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/pairing/{pairing.PairingId}/token");
        tokenRequest.Headers.Add("X-Pairing-Secret", redeemed.PairingSecret);
        var response = await anonymous.SendAsync(tokenRequest);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await TestJson.ReadAsync<ProblemBody>(response);
        Assert.Equal("pairing.denied", problem.Code);
    }

    [Fact]
    public async Task Admin_endpoints_reject_missing_and_invalid_bearer_tokens()
    {
        using var anonymous = _factory.CreateClient();

        var missing = await anonymous.GetAsync("/api/v1/admin/devices");
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Equal("auth.missing_token", (await TestJson.ReadAsync<ProblemBody>(missing)).Code);

        using var invalidRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/devices");
        invalidRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "wrong-admin-token");
        var invalid = await anonymous.SendAsync(invalidRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Equal("auth.invalid_token", (await TestJson.ReadAsync<ProblemBody>(invalid)).Code);
    }

    [Fact]
    public async Task Pairing_validates_expiry_scope_and_redeemed_single_use()
    {
        using var admin = _factory.CreateAdminClient();
        using var anonymous = _factory.CreateClient();

        var invalidExpiry = await admin.PostAsync(
            "/api/v1/admin/pairing-codes",
            TestJson.Body(new { label = "invalid expiry", expires_in_seconds = 59 }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidExpiry.StatusCode);

        var pairing = await CreatePairingCode(admin, "Laptop");
        var approvalBeforeRedeem = await admin.PostAsync(
            $"/api/v1/admin/pairing-codes/{pairing.PairingId}/approve",
            TestJson.Body(new { scopes = new[] { "sync:read" } }));
        Assert.Equal(HttpStatusCode.Conflict, approvalBeforeRedeem.StatusCode);
        Assert.Equal("pairing.not_redeemed", (await TestJson.ReadAsync<ProblemBody>(approvalBeforeRedeem)).Code);

        var redeemed = await Redeem(anonymous, pairing.Code, "Laptop");
        var missingSecret = await IssuePairingToken(anonymous, pairing.PairingId, null);
        Assert.Equal(HttpStatusCode.Unauthorized, missingSecret.StatusCode);
        Assert.Equal("pairing.secret_missing", (await TestJson.ReadAsync<ProblemBody>(missingSecret)).Code);

        var wrongSecret = await IssuePairingToken(anonymous, pairing.PairingId, "wrong-secret");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongSecret.StatusCode);
        Assert.Equal("pairing.secret_invalid", (await TestJson.ReadAsync<ProblemBody>(wrongSecret)).Code);

        var invalidScope = await admin.PostAsync(
            $"/api/v1/admin/pairing-codes/{pairing.PairingId}/approve",
            TestJson.Body(new { scopes = new[] { "admin:all" } }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidScope.StatusCode);

        await Approve(admin, pairing.PairingId);
        var token = await IssueToken(anonymous, pairing.PairingId, redeemed.PairingSecret);
        Assert.False(string.IsNullOrWhiteSpace(token.Token));

        var replay = await IssuePairingToken(anonymous, pairing.PairingId, redeemed.PairingSecret);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal("pairing.used", (await TestJson.ReadAsync<ProblemBody>(replay)).Code);

        var secondRedeem = await anonymous.PostAsync(
            "/api/v1/pairing/redeem",
            TestJson.Body(new
            {
                code = pairing.Code,
                device = new { name = "Laptop", platform = "windows", app_version = "0.3.0" },
            }));
        Assert.Equal(HttpStatusCode.Conflict, secondRedeem.StatusCode);
        Assert.Equal("pairing.code_used", (await TestJson.ReadAsync<ProblemBody>(secondRedeem)).Code);
    }

    [Fact]
    public async Task Device_can_rotate_and_revoke_its_own_token()
    {
        using var admin = _factory.CreateAdminClient();
        using var device = await CreateDevice(admin, "Token lifecycle");
        var oldToken = device.DefaultRequestHeaders.Authorization!.Parameter!;

        var rotate = await device.PostAsync("/api/v1/devices/self/token/rotate", null);
        rotate.EnsureSuccessStatusCode();
        var rotated = await TestJson.ReadAsync<RotateTokenResponse>(rotate);
        Assert.NotEqual(oldToken, rotated.Token);
        Assert.NotEmpty(rotated.Scopes);

        using var oldDevice = _factory.CreateDeviceClient(oldToken);
        var oldTokenStatus = await oldDevice.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.Unauthorized, oldTokenStatus.StatusCode);

        using var rotatedDevice = _factory.CreateDeviceClient(rotated.Token);
        var validStatus = await rotatedDevice.GetAsync("/api/v1/sync/status");
        validStatus.EnsureSuccessStatusCode();

        var revoke = await rotatedDevice.PostAsync("/api/v1/devices/self/revoke", null);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        var revokedStatus = await rotatedDevice.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.Unauthorized, revokedStatus.StatusCode);
        Assert.Equal("auth.revoked", (await TestJson.ReadAsync<ProblemBody>(revokedStatus)).Code);
    }

    [Fact]
    public async Task Push_is_idempotent_and_reports_conflicts_without_overwriting()
    {
        using var admin = _factory.CreateAdminClient();
        using var device = await CreateDevice(admin, "Telefon sync");
        var courseId = Guid.CreateVersion7().ToString();

        var create = await Push(
            device,
            [
                new
                {
                    op_id = Guid.CreateVersion7().ToString(),
                    entity_type = "course",
                    entity_id = courseId,
                    op = "upsert",
                    base_rev = 0,
                    payload = new { id = courseId, title = "Analiză", rev = 1 },
                },
            ],
            idempotencyKey: "batch-1");
        var created = Assert.Single(create.Results);
        Assert.Equal("applied", created.Status);
        Assert.Equal(1, created.Rev);

        var replay = await Push(
            device,
            [
                new
                {
                    op_id = Guid.CreateVersion7().ToString(),
                    entity_type = "course",
                    entity_id = courseId,
                    op = "upsert",
                    base_rev = 0,
                    payload = new { id = courseId, title = "Altă valoare", rev = 1 },
                },
            ],
            idempotencyKey: "batch-1");
        var replayed = Assert.Single(replay.Results);
        Assert.Equal("applied", replayed.Status);
        Assert.Equal(created.ChangeSeq, replayed.ChangeSeq);

        var opId = Guid.CreateVersion7().ToString();
        var duplicateRequest = new[]
        {
            new
            {
                op_id = opId,
                entity_type = "course",
                entity_id = courseId,
                op = "upsert",
                base_rev = 1,
                payload = new { id = courseId, title = "Analiză matematică", rev = 2 },
            },
        };
        var updated = await Push(device, duplicateRequest);
        Assert.Equal("applied", Assert.Single(updated.Results).Status);
        var duplicated = await Push(device, duplicateRequest);
        Assert.Equal("duplicate", Assert.Single(duplicated.Results).Status);

        var conflict = await Push(
            device,
            [
                new
                {
                    op_id = Guid.CreateVersion7().ToString(),
                    entity_type = "course",
                    entity_id = courseId,
                    op = "upsert",
                    base_rev = 1,
                    payload = new { id = courseId, title = "Varianta locală", rev = 2 },
                },
            ]);
        var conflicted = Assert.Single(conflict.Results);
        Assert.Equal("conflict", conflicted.Status);
        Assert.Equal(2, conflicted.Rev);
        Assert.NotNull(conflicted.Current);
        Assert.Equal("Analiză matematică", conflicted.Current!.Value.GetProperty("title").GetString());

        var changesResponse = await device.GetAsync("/api/v1/sync/changes?since=0&limit=50");
        changesResponse.EnsureSuccessStatusCode();
        var changes = await TestJson.ReadAsync<ChangesResponse>(changesResponse);
        Assert.Equal(2, changes.Changes.Count);
        Assert.Equal("course", changes.Changes[0].EntityType);
        Assert.Equal(2, changes.NextSince);

        var delete = await Push(
            device,
            [
                new
                {
                    op_id = Guid.CreateVersion7().ToString(),
                    entity_type = "course",
                    entity_id = courseId,
                    op = "delete",
                    base_rev = 2,
                },
            ]);
        Assert.Equal("applied", Assert.Single(delete.Results).Status);

        var afterDelete = await device.GetAsync("/api/v1/sync/changes?since=2&include_deleted=true");
        var deletedChanges = await TestJson.ReadAsync<ChangesResponse>(afterDelete);
        var tombstone = Assert.Single(deletedChanges.Changes);
        Assert.True(tombstone.Deleted);
        Assert.Equal("delete", tombstone.Op);

        var withoutTombstones = await device.GetAsync("/api/v1/sync/changes?since=2&include_deleted=false");
        var visible = await TestJson.ReadAsync<ChangesResponse>(withoutTombstones);
        Assert.Empty(visible.Changes);
    }

    [Fact]
    public async Task Sync_endpoints_require_protocol_token_and_scope()
    {
        using var anonymous = _factory.CreateClient();
        var missingProtocol = await anonymous.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.BadRequest, missingProtocol.StatusCode);
        Assert.Equal("protocol.unsupported", (await TestJson.ReadAsync<ProblemBody>(missingProtocol)).Code);

        using var admin = _factory.CreateAdminClient();
        var device = await CreateDevice(admin, "Doar citire", ["sync:read"]);
        using (device)
        {
            var push = await device.PostAsync(
                "/api/v1/sync/push",
                TestJson.Body(new { ops = Array.Empty<object>() }));
            Assert.Equal(HttpStatusCode.Forbidden, push.StatusCode);
            Assert.Equal("auth.insufficient_scope", (await TestJson.ReadAsync<ProblemBody>(push)).Code);
        }

        using var unknown = _factory.CreateDeviceClient("not-a-real-device-token");
        var invalid = await unknown.GetAsync("/api/v1/sync/status");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
    }

    [Fact]
    public async Task Blob_upload_resumes_verifies_and_supports_range_download()
    {
        using var admin = _factory.CreateAdminClient();
        using var device = await CreateDevice(admin, "Upload test");

        var bytes = RandomNumberGenerator.GetBytes(5 * 1024 * 1024);
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        var create = await CreateUpload(device, sha, bytes.Length, "audio/mp4", "lecture.m4a");
        var createBody = await create.Content.ReadAsStringAsync();
        Assert.True(create.StatusCode == HttpStatusCode.Created, createBody);
        var session = TestJson.Read<UploadSessionResponse>(createBody);

        var first = bytes.AsSpan(0, 2 * 1024 * 1024).ToArray();
        var firstResponse = await UploadChunk(device, session.UploadId, 0, first);
        firstResponse.EnsureSuccessStatusCode();
        Assert.Equal(first.Length, (await TestJson.ReadAsync<ChunkAcceptedResponse>(firstResponse)).Offset);

        // A repeated create after an app restart must resume the same session.
        var resume = await CreateUpload(device, sha, bytes.Length, "audio/mp4", "lecture.m4a");
        Assert.Equal(HttpStatusCode.OK, resume.StatusCode);
        var resumed = await TestJson.ReadAsync<UploadSessionResponse>(resume);
        Assert.Equal(session.UploadId, resumed.UploadId);
        Assert.Equal(first.Length, resumed.Offset);

        var rest = bytes.AsSpan(first.Length).ToArray();
        var restResponse = await UploadChunk(device, session.UploadId, first.Length, rest);
        restResponse.EnsureSuccessStatusCode();

        var complete = await device.PostAsync($"/api/v1/blobs/uploads/{session.UploadId}/complete", null);
        complete.EnsureSuccessStatusCode();
        var completed = await TestJson.ReadAsync<BlobCompleteResponse>(complete);
        Assert.True(completed.Verified);
        Assert.Equal(sha, completed.BlobId);
        Assert.Equal(bytes.Length, completed.SizeBytes);

        var present = await CreateUpload(device, sha, bytes.Length, "audio/mp4", "lecture.m4a");
        Assert.Equal(HttpStatusCode.OK, present.StatusCode);
        Assert.Equal("already_present", (await TestJson.ReadAsync<BlobPresentResponse>(present)).Status);

        var meta = await device.GetAsync($"/api/v1/blobs/{sha}/meta");
        meta.EnsureSuccessStatusCode();
        Assert.Equal(bytes.Length, (await TestJson.ReadAsync<BlobMetaResponse>(meta)).SizeBytes);

        var download = await device.GetAsync($"/api/v1/blobs/{sha}");
        download.EnsureSuccessStatusCode();
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal($"\"{sha}\"", download.Headers.ETag?.Tag);

        using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/blobs/{sha}");
        rangeRequest.Headers.Range = new RangeHeaderValue(100, 199);
        var range = await device.SendAsync(rangeRequest);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        var rangeBytes = await range.Content.ReadAsByteArrayAsync();
        Assert.Equal(100, rangeBytes.Length);
        Assert.Equal(bytes.AsSpan(100, 100).ToArray(), rangeBytes);
    }

    [Fact]
    public async Task Blob_upload_rejects_wrong_offset_and_checksum()
    {
        using var admin = _factory.CreateAdminClient();
        using var device = await CreateDevice(admin, "Eroare blob");

        var bytes = RandomNumberGenerator.GetBytes(256 * 1024);
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var create = await CreateUpload(device, sha, bytes.Length, "audio/mp4", "x.m4a");
        var session = await TestJson.ReadAsync<UploadSessionResponse>(create);

        var mismatch = await UploadChunk(device, session.UploadId, 100, bytes);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        var problem = await TestJson.ReadAsync<ProblemBody>(mismatch);
        Assert.Equal("blob.offset_mismatch", problem.Code);

        var wrongBytes = RandomNumberGenerator.GetBytes(bytes.Length);
        var checksumCreate = await CreateUpload(device, sha, bytes.Length, "audio/mp4", "x.m4a");
        var checksumSession = await TestJson.ReadAsync<UploadSessionResponse>(checksumCreate);
        // The existing uploaded bytes are still at offset 0? No: the mismatch
        // request was rejected before writing, so this session is still at 0.
        var upload = await UploadChunk(device, checksumSession.UploadId, 0, wrongBytes);
        upload.EnsureSuccessStatusCode();
        var complete = await device.PostAsync(
            $"/api/v1/blobs/uploads/{checksumSession.UploadId}/complete",
            null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, complete.StatusCode);
        Assert.Equal("blob.checksum_mismatch", (await TestJson.ReadAsync<ProblemBody>(complete)).Code);
    }

    [Fact]
    public async Task Data_persists_across_server_restart()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"lc-persist-{Guid.NewGuid():N}.db");
        var blobRoot = Path.Combine(Path.GetTempPath(), $"lc-persist-blobs-{Guid.NewGuid():N}");
        string token;
        string entityId = Guid.CreateVersion7().ToString();
        var bytes = RandomNumberGenerator.GetBytes(512 * 1024);
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        try
        {
            using (var first = new ExistingDataServerFactory(databasePath, blobRoot))
            {
                using var admin = first.CreateAdminClient();
                using var device = await CreateDevice(admin, "Persistență", factory: first);
                token = device.DefaultRequestHeaders.Authorization!.Parameter!;

                await Push(
                    device,
                    [
                        new
                        {
                            op_id = Guid.CreateVersion7().ToString(),
                            entity_type = "lecture",
                            entity_id = entityId,
                            op = "upsert",
                            base_rev = 0,
                            payload = new { id = entityId, title = "Curs persistent", rev = 1 },
                        },
                    ]);

                var create = await CreateUpload(device, sha, bytes.Length, "audio/mp4", "persist.m4a");
                var session = await TestJson.ReadAsync<UploadSessionResponse>(create);
                await UploadChunk(device, session.UploadId, 0, bytes);
                var complete = await device.PostAsync(
                    $"/api/v1/blobs/uploads/{session.UploadId}/complete",
                    null);
                complete.EnsureSuccessStatusCode();
            }

            SqliteConnection.ClearAllPools();

            using (var second = new ExistingDataServerFactory(databasePath, blobRoot))
            using (var device = second.CreateDeviceClient(token))
            {
                var status = await device.GetAsync("/api/v1/sync/status");
                status.EnsureSuccessStatusCode();

                var changesResponse = await device.GetAsync("/api/v1/sync/changes?since=0");
                var changes = await TestJson.ReadAsync<ChangesResponse>(changesResponse);
                Assert.Contains(changes.Changes, c => c.EntityId == entityId);

                var meta = await device.GetAsync($"/api/v1/blobs/{sha}/meta");
                meta.EnsureSuccessStatusCode();
                Assert.Equal(bytes.Length, (await TestJson.ReadAsync<BlobMetaResponse>(meta)).SizeBytes);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }

            if (Directory.Exists(blobRoot))
            {
                Directory.Delete(blobRoot, recursive: true);
            }
        }
    }

    private static async Task<PairingCodeResponse> CreatePairingCode(HttpClient admin, string label)
    {
        var response = await admin.PostAsync(
            "/api/v1/admin/pairing-codes",
            TestJson.Body(new { label, expires_in_seconds = 600 }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await TestJson.ReadAsync<PairingCodeResponse>(response);
    }

    private static async Task<RedeemPairingResponse> Redeem(
        HttpClient client,
        string code,
        string deviceName)
    {
        var response = await client.PostAsync(
            "/api/v1/pairing/redeem",
            TestJson.Body(new
            {
                code,
                device = new
                {
                    name = deviceName,
                    platform = "android",
                    app_version = "0.3.0",
                },
            }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await TestJson.ReadAsync<RedeemPairingResponse>(response);
    }

    private static async Task Approve(HttpClient admin, string pairingId)
    {
        var response = await admin.PostAsync(
            $"/api/v1/admin/pairing-codes/{pairingId}/approve",
            TestJson.Body(new
            {
                scopes = new[] { "sync:read", "sync:write", "blob:read", "blob:write" },
            }));
        response.EnsureSuccessStatusCode();
    }

    private static async Task<PairingTokenResponse> IssueToken(
        HttpClient client,
        string pairingId,
        string secret)
    {
        var response = await IssuePairingToken(client, pairingId, secret);
        response.EnsureSuccessStatusCode();
        return await TestJson.ReadAsync<PairingTokenResponse>(response);
    }

    private static async Task<HttpResponseMessage> IssuePairingToken(
        HttpClient client,
        string pairingId,
        string? secret)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/pairing/{pairingId}/token");
        if (secret is not null)
        {
            request.Headers.Add("X-Pairing-Secret", secret);
        }

        return await client.SendAsync(request);
    }

    private async Task<HttpClient> CreateDevice(
        HttpClient admin,
        string name,
        string[]? scopes = null,
        ServerTestFactory? factory = null)
    {
        var pairing = await CreatePairingCode(admin, name);
        var redeemed = await Redeem(admin, pairing.Code, name);
        var approveResponse = await admin.PostAsync(
            $"/api/v1/admin/pairing-codes/{pairing.PairingId}/approve",
            TestJson.Body(new
            {
                scopes = scopes ?? new[] { "sync:read", "sync:write", "blob:read", "blob:write" },
            }));
        approveResponse.EnsureSuccessStatusCode();
        var token = await IssueToken(admin, pairing.PairingId, redeemed.PairingSecret);
        return (factory ?? _factory).CreateDeviceClient(token.Token!);
    }

    private static async Task<PushResponse> Push(
        HttpClient device,
        object[] ops,
        string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sync/push")
        {
            Content = TestJson.Body(new
            {
                batch_id = Guid.CreateVersion7().ToString(),
                client_time = DateTimeOffset.UtcNow,
                ops,
            }),
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        var response = await device.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await TestJson.ReadAsync<PushResponse>(response);
    }

    private static async Task<HttpResponseMessage> CreateUpload(
        HttpClient device,
        string sha,
        long size,
        string mimeType,
        string filename)
    {
        return await device.PostAsync(
            "/api/v1/blobs/uploads",
            TestJson.Body(new
            {
                sha256 = sha,
                size_bytes = size,
                mime_type = mimeType,
                filename,
            }));
    }

    private static async Task<HttpResponseMessage> UploadChunk(
        HttpClient device,
        string uploadId,
        long offset,
        byte[] bytes)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/v1/blobs/uploads/{uploadId}");
        request.Headers.Add("Upload-Offset", offset.ToString());
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return await device.SendAsync(request);
    }
}
