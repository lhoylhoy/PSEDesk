using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PseSignalDesk.Infrastructure.Configuration;
using PseSignalDesk.Infrastructure.Diagnostics;
using PseSignalDesk.Infrastructure.Knowledge;

namespace PseSignalDesk.Tests.Infrastructure;

/// <summary>
/// The embeddings call is an enhancement, never a dependency: a refusal returns <c>null</c> so
/// retrieval stays on lexical BM25, and an unauthorised answer latches the credential off for the
/// rest of the process instead of repeating the same refused call on every seed, upload and query.
/// Nothing here opens a socket; every case answers from a stub <see cref="HttpMessageHandler"/> and
/// uses its own fake key, so the process-wide latch is never shared with another suite.
/// </summary>
public sealed class OllamaEmbeddingClientTests
{
    private const string Vectors = """{"embeddings": [[0.1, 0.2, 0.3]]}""";

    [Fact]
    public async Task EmbedAsync_disables_the_credential_after_one_unauthorized_answer()
    {
        var handler = new StatusHandler(HttpStatusCode.Unauthorized);
        var client = CreateClient(handler, "latch-401-key");

        var first = await client.EmbedAsync(["vcp breakout"]);
        var second = await client.EmbedAsync(["risk sizing"]);

        // Both calls are a clean null — the ledger simply stays lexical — but only the first one
        // reached the endpoint: the key has no embed scope, so asking again cannot succeed.
        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task EmbedAsync_keeps_the_latch_across_client_instances_of_the_same_credential()
    {
        var refusing = new StatusHandler(HttpStatusCode.Forbidden);
        await CreateClient(refusing, "latch-403-key").EmbedAsync(["one"]);

        // A fresh scope builds a new typed client; the credential is still the same refused one.
        var fresh = new StatusHandler(HttpStatusCode.OK, Vectors);
        var second = await CreateClient(fresh, "latch-403-key").EmbedAsync(["two"]);

        Assert.Equal(1, refusing.Calls);
        Assert.Null(second);
        Assert.Equal(0, fresh.Calls);
    }

    [Fact]
    public async Task EmbedAsync_only_latches_an_auth_failure()
    {
        // A 5xx is a transient upstream problem: the next batch must still be attempted, and a
        // working answer still becomes vectors.
        var handler = new SequenceHandler(Vectors, HttpStatusCode.InternalServerError, HttpStatusCode.OK);

        var failed = await CreateClient(handler, "transient-key").EmbedAsync(["one"]);
        var succeeded = await CreateClient(handler, "transient-key").EmbedAsync(["two"]);

        Assert.Null(failed);
        Assert.NotNull(succeeded);
        Assert.Single(succeeded!);
        Assert.Equal(new[] { 0.1f, 0.2f, 0.3f }, succeeded![0]);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task EmbedAsync_pads_a_short_answer_and_never_calls_without_a_key()
    {
        var handler = new StatusHandler(HttpStatusCode.OK, Vectors);
        var client = CreateClient(handler, "padding-key");

        // One vector for two texts: the first chunk is embedded, the second is left null so the
        // caller keeps the success it paid for.
        var padded = await client.EmbedAsync(["one", "two"]);

        Assert.NotNull(padded);
        Assert.Equal(2, padded!.Count);
        Assert.NotNull(padded[0]);
        Assert.Null(padded[1]);

        // No key (or no model name) means no HTTP call at all: there is nothing to authorise.
        var unconfigured = new StatusHandler(HttpStatusCode.OK, Vectors);
        var silent = new OllamaEmbeddingClient(
            new HttpClient(unconfigured),
            Options.Create(new OllamaCloudOptions { ApiKey = string.Empty, EmbeddingModel = string.Empty }),
            NullLogger<OllamaEmbeddingClient>.Instance,
            new FeedHealthRegistry());

        Assert.Null(await silent.EmbedAsync(["one"]));
        Assert.Equal(0, unconfigured.Calls);
    }

    private static OllamaEmbeddingClient CreateClient(HttpMessageHandler handler, string apiKey) =>
        new(
            new HttpClient(handler),
            Options.Create(new OllamaCloudOptions
            {
                BaseUrl = "https://ollama.latch.test",
                ApiKey = apiKey,
                EmbeddingModel = "nomic-embed-text"
            }),
            NullLogger<OllamaEmbeddingClient>.Instance,
            new FeedHealthRegistry());

    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode[] _statuses;
        private readonly string _payload;
        private int _calls;

        public SequenceHandler(string payload, params HttpStatusCode[] statuses)
        {
            _payload = payload;
            _statuses = statuses;
        }

        public int Calls => Volatile.Read(ref _calls);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var index = Math.Min(Interlocked.Increment(ref _calls) - 1, _statuses.Length - 1);

            return Task.FromResult(new HttpResponseMessage(_statuses[index])
            {
                Content = new StringContent(_payload, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class StatusHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _payload;
        private int _calls;

        public StatusHandler(HttpStatusCode status, string payload = """{"error": "unauthorised"}""")
        {
            _status = status;
            _payload = payload;
        }

        public int Calls => Volatile.Read(ref _calls);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);

            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_payload, Encoding.UTF8, "application/json")
            });
        }
    }
}
