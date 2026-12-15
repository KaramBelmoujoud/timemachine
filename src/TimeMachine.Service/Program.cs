using TimeMachine.Service;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "TimeMachine");
builder.Services.AddSingleton<ISnapshotSource, WmiSnapshotSource>();
builder.Services.AddSingleton<SnapshotScheduler>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SnapshotScheduler>());
builder.Services.AddHostedService<PipeServer>();
builder.Build().Run();
