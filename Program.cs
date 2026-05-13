using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices(services =>
    {
        services.AddApplicationInsightsTelemetryWorkerService();
        services.ConfigureFunctionsApplicationInsights();

        // Register CosmosClient as a singleton with a tuned retry policy
        // so transient 429s are absorbed by the SDK before reaching app code.
        services.AddSingleton(_ =>
        {
            return new CosmosClient(
                Environment.GetEnvironmentVariable("COSMOS_CONN"),
                new CosmosClientOptions
                {
                    ApplicationName = "cossre-demo",
                    MaxRetryAttemptsOnRateLimitedRequests = 15,
                    MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromSeconds(60)
                });
        });
    })
    .Build();

host.Run();
