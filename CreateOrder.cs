using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace CosmosSreDemo;

public class CreateOrder
{
    private readonly CosmosClient _client;
    private readonly ILogger _log;

    public CreateOrder(CosmosClient client, ILoggerFactory lf)
    {
        _client = client;
        _log = lf.CreateLogger<CreateOrder>();
    }

    [Function("CreateOrder")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "orders")] HttpRequestData req)
    {
        var dbName = Environment.GetEnvironmentVariable("COSMOS_DB") ?? "appdb";
        var ctName = Environment.GetEnvironmentVariable("COSMOS_CONTAINER") ?? "orders";
        var container = _client.GetContainer(dbName, ctName);

        // Use a unique partition key per order to distribute writes evenly
        // across physical partitions and avoid hot-partition throttling.
        var orderId = Guid.NewGuid().ToString();
        var doc = new
        {
            id = orderId,
            partitionKey = orderId,
            createdAt = DateTime.UtcNow,
            payload = new string('x', 1024)
        };

        var resp = req.CreateResponse();
        try
        {
            var r = await container.CreateItemAsync(doc, new PartitionKey(orderId));
            resp.StatusCode = HttpStatusCode.Created;
            await resp.WriteStringAsync($"OK ru={r.RequestCharge}");
        }
        catch (CosmosException ex) when ((int)ex.StatusCode == 429)
        {
            _log.LogWarning("429 from Cosmos, retryAfter={ms}ms", ex.RetryAfter?.TotalMilliseconds);
            resp.StatusCode = (HttpStatusCode)429;
            if (ex.RetryAfter.HasValue)
            {
                resp.Headers.Add("Retry-After",
                    ((int)Math.Ceiling(ex.RetryAfter.Value.TotalSeconds)).ToString());
            }
            await resp.WriteStringAsync("throttled");
        }
        return resp;
    }
}
