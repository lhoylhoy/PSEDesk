using PseSignalDesk.WebApi.Startup;

var builder = WebApplication.CreateBuilder(args);

// Every option binding, typed client, rate-limit policy and service the desk resolves at runtime,
// in boot order. The returned connection string is the one the host narrows and migrates at boot.
var connectionString = builder.AddDeskServices();

var app = builder.Build();

await app.UseDeskPipelineAsync(connectionString);

app.Run();
