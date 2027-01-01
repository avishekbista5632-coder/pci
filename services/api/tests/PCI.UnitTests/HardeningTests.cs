using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PCI.Application.Interfaces;
using PCI.Infrastructure.Services;
using PCI.Infrastructure.Storage;

namespace PCI.UnitTests;

public class HardeningTests
{
    [Fact]
    public async Task ClamAvScanner_ParsesCleanAndInfectedResponses_OverRealTcpInstream()
    {
        var port = GetFreePort();
        using var cts = new CancellationTokenSource();
        var serverTask = RunMockClamdAsync(port, payloadBytes =>
        {
            var text = Encoding.ASCII.GetString(payloadBytes);
            return text.Contains("BAD_VIRUS_MARKER", StringComparison.Ordinal)
                ? "stream: Win.Test.EICAR_HDB-1 FOUND\0"
                : "stream: OK\0";
        }, cts.Token);

        try
        {
            var scanner = new ClamAvMalwareScanner(
                Options.Create(new MalwareScanningOptions
                {
                    Provider = "ClamAv",
                    ClamAvHost = "127.0.0.1",
                    ClamAvPort = port,
                    TimeoutSeconds = 5,
                    FailClosed = true
                }),
                NullLogger<ClamAvMalwareScanner>.Instance);

            using var cleanStream = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4\nclean document\n%%EOF"));
            var cleanResult = await scanner.ScanAsync(cleanStream, "clean.pdf");
            Assert.True(cleanResult.IsClean);
            Assert.Equal(nameof(ClamAvMalwareScanner), cleanResult.ScannerName);
            Assert.Equal(0, cleanStream.Position);

            using var infectedStream = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4\nBAD_VIRUS_MARKER\n%%EOF"));
            var infectedResult = await scanner.ScanAsync(infectedStream, "bad.pdf");
            Assert.False(infectedResult.IsClean);
            Assert.Equal("Win.Test.EICAR_HDB-1", infectedResult.ThreatName);
        }
        finally
        {
            cts.Cancel();
            try { await serverTask; } catch (OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task ClamAvScanner_FailClosedAndFallbackBehavior_WhenDaemonUnavailable()
    {
        var closedPort = GetFreePort();
        var failClosedScanner = new ClamAvMalwareScanner(
            Options.Create(new MalwareScanningOptions
            {
                Provider = "ClamAv",
                ClamAvHost = "127.0.0.1",
                ClamAvPort = closedPort,
                TimeoutSeconds = 2,
                FailClosed = true
            }),
            NullLogger<ClamAvMalwareScanner>.Instance);

        using var s1 = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4\nhello\n%%EOF"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failClosedScanner.ScanAsync(s1, "a.pdf"));

        var failOpenScanner = new ClamAvMalwareScanner(
            Options.Create(new MalwareScanningOptions
            {
                Provider = "ClamAv",
                ClamAvHost = "127.0.0.1",
                ClamAvPort = closedPort,
                TimeoutSeconds = 2,
                FailClosed = false
            }),
            NullLogger<ClamAvMalwareScanner>.Instance);

        using var eicar = new MemoryStream(Encoding.ASCII.GetBytes(
            "%PDF-1.4\nX5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*\n"));
        var res = await failOpenScanner.ScanAsync(eicar, "eicar.pdf");
        Assert.False(res.IsClean);
        Assert.Equal("EICAR-Test-Signature", res.ThreatName);
    }

    [Fact]
    public async Task SmtpEmailSender_WritesEmlToPickupDirectory_AndNoOpsWhenDisabled()
    {
        var disabled = new SmtpEmailSender(
            Options.Create(new SmtpOptions { Enabled = false }),
            NullLogger<SmtpEmailSender>.Instance);
        await disabled.SendAsync(new EmailMessage("user@example.np", "User", "No-Op", "Body"));

        var pickupDir = Path.Combine(Path.GetTempPath(), "pci-smtp-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var sender = new SmtpEmailSender(
                Options.Create(new SmtpOptions
                {
                    Enabled = true,
                    FromAddress = "noreply@pci.nepal.gov.np",
                    FromName = "PCI Platform",
                    PickupDirectory = pickupDir
                }),
                NullLogger<SmtpEmailSender>.Instance);

            await sender.SendAsync(new EmailMessage(
                "engineer@nepalinfra.np",
                "Sita Sharma",
                "PCI Overdue Requirement: REQ-0002",
                "Concrete cube test report is overdue by 3 days."));

            var emlFiles = Directory.GetFiles(pickupDir, "*.eml");
            Assert.Single(emlFiles);
            var eml = await File.ReadAllTextAsync(emlFiles[0]);
            Assert.Contains("engineer@nepalinfra.np", eml);
            Assert.Contains("REQ-0002", eml);
            Assert.Contains("overdue by 3 days", eml);
        }
        finally
        {
            if (Directory.Exists(pickupDir))
                Directory.Delete(pickupDir, recursive: true);
        }
    }

    [Fact]
    public async Task S3CompatibleObjectStorageService_UploadExistsReadDelete_WorksOverHttpForR2()
    {
        var port = GetFreePort();
        var store = new ConcurrentDictionary<string, byte[]>();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        using var cts = new CancellationTokenSource();
        var serverTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await listener.GetContextAsync().WaitAsync(cts.Token);
                }
                catch
                {
                    break;
                }

                var key = ctx.Request.Url!.AbsolutePath.TrimStart('/');
                if (ctx.Request.HttpMethod == "PUT")
                {
                    using var ms = new MemoryStream();
                    await ctx.Request.InputStream.CopyToAsync(ms);
                    store[key] = ms.ToArray();
                    ctx.Response.Headers["ETag"] = "\"mock-etag-1\"";
                    ctx.Response.StatusCode = 200;
                }
                else if (ctx.Request.HttpMethod == "HEAD")
                {
                    if (store.TryGetValue(key, out var bytes))
                    {
                        ctx.Response.ContentLength64 = bytes.Length;
                        ctx.Response.Headers["ETag"] = "\"mock-etag-1\"";
                        ctx.Response.StatusCode = 200;
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                    }
                }
                else if (ctx.Request.HttpMethod == "GET")
                {
                    if (store.TryGetValue(key, out var bytes))
                    {
                        ctx.Response.ContentType = "application/pdf";
                        ctx.Response.ContentLength64 = bytes.Length;
                        await ctx.Response.OutputStream.WriteAsync(bytes);
                        ctx.Response.StatusCode = 200;
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                    }
                }
                else if (ctx.Request.HttpMethod == "DELETE")
                {
                    store.TryRemove(key, out _);
                    ctx.Response.StatusCode = 204;
                }
                else
                {
                    ctx.Response.StatusCode = 405;
                }

                ctx.Response.Close();
            }
        });

        try
        {
            var svc = new S3CompatibleObjectStorageService(Options.Create(new StorageOptions
            {
                Provider = "R2",
                BucketName = "pci-test-bucket",
                ServiceUrl = $"http://127.0.0.1:{port}",
                AccessKey = "test-access-key",
                SecretKey = "test-secret-key",
                Region = "auto"
            }));

            var objectKey = "org1/proj1/doc1/v1/contract.pdf";
            var contentBytes = Encoding.ASCII.GetBytes("%PDF-1.4\nS3/R2 Integration Test\n%%EOF");
            using var uploadStream = new MemoryStream(contentBytes);

            Assert.False(await svc.ExistsAsync(objectKey));
            await svc.UploadAsync(objectKey, uploadStream, "application/pdf");
            Assert.True(await svc.ExistsAsync(objectKey));

            await using (var downloaded = await svc.OpenReadAsync(objectKey))
            using (var ms = new MemoryStream())
            {
                await downloaded.CopyToAsync(ms);
                Assert.Equal(contentBytes, ms.ToArray());
            }

            await svc.DeleteAsync(objectKey);
            Assert.False(await svc.ExistsAsync(objectKey));
        }
        finally
        {
            cts.Cancel();
            listener.Stop();
            try { await serverTask; } catch { }
        }
    }

    [Fact]
    public void ChannelExtractionJobQueue_DeduplicatesActiveJobsUntilReleased()
    {
        var queue = new ChannelExtractionJobQueue();
        var id = Guid.NewGuid();

        Assert.True(queue.TryEnqueue(id));
        Assert.False(queue.TryEnqueue(id)); // duplicate ignored while active

        queue.MarkReleased(id);
        Assert.True(queue.TryEnqueue(id)); // allowed again after release
    }

    private static int GetFreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static async Task RunMockClamdAsync(int port, Func<byte[], string> decide, CancellationToken ct)
    {
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        while (!ct.IsCancellationRequested)
        {
            using var client = await listener.AcceptTcpClientAsync(ct);
            await using var stream = client.GetStream();

            // Read "zINSTREAM\0"
            var header = new byte[10];
            await stream.ReadExactlyAsync(header, ct);

            using var received = new MemoryStream();
            var lenBuf = new byte[4];
            while (true)
            {
                await stream.ReadExactlyAsync(lenBuf, ct);
                var chunkLen = BinaryPrimitives.ReadUInt32BigEndian(lenBuf);
                if (chunkLen == 0) break;
                var chunk = new byte[chunkLen];
                await stream.ReadExactlyAsync(chunk, ct);
                received.Write(chunk, 0, chunk.Length);
            }

            var reply = Encoding.ASCII.GetBytes(decide(received.ToArray()));
            await stream.WriteAsync(reply, ct);
            await stream.FlushAsync(ct);
        }
    }
}
