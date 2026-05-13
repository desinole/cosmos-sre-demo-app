using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace CosmosSreDemo;

public class CreateOrder
{
    // NOTE (demo bug #1): no tuned retry policy. RetryAfter is not surfaced
    // to the caller, so 429s show up directly in App Insights as failed deps.
    private static readonly CosmosClient _client =
        new CosmosClient(
            Environment.GetEnvironmentVariable("COSMOS_CONN"),
            new CosmosClientOptions { ApplicationName = "cossre-demo" });

    private readonly ILogger _log;

    public CreateOrder(ILoggerFactory lf) => _log = lf.CreateLogger<CreateOrder>();

    [Function("CreateOrder")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "orders")] HttpRequestData req)
    {
        var dbName = Environment.GetEnvironmentVariable("COSMOS_DB") ?? "appdb";
        var ctName = Environment.GetEnvironmentVariable("COSMOS_CONTAINER") ?? "orders";
        var container = _client.GetContainer(dbName, ctName);

        // NOTE (demo bug #2): every write goes to the same logical partition "VIP".
        // SRE Agent should flag this as a hot partition once load hits the container.
        var doc = new
        {
            id = Guid.NewGuid().ToString(),
            partitionKey = "VIP",
            createdAt = DateTime.UtcNow,
            payload = new string('x', 1024)
        };

        var resp = req.CreateResponse();
        try
        {
            var r = await container.CreateItemAsync(doc, new PartitionKey("VIP"));
            resp.StatusCode = HttpStatusCode.Created;
            await resp.WriteStringAsync($"OK ru={r.RequestCharge}");
        }
        catch (CosmosException ex) when ((int)ex.StatusCode == 429)
        {
            _log.LogWarning("429 from Cosmos, retryAfter={ms}ms", ex.RetryAfter?.TotalMilliseconds);
            resp.StatusCode = (HttpStatusCode)429;
            await resp.WriteStringAsync("throttled");
        }
        return resp;
    }
}
