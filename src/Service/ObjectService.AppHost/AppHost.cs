var builder = DistributedApplication.CreateBuilder(args);

var api = builder.AddDotnetProject("objectservice-api", "../ObjectService.Api/ObjectService.Api.csproj")
	.WithExternalHttpEndpoints()
	.WithHttpHealthCheck("/health");

builder.AddDotnetProject("objectservice-web", "../ObjectService.Web/ObjectService.Web.csproj")
	.WithExternalHttpEndpoints()
	.WithHttpHealthCheck("/health")
	.WithEnvironment("Bff__ApiPublicBaseUrl", "https://localhost:7230")
	.WithReference(api)
	.WaitFor(api);

builder.Build().Run();